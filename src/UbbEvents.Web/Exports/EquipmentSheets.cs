using Microsoft.Extensions.Localization;
using UbbEvents.Application.Exports;
using UbbEvents.Application.Offers;
using UbbEvents.Web.Formatting;

namespace UbbEvents.Web.Exports;

public static class EquipmentSheets
{
    public static Workbook Build(EquipmentExport export, IStringLocalizer<OffersResource> text)
    {
        Column[] totalColumns =
        [
            new(text["Export.MainEvent"], 24), new(text["Export.Equipment"], 30), new(text["Export.Quantity"], 12), new(text["Export.OfferCount"], 12),
        ];
        var totals = export.Totals.Select(t => (IReadOnlyList<Cell>)
        [
            Cell.Of(UiLanguage.Pick(t.MainEventNamePl, t.MainEventNameEn)), Cell.Of(UiLanguage.Pick(t.EquipmentNamePl, t.EquipmentNameEn)),
            Cell.Of(t.Quantity), Cell.Of(t.Offers),
        ]).ToList();

        Column[] itemColumns =
        [
            new(text["Export.Id"], 8), new(text["Export.Title"], 40), new(text["Export.Status"], 16), new(text["Export.MainEvent"], 22),
            new(text["Export.Unit"], 28), new(text["Export.Equipment"], 30), new(text["Export.Quantity"], 12), new(text["Export.Materials"], 50),
        ];
        var items = export.Items.Select(i => (IReadOnlyList<Cell>)
        [
            Cell.Of(i.OfferId), Cell.Of(i.Title), Cell.Of(text[$"Status.{i.Status}"].Value), Cell.Of(UiLanguage.Pick(i.MainEventNamePl, i.MainEventNameEn)),
            Cell.Of(i.UnitNamePl is null ? null : UiLanguage.Pick(i.UnitNamePl, i.UnitNameEn)),
            Cell.Of(i.EquipmentNamePl is null ? null : UiLanguage.Pick(i.EquipmentNamePl, i.EquipmentNameEn)),
            Cell.Of(i.Quantity), Cell.Of(i.MaterialsNote),
        ]).ToList();

        return new Workbook([new Sheet(text["Export.TotalsSheet"], totalColumns, totals), new Sheet(text["Export.ByOfferSheet"], itemColumns, items)]);
    }
}