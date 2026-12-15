using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Ipc.Exceptions;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.Automation;
using ECommons.Automation.NeoTaskManager;
using ECommons.DalamudServices;
using ECommons.Throttlers;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace AutoLeve;

/// <summary>
/// Repeats one leve: accept at the levemete, hand over at the client, complete, until allowances or items run out.
/// The task queue drives the steps; <see cref="HandleDialogs"/> answers the client-side dialogs while a run is active.
/// </summary>
internal sealed unsafe class LeveRunner : IDisposable
{
    private const int MaxAcceptedLeves = 16;


    // ContextIconMenu callback that picks the first offered item for a Request slot.
    private const int ContextIconMenuHandOver = 1021003;

    private readonly Configuration config;
    private readonly TaskManager tasks = new(new TaskManagerConfiguration(timeLimitMS: 30_000, abortOnTimeout: true, showDebug: false));
    private readonly OtherPluginPause otherPlugins = new();

    private LeveEntry? leve;
    private string? abortReason;
    private readonly Dictionary<string, long> firstSeen = [];
    private ulong requestReadyFrame;
    private bool textAdvanceFillsRequests;
    private string? lastTalkText;

    // Time before AutoLeve repeats an action that did not take; a new dialog or step is answered at once.
    private const int RetryMs = 500;

    // An interaction goes only while no event runs, so a retry cannot restart one; it repeats one the game ignored.
    // On 2026-12-15 the first talk to the client right after the levemete's event ended did nothing
    // (dalamud.log 21:16:13.804 free → 13.826 interact, no event) and the 1000 ms retry held the round.
    private const int InteractRetryMs = 300;

    // How long after leaving the levemete the accepted leve may take to reach the journal.
    private const int AcceptConfirmMs = 3000;
    private long leftLevemeteAt;
    private bool clientInteractPending;

    // TextAdvance waits this many frames after the Request window is ready before it hands over (ExecRequestComplete).
    private const ulong RequestHandOverFrames = 4;
    private int guildLeveCloses;
    private int clientAttempts;

    // Talking to the client again after a talk that ended without the hand-in means something keeps cancelling it.
    private const int MaxClientAttempts = 3;

    // The Request window waits at least this long whatever the settle setting: two plugins filling it in the same
    // frame cancel it, and the client answers 「做好的東西忘記拿了？」 instead of taking the items.
    private const int MinRequestSettleMs = 1000;
    private int requestSlot;
    private bool running;

    public string Status { get; private set; } = "待命";
    public int Completed { get; private set; }
    public bool IsRunning => running;

    public LeveRunner(Configuration config)
    {
        this.config = config;
        Svc.Framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        Svc.Framework.Update -= OnUpdate;
        tasks.Dispose();
        otherPlugins.Dispose();
    }

    /// <summary>Why a run cannot start now, or null when it can.</summary>
    public string? StartBlocker()
    {
        if (running) return "正在執行中";
        if (config.Levemete == null) return "未選擇理符發行人";
        if (config.Client == null) return "未選擇理符委託人";
        if (config.Levemete.GameObjectId == config.Client.GameObjectId) return "理符發行人和委託人重複";
        if (config.LeveId == 0 || LeveData.Get(config.LeveId) == null) return "未選擇待提交理符";
        if (FindNpc(config.Levemete) == null) return "附近找不到理符發行人";
        if (FindNpc(config.Client) == null) return "附近找不到理符委託人";
        return null;
    }

    public void Start()
    {
        if (StartBlocker() is { } blocker)
        {
            Notify(blocker);
            return;
        }

        leve = LeveData.Get(config.LeveId);
        Completed = 0;
        requestSlot = 0;
        abortReason = null;
        running = true;
        otherPlugins.Pause();
        EnqueueRound();
    }

    public void Stop(string reason)
    {
        if (!running) return;
        running = false;
        tasks.Abort();
        otherPlugins.Resume();
        Status = reason;
        Notify(reason);
    }

    private void OnUpdate(IFramework framework)
    {
        if (!running) return;

        // The queue empties itself on a timeout or an aborting task; end the run with it.
        if (!tasks.IsBusy)
        {
            Stop(abortReason ?? $"逾時，停在「{Status}」");
            return;
        }

        TrackAddons();
        TraceState();
        HandleDialogs();
    }

