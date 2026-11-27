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

    public MainWindow(Configuration config, LeveRunner runner) : base("AutoLeve 自動批次完成生產理符###AutoLeveMain")
    {
        this.config = config;
        this.runner = runner;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(560, 420) };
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

        ImGui.Separator();
        DrawControls();
    }

    private void DrawStatus()
    {
        var quests = QuestManager.Instance();
        if (quests != null)
            ImGui.TextUnformatted($"受理限額：{quests->NumLeveAllowances}　已接取理符：{quests->NumAcceptedLeveQuests}/16");

        var color = runner.IsRunning ? ImGuiColors.HealerGreen : ImGuiColors.DalamudGrey;
        ImGui.TextColored(color, $"狀態：{runner.Status}　本次完成：{runner.Completed}");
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

        using var child = ImRaii.Child("##AutoLeveList", new Vector2(-1, -ImGui.GetFrameHeightWithSpacing() * 2.5f), true);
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
