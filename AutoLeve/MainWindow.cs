using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using ECommons.DalamudServices;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace AutoLeve;

internal sealed unsafe class MainWindow : Window
{
    private readonly Configuration config;
    private readonly LeveRunner runner;

    private List<LeveEntry> leves = [];
    private ushort levesTerritory;
    private string search = string.Empty;

    // Height of everything below the leve list, measured each frame so the list fills exactly the space left.
    private float bottomHeight = 80;

    public MainWindow(Configuration config, LeveRunner runner) : base("AutoLeve 自動批次完成生產理符###AutoLeveMain")
    {
        this.config = config;
        this.runner = runner;
        Size = new Vector2(560, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(320, 240) };
    }

    public override void Draw()
    {
        DrawStatus();
        ImGui.Separator();

        using (ImRaii.Disabled(runner.IsRunning))
        {
            DrawNpcPicker("理符發行人", ref config.Levemete);
            DrawNpcPicker("理符委託人", ref config.Client);
            ImGui.Spacing();
            DrawLeveList();
        }

        var bottomStart = ImGui.GetCursorPosY();
        DrawSettings();
        DrawControls();
        bottomHeight = ImGui.GetCursorPosY() - bottomStart;
    }

    private void DrawSettings()
    {
        if (!ImGui.CollapsingHeader("設定")) return;

        var changed = false;

        ImGui.SetNextItemWidth(120);
        changed |= ImGui.InputInt("執行次數", ref config.MaxRuns);
        config.MaxRuns = Math.Max(0, config.MaxRuns);
        ImGui.SameLine();
        ImGui.TextColored(ImGuiColors.DalamudGrey, "0 = 直到受理限額或交貨道具用完");

        ImGui.SetNextItemWidth(240);
        changed |= ImGui.SliderInt("對話框等待 (ms)", ref config.SettleMs, Configuration.MinSettleMs, Configuration.MaxSettleMs);
        HelpMarker("對話框出現後，等這麼久才由 AutoLeve 處理，讓 YesAlready、TextAdvance 等 plugin 先處理。\n沒有裝這類 plugin 可以調低；和它們搶著點而出錯時調高。\n交貨視窗（Request）不論這裡設多少，至少等 1000 ms。");

        ImGui.SetNextItemWidth(240);
        changed |= ImGui.SliderInt("重試間隔 (ms)", ref config.RetryMs, Configuration.MinRetryMs, Configuration.MaxRetryMs);
        HelpMarker($"同一個操作沒有生效時，隔這麼久再試一次；第一次操作不等待。\n與 NPC 互動的重試至少間隔 {Configuration.MinInteractRetryMs} ms。");

        using (ImRaii.Disabled(runner.IsRunning))
        {
            changed |= ImGui.Checkbox("執行期間暫停 YesAlready 和 TextAdvance", ref config.PauseOtherPlugins);
        }
        HelpMarker("開始時暫停這兩個 plugin，停止時恢復，所有對話框改由 AutoLeve 自己處理，可以把「對話框等待」調到 0。\n沒有安裝的 plugin 不受影響。執行中無法切換。");

        if (ImGui.Button("恢復預設速度"))
        {
            config.SettleMs = Configuration.DefaultSettleMs;
            config.RetryMs = Configuration.DefaultRetryMs;
            changed = true;
        }

        if (changed) config.Save();
    }

    private static void HelpMarker(string text)
    {
        ImGui.SameLine();
        ImGui.TextDisabled("(?)");
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(text);
    }

    private void DrawStatus()
    {
        var quests = QuestManager.Instance();
        if (quests != null)
            ImGui.TextUnformatted($"受理限額：{quests->NumLeveAllowances}　已接取理符：{quests->NumAcceptedLeveQuests}/16");

        var color = runner.IsRunning ? ImGuiColors.HealerGreen : ImGuiColors.DalamudGrey;
        var target = config.MaxRuns > 0 ? $" / {config.MaxRuns}" : string.Empty;
        ImGui.TextColored(color, $"狀態：{runner.Status}　本次完成：{runner.Completed}{target}");
    }

    private void DrawNpcPicker(string label, ref NpcRef? npc)
    {
        if (ImGui.Button($"設為目前目標##{label}") && Svc.Targets.Target is { } target)
        {
            npc = new NpcRef
            {
                GameObjectId = target.GameObjectId,
                BaseId = target.BaseId,
                Name = target.Name.TextValue,
                Territory = Svc.ClientState.TerritoryType,
            };
            config.Save();
        }

        ImGui.SameLine();
        if (npc == null)
        {
            ImGui.TextColored(ImGuiColors.DalamudGrey, $"{label}：未選擇（先選中 NPC 再按左側按鈕）");
            return;
        }

        var found = LeveRunner.FindNpc(npc);
        var player = Svc.Objects.LocalPlayer;
        var where = found == null || player == null
                        ? "不在附近"
                        : $"距離 {Vector3.Distance(found.Position, player.Position):0.0}m";
        ImGui.TextUnformatted($"{label}：{npc.Name}（{where}）");
    }

    private void DrawLeveList()
    {
        var territory = Svc.ClientState.TerritoryType;
        if (levesTerritory != territory)
        {
            leves = LeveData.ForTerritory(territory, Svc.Objects.LocalPlayer?.ClassJob.ValueNullable?.Name.ExtractText() ?? string.Empty);
            levesTerritory = territory;
        }

        ImGui.SetNextItemWidth(-1);
        ImGui.InputTextWithHint("##AutoLeveSearch", "搜尋理符、職業、道具或 ID", ref search, 128);

        using var child = ImRaii.Child("##AutoLeveList", new Vector2(-1, -bottomHeight), true);
        if (!child) return;

        if (leves.Count == 0)
        {
            ImGui.TextColored(ImGuiColors.DalamudGrey, "這個區域沒有可交貨的生產或漁師理符。");
            return;
        }

        foreach (var leve in leves)
        {
            var label = $"[{leve.JobName} Lv{leve.Level}] {leve.Name}　{leve.ItemName} x{leve.ItemCount}（持有 {LeveData.OwnedCount(leve.ItemId)}）##{leve.RowId}";
            if (search.Length > 0 && !label.Contains(search) && !leve.RowId.ToString().Contains(search)) continue;

            if (ImGui.Selectable(label, config.LeveId == leve.RowId))
            {
                config.LeveId = leve.RowId;
                config.Save();
            }
        }
    }

    private void DrawControls()
    {
        if (runner.IsRunning)
        {
            if (ImGui.Button("停止", new Vector2(120, 0))) runner.Stop("已手動停止");
            return;
        }

        var blocker = runner.StartBlocker();
        using (ImRaii.Disabled(blocker != null))
        {
            if (ImGui.Button("開始", new Vector2(120, 0))) runner.Start();
        }

        if (blocker != null)
        {
            ImGui.SameLine();
            ImGui.TextColored(ImGuiColors.DalamudOrange, blocker);
        }
    }
}