    private void EnqueueRound()
    {
        if (!running || leve == null) return;

        var accepted = IsAccepted();
        if (!accepted && QuestManager.Instance()->NumLeveAllowances == 0)
        {
            Stop($"受理限額已用完，共完成 {Completed} 次");
            return;
        }

        if (LeveData.OwnedCount(leve.ItemId) < leve.ItemCount)
        {
            Stop($"{leve.ItemName} 不足 {leve.ItemCount} 個，共完成 {Completed} 次");
            return;
        }

        if (!accepted)
        {
            guildLeveCloses = 0;
            tasks.Enqueue(InteractWithLevemete, "InteractWithLevemete");
            tasks.Enqueue(SelectLeveGenre, "SelectLeveGenre");
            tasks.Enqueue(AcceptLeve, "AcceptLeve");
            tasks.Enqueue(LeaveLevemete, "LeaveLevemete");
            tasks.Enqueue(ConfirmAccepted, "ConfirmAccepted");
        }

        clientAttempts = 0;
        clientInteractPending = false;
        leftLevemeteAt = 0;

        tasks.Enqueue(DeliverToClient, "DeliverToClient", new TaskManagerConfiguration(timeLimitMS: 60_000));
        tasks.Enqueue(() =>
        {
            Completed++;
            if (config.MaxRuns > 0 && Completed >= config.MaxRuns)
            {
                Stop($"已完成指定的 {config.MaxRuns} 次");
                return;
            }
            EnqueueRound();
        }, "NextRound");
    }

    // ---- Levemete side -------------------------------------------------------------------------

    private bool? InteractWithLevemete()
    {
        Status = "與理符發行人交談";
        // Another plugin may already have picked the genre, so the GuildLeve window counts as arriving too.
        if (IsAccepted() || IsReady<AtkUnitBase>("GuildLeve", out _) || IsReady<AddonSelectString>("SelectString", out _)) return true;
        if (GenericHelpers.IsOccupied()) return false;

        if (FindNpc(config.Levemete!) is not { } mete)
            return Abort("附近找不到理符發行人");

        if (EzThrottler.Throttle("AutoLeve.InteractLevemete", InteractRetryMs))
        {
            Log("Levemete: interact");
            Interact(mete);
        }
        return false;
    }

    private bool? SelectLeveGenre()
    {
        Status = "選擇理符類別";
        if (IsAccepted() || IsReady<AtkUnitBase>("GuildLeve", out _)) return true;
        if (!(IsReady<AddonSelectString>("SelectString", out var menu) && Settled("SelectString"))) return false;

        var genre = LeveData.AddonText(leve!.IsFisher ? LeveData.AddonFieldcraft : LeveData.AddonTradecraft);
        if (genre.Length == 0) return Abort("讀不到理符類別的選項文字");
        var entries = new AddonMaster.SelectString(menu).Entries;
        var index = Array.FindIndex(entries, e => e.Text.Contains(genre, StringComparison.Ordinal));
        if (index < 0) return Abort($"發行人選單裡沒有「{genre}」");

        if (EzThrottler.Throttle("AutoLeve.Genre", RetryMs))
        {
            Log($"SelectString: pick {genre}");
            entries[index].Select();
        }
        return false;
    }

    private bool? AcceptLeve()
    {
        Status = "領取理符";
        if (IsAccepted()) return true;
        if (!IsReady<AtkUnitBase>("GuildLeve", out _)) return false;
        if (QuestManager.Instance()->NumAcceptedLeveQuests >= MaxAcceptedLeves)
            return Abort($"已領取 {MaxAcceptedLeves} 個理符，請先完成或放棄一些");

        // Leaving does not wait for the server to confirm, about 310 ms (dalamud.log 2026-12-15 21:16:25.101 accept →
        // 25.413 in the journal); the accept goes out before the leave, and ConfirmAccepted checks it arrived.
        Log($"GuildLeve: accept leve {leve!.RowId}");
        SendLeveQuestEvent(3, leve.RowId);
        return true;
    }

    private bool? ConfirmAccepted()
    {
        Status = "確認理符已領取";
        if (IsAccepted()) return true;
        if (leftLevemeteAt == 0) leftLevemeteAt = Environment.TickCount64;
        return Environment.TickCount64 - leftLevemeteAt > AcceptConfirmMs ? Abort("領取理符沒有成功") : false;
    }

