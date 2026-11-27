using System.Collections.Generic;
using System.Linq;
using ECommons.DalamudServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace AutoLeve;

/// <summary>One delivery leve, flattened from the Leve and CraftLeve sheets.</summary>
internal sealed record LeveEntry(
    uint RowId,
    string Name,
    string JobName,
    uint ClassJobCategory,
    uint Level,
    uint ItemId,
    string ItemName,
    int ItemCount,
    int Repeats)
{
    /// <summary>Fisher leves are delivery leves listed under the levemete's fieldcraft option.</summary>
    public bool IsFisher => ClassJobCategory == FisherCategory;

    public const uint FisherCategory = 19;
}

internal static class LeveData
{
    // ClassJobCategory 9-16 are the eight Disciples of the Hand, 19 is Fisher: the leves that end in a hand-over.
    private static bool IsDeliveryCategory(uint category) => category is >= 9 and <= 16 or LeveEntry.FisherCategory;

    // Addon rows read from the client's own language, so they match its dialog text.
    public const uint AddonCancel = 581;     // 取消
    public const uint AddonFieldcraft = 595; // 採集任務
    public const uint AddonTradecraft = 596; // 製作任務

    // leve/CraftLeveClient rows: the client's "deliver again?" menu for leves with repeats.
    public const uint ContinueDelivery = 1; // 繼續交貨
    public const uint EndDelivery = 2;      // 結束任務

    public static string AddonText(uint row)
        => Svc.Data.GetExcelSheet<Addon>().GetRowOrDefault(row)?.Text.ExtractText() ?? string.Empty;

    public static string CraftLeveClientText(uint row)
    {
        var sheet = Svc.Data.Excel.GetSheet<RawRow>(null, "leve/CraftLeveClient");
        return sheet.GetRowOrDefault(row)?.ReadStringColumn(1).ExtractText() ?? string.Empty;
    }

    public static LeveEntry? Get(uint leveId)
        => Svc.Data.GetExcelSheet<Leve>().GetRowOrDefault(leveId) is { } leve ? ToEntry(leve) : null;

    /// <summary>Delivery leves issued in the given territory's place, the player's own job first.</summary>
    public static List<LeveEntry> ForTerritory(ushort territory, string currentJobName)
    {
        var place = Svc.Data.GetExcelSheet<TerritoryType>().GetRowOrDefault(territory)?.PlaceName.RowId ?? 0;
        if (place == 0) return [];

        return Svc.Data.GetExcelSheet<Leve>()
                  .Where(x => x.PlaceNameIssued.RowId == place
                              && IsDeliveryCategory(x.ClassJobCategory.RowId)
                              && !x.Name.IsEmpty)
                  .Select(ToEntry)
                  .OfType<LeveEntry>()
                  .OrderBy(x => x.JobName != currentJobName)
                  .ThenBy(x => x.ClassJobCategory)
                  .ThenByDescending(x => x.Level)
                  .ToList();
    }

    private static LeveEntry? ToEntry(Leve leve)
    {
        var craft = Svc.Data.GetExcelSheet<CraftLeve>().GetRowOrDefault(leve.DataId.RowId);
        if (craft is not { } c || c.Item.Count == 0 || c.Item[0].RowId == 0) return null;

        var item = c.Item[0];
        return new LeveEntry(
            leve.RowId,
            leve.Name.ExtractText(),
            leve.ClassJobCategory.ValueNullable?.Name.ExtractText() ?? string.Empty,
            leve.ClassJobCategory.RowId,
            leve.ClassJobLevel,
            item.RowId,
            item.ValueNullable?.Name.ExtractText() ?? item.RowId.ToString(),
            c.ItemCount[0],
            c.Repeats);
    }

    /// <summary>NQ plus HQ copies in the main inventory, the bags a hand-over draws from.</summary>
    public static unsafe int OwnedCount(uint itemId)
    {
        var inventory = InventoryManager.Instance();
        if (inventory == null) return 0;
        return inventory->GetInventoryItemCount(itemId, false, false, false)
               + inventory->GetInventoryItemCount(itemId, true, false, false);
    }
}
