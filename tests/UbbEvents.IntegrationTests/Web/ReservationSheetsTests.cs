using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using System.Globalization;
using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Registrations;
using UbbEvents.Web;
using UbbEvents.Web.Exports;

namespace UbbEvents.IntegrationTests.Web;

public sealed class ReservationSheetsTests
{
    private static IStringLocalizer<ScheduleResource> Texts()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("pl");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization(options => options.ResourcesPath = "Resources");
        return services.BuildServiceProvider().GetRequiredService<IStringLocalizer<ScheduleResource>>();
    }

    private static TermReservations Term(int slotId, bool cancelled) => new(
        new PanelTermRow(
            slotId, 1, "Zajęcia " + slotId, new DateOnly(2030, 5, 20), new TimeOnly(10, 0), new TimeOnly(11, 0), "Sala 1", 20, 0,
            ReservationKinds.All, cancelled, 0),
        [new PanelReservationRow(
            slotId, "Anna Nowak", "anna@test.local", ReservationKind.Private, 1, 0, null, null, null, false,
            ReservationStatus.CancelledByUser, DateTimeOffset.UnixEpoch, null)]);

    [Fact]
    public void TermsSheetTellsWhetherTheTermIsCancelled()
    {
        var export = new ReservationExport("Piknik", null, [Term(1, cancelled: true), Term(2, cancelled: false)], []);

        var sheet = ReservationSheets.ForEvent(export, Texts(), TimeZoneInfo.Utc).Sheets[0];

        var column = sheet.Columns.Select(c => c.Header).ToList().IndexOf("Stan terminu");
        Assert.Equal(["Odwołany", "Aktywny"], sheet.Rows.Select(r => r[column].Text));
    }
}