    private bool? LeaveLevemete()
    {
        Status = "離開理符發行人";
        if (IsReady<AtkUnitBase>("GuildLeve", out var guildLeve))
        {
            if (EzThrottler.Throttle("AutoLeve.CloseGuildLeve", RetryMs))
            {
                // Another plugin re-picking the genre each time the menu returns would reopen this window forever.
                if (++guildLeveCloses > 3)
                    return Abort("理符列表關閉後一直被重新打開，請檢查其他 plugin（例如 YesAlready）的選單自動選擇規則");
                guildLeve->FireCloseCallback();
                guildLeve->Close(true);
            }
            return false;
        }

        if (IsReady<AddonSelectString>("SelectString", out var menu))
        {
            // Leaving is AutoLeve's own step, not a dialog another plugin answers, so it skips the settle time.
            var cancel = LeveData.AddonText(LeveData.AddonCancel);
            if (cancel.Length == 0) return Abort("讀不到「取消」的選項文字");
            var entries = new AddonMaster.SelectString(menu).Entries;
            var index = Array.FindIndex(entries, e => e.Text.Trim() == cancel);
            if (index >= 0 && EzThrottler.Throttle("AutoLeve.Cancel", RetryMs))
            {
                Log($"SelectString: pick {cancel}");
                entries[index].Select();
            }
            return false;
        }

        return !GenericHelpers.IsOccupied();
    }

    // ---- Client side ---------------------------------------------------------------------------

    /// <summary>Talks to the client until the leve leaves the journal; the dialogs are answered in <see cref="HandleDialogs"/>.</summary>
    private bool? DeliverToClient()
    {
        Status = "向理符委託人繳交";
        var occupied = GenericHelpers.IsOccupied();
        if (!IsAccepted() && !occupied) return true;
        if (occupied)
        {
            // Only an interaction that started a talk counts as an attempt; one the game ignored is just repeated.
            if (clientInteractPending)
            {
                clientInteractPending = false;
                clientAttempts++;
            }
            return false;
        }

        if (FindNpc(config.Client!) is not { } client)
            return Abort("附近找不到理符委託人");

        if (!EzThrottler.Throttle("AutoLeve.InteractClient", InteractRetryMs)) return false;
        if (clientAttempts >= MaxClientAttempts)
            return Abort($"向委託人繳交 {MaxClientAttempts} 次都沒有完成。繳交視窗可能被其他 plugin 關掉（可調高「動作等待」），或離委託人太遠");

        Log(clientInteractPending ? "Client: interact again, the last one started no talk" : $"Client: interact, talk {clientAttempts + 1}");
        clientInteractPending = true;
        Interact(client);
        return false;
    }

    private void HandleDialogs()
    {
        if (IsReady<AddonTalk>("Talk", out var talk) && Settled("Talk"))
        {
            // Clicked every frame while it is up, as TextAdvance's ExecSkipTalk does: the first click on a page only
            // finishes printing its text, and waiting the retry interval for the second cost about 520 ms per page,
            // four pages a round (dalamud.log 2026-12-15 21:04:41.213 click → 41.730 click again).
            var text = TalkText(talk);
            if (text != lastTalkText)
            {
                Log("Talk: click");
                lastTalkText = text;
            }
            new AddonMaster.Talk(talk).Click();
        }
        else
        {
            lastTalkText = null;
        }

        if (IsReady<AddonSelectYesno>("SelectYesno", out var yesno) && Settled("SelectYesno") && EzThrottler.Throttle("AutoLeve.Yesno", RetryMs))
        {
            Log($"SelectYesno: yes ({new AddonMaster.SelectYesno(yesno).Text})");
            new AddonMaster.SelectYesno(yesno).Yes();
        }

        if (IsReady<AddonJournalResult>("JournalResult", out var result) && Settled("JournalResult") && EzThrottler.Throttle("AutoLeve.Journal", RetryMs))
        {
            Log("JournalResult: complete");
            new AddonMaster.JournalResult(result).Complete();
        }

        HandleRequest();
        HandleLeveChoice();
        HandleRepeatChoice();
    }

