using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace XivFdOnline;

/// <summary>Looks up display names in the game's data sheets.</summary>
public sealed class GameNames(IDataManager data)
{
    public string World(ushort id) =>
        OrDash(id == 0 ? null : data.GetExcelSheet<World>().GetRowOrDefault(id)?.Name.ExtractText());

    public string Job(byte id) =>
        OrDash(id == 0 ? null : data.GetExcelSheet<ClassJob>().GetRowOrDefault(id)?.Abbreviation.ExtractText());

    public string Place(ushort territoryId) =>
        OrDash(territoryId == 0 ? null : data.GetExcelSheet<TerritoryType>().GetRowOrDefault(territoryId)?.PlaceName.ValueNullable?.Name.ExtractText());

    private static string OrDash(string? text) => string.IsNullOrWhiteSpace(text) ? "-" : text;
}
