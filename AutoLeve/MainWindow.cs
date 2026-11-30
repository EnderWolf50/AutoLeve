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

    public MainWindow(Configuration config, LeveRunner runner) : base("AutoLeve 自動批次完成製作理符###AutoLeveMain")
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
        ImGui.Separator();
        var changed = false;

        ImGui.SetNextItemWidth(100);
        changed |= ImGui.InputInt("執行次數", ref config.MaxRuns);
        config.MaxRuns = Math.Max(0, config.MaxRuns);
        HelpMarker("0 = 直到受理限額或遞交道具用完");

        ImGui.SameLine(0, 24);
        ImGui.SetNextItemWidth(160);
        changed |= ImGui.SliderInt("動作等待 (ms)", ref config.SettleMs, Configuration.MinSettleMs, Configuration.MaxSettleMs);
        HelpMarker("對話框出現後，等這麼久才由 AutoLeve 處理，讓 YesAlready、TextAdvance 等 plugin 先處理。\n沒有裝這類 plugin 可以調到 0；和它們搶著點而出錯時調高。\nTextAdvance 開著自動遞交時，遞交視窗至少等 1000 ms。");

        if (changed) config.Save();
        ImGui.Separator();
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
            ImGui.TextUnformatted($"受理限額：{quests->NumLeveAllowances}　已領取理符：{quests->NumAcceptedLeveQuests}/16");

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
            ImGui.TextColored(ImGuiColors.DalamudGrey, "這個區域沒有可遞交的製作或漁師理符。");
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