    private void HandleRequest()
    {
        if (!IsReady<AddonRequest>("Request", out var request))
        {
            requestSlot = 0;
            return;
        }
        // Only when TextAdvance fills or hands over requests itself does the window wait for it.
        if (!Settled("Request", textAdvanceFillsRequests ? MinRequestSettleMs : 0)) return;

        var master = new AddonMaster.Request(request);
        var filledByUs = requestSlot >= request->EntryCount;
        // Right after the window opens its hand-over button can still read as enabled; pressing it then cancels the
        // hand-over. Wait a few frames, and unless TextAdvance fills the slots, only press it once AutoLeve has.
        var framesOpen = Svc.PluginInterface.UiBuilder.FrameCount - requestReadyFrame;
        if (master.IsHandOverEnabled && framesOpen >= RequestHandOverFrames && (filledByUs || textAdvanceFillsRequests))
        {
            if (EzThrottler.Throttle("AutoLeve.HandOver", RetryMs))
            {
                Log($"Request: hand over ({framesOpen} frames open, slots filled by AutoLeve: {requestSlot}/{request->EntryCount})");
                master.HandOver();
            }
            return;
        }

        if (filledByUs) return;

        // Picking the item is a new step, so it goes as soon as the menu is up; only reopening the slot waits.
        if (IsReady<AtkUnitBase>("ContextIconMenu", out var context))
        {
            Log($"Request: pick the item for slot {requestSlot}");
            Callback.Fire(context, false, 0, 0, ContextIconMenuHandOver, 0, 0);
            requestSlot++;
        }
        else if (EzThrottler.Throttle("AutoLeve.RequestSlot", RetryMs))
        {
            Log($"Request: open slot {requestSlot} ({framesOpen} frames open)");
            Callback.Fire(&request->AtkUnitBase, false, 2, requestSlot, 0, 0);
        }
    }

    /// <summary>With several leves for one client, the client first asks which one to report.</summary>
    private void HandleLeveChoice()
    {
        if (!(IsReady<AddonSelectIconString>("SelectIconString", out var menu) && Settled("SelectIconString"))) return;
        if (!EzThrottler.Throttle("AutoLeve.LeveChoice", RetryMs)) return;

        var entries = new AddonMaster.SelectIconString(menu).Entries;
        var index = Array.FindIndex(entries, e => e.Text.Contains(leve!.Name, StringComparison.Ordinal));
        if (index < 0)
        {
            Stop($"委託人選單裡沒有「{leve!.Name}」");
            return;
        }

        Log($"SelectIconString: pick {entries[index].Text}");
        entries[index].Select();
    }

    /// <summary>Leves with repeats ask whether to deliver again; continue while the bags still hold a full set.</summary>
    private void HandleRepeatChoice()
    {
        if (!IsReady<AddonSelectString>("SelectString", out var menu)) return;

        var continueText = LeveData.CraftLeveClientText(LeveData.ContinueDelivery);
        if (continueText.Length == 0) return;
        var entries = new AddonMaster.SelectString(menu).Entries;
        if (!entries.Any(e => e.Text.Contains(continueText, StringComparison.Ordinal))) return;
        if (!Settled("SelectString") || !EzThrottler.Throttle("AutoLeve.Repeat", RetryMs)) return;

        var wanted = LeveData.OwnedCount(leve!.ItemId) >= leve.ItemCount
                         ? continueText
                         : LeveData.CraftLeveClientText(LeveData.EndDelivery);
        var index = Array.FindIndex(entries, e => e.Text.Contains(wanted, StringComparison.Ordinal));
        if (index < 0) return;
        Log($"SelectString: pick {wanted}");
        entries[index].Select();
    }

    // ---- Helpers -------------------------------------------------------------------------------

    private bool? Abort(string reason)
    {
        abortReason = reason;
        return null;
    }

    private static readonly string[] TrackedAddons =
        ["Talk", "SelectYesno", "JournalResult", "Request", "SelectIconString", "SelectString"];

    /// <summary>Records when each tracked dialog became ready; called once per frame before anything reads it.</summary>
    private void TrackAddons()
    {
        var now = Environment.TickCount64;
        foreach (var name in TrackedAddons)
        {
            if (!IsReady<AtkUnitBase>(name, out _))
                firstSeen.Remove(name);
            else if (firstSeen.TryAdd(name, now) && name == "Request")
            {
                requestReadyFrame = Svc.PluginInterface.UiBuilder.FrameCount;
                textAdvanceFillsRequests = !otherPlugins.IsPaused && TextAdvanceFillsRequests();
                Log($"Request: opened, TextAdvance handles requests: {textAdvanceFillsRequests}");
            }
        }
    }

    private string? lastTrace;

    /// <summary>
    /// Logs the levemete-side state whenever it changes, to time each part of a round: the GuildLeve window
    /// appearing and becoming ready, the leve reaching the journal, the menu returning, and the event ending.
    /// At Debug level, since it logs about 15 lines a round: raise Dalamud's log level to Debug to see it.
    /// </summary>
    private void TraceState()
    {
        static string Addon(string name)
            => !GenericHelpers.TryGetAddonByName<AtkUnitBase>(name, out var a) ? "-"
               : GenericHelpers.IsAddonReady(a) ? "ready"
               : a->IsVisible ? "visible" : "loaded";

        var agent = AgentModule.Instance()->GetAgentByInternalId(AgentId.LeveQuest)->IsAgentActive();
        var trace = $"GuildLeve={Addon("GuildLeve")} SelectString={Addon("SelectString")} agentLeveQuest={agent} "
                    + $"accepted={IsAccepted()} occupied={GenericHelpers.IsOccupied()} "
                    + $"inEvent={Svc.Condition[ConditionFlag.OccupiedInEvent]} inQuestEvent={Svc.Condition[ConditionFlag.OccupiedInQuestEvent]}";
        if (trace == lastTrace) return;
        lastTrace = trace;
        Svc.Log.Debug($"[Run] State: {trace}");
    }

    /// <summary>True once the dialog has been ready for the configured settle time.</summary>
    private bool Settled(string addon, int minimumMs = 0)
        => firstSeen.TryGetValue(addon, out var since)
           && Environment.TickCount64 - since >= Math.Max(minimumMs, Math.Clamp(config.SettleMs, Configuration.MinSettleMs, Configuration.MaxSettleMs));

    /// <summary>
    /// Whether TextAdvance will fill or hand over this Request window, read from its own IPC
    /// (<c>Services/IPCProvider.cs</c>); its executors run only while it is enabled.
    /// </summary>
    private static bool TextAdvanceFillsRequests()
    {
        try
        {
            var ipc = Svc.PluginInterface;
            return ipc.GetIpcSubscriber<bool>("TextAdvance.IsEnabled").InvokeFunc()
                   && (ipc.GetIpcSubscriber<bool>("TextAdvance.GetEnableRequestFill").InvokeFunc()
                       || ipc.GetIpcSubscriber<bool>("TextAdvance.GetEnableRequestHandin").InvokeFunc());
        }
        catch (IpcNotReadyError)
        {
            return false; // TextAdvance is not installed or not loaded.
        }
    }

    /// <summary>The text on the current Talk page, used to tell a new page from one AutoLeve already clicked.</summary>
    private static string TalkText(AddonTalk* talk)
        => $"{talk->AtkTextNode220->NodeText}\n{talk->AtkTextNode228->NodeText}";

    private bool IsAccepted() => leve != null && QuestManager.Instance()->GetLeveQuestById((ushort)leve.RowId) != null;

    private static bool IsReady<T>(string name, out T* addon) where T : unmanaged
        => GenericHelpers.TryGetAddonByName(name, out addon) && GenericHelpers.IsAddonReady((AtkUnitBase*)addon);

    public static IGameObject? FindNpc(NpcRef npc)
        => Svc.Objects.SearchById(npc.GameObjectId)
           ?? Svc.Objects.FirstOrDefault(o => o.ObjectKind == ObjectKind.EventNpc && o.BaseId == npc.BaseId);

    private static void Interact(IGameObject target)
    {
        var obj = (GameObject*)target.Address;
        TargetSystem.Instance()->Target = obj;
        TargetSystem.Instance()->InteractWithObject(obj);
    }

    /// <summary>Sends an event to AgentLeveQuest, the same call the GuildLeve window makes when a leve is accepted.</summary>
    private static void SendLeveQuestEvent(int eventId, uint leveId)
    {
        var agent = AgentModule.Instance()->GetAgentByInternalId(AgentId.LeveQuest);
        var ret = stackalloc AtkValue[1];
        var values = stackalloc AtkValue[2];
        values[0].SetInt(eventId);
        values[1].SetUInt(leveId);
        agent->ReceiveEvent(ret, values, 2, 0);
    }

    /// <summary>Each action AutoLeve takes, in dalamud.log, so a stuck run can be traced step by step.</summary>
    private static void Log(string message) => Svc.Log.Information($"[Run] {message}");

    private static void Notify(string message)
    {
        Log($"Notice: {message}");
        Svc.Chat.Print($"[AutoLeve] {message}");
        Svc.Toasts.ShowNormal(message);
    }
}
