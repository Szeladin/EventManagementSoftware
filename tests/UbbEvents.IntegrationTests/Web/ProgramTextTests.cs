using System.Globalization;
using System.Resources;
using UbbEvents.Application.Programme;
using UbbEvents.Domain.Registrations;
using UbbEvents.Web;
using UbbEvents.Web.Formatting;

namespace UbbEvents.IntegrationTests.Web;

public sealed class ProgramTextTests
{
    private static ProgramTerm Term(ReservationKinds kinds, int? capacity = 10, bool cancelled = false) => new(
        1, 2, 3, "Zajęcia", new DateOnly(2030, 5, 20), new TimeOnly(9, 0), new TimeOnly(10, 0), "Sala", null, capacity, 0, kinds, cancelled, false,
        null, null, null, null, null, null, null, null, null, null, null);

    [Fact]
    public void OnlyASingleBookingKindIsNamed()
    {
        Assert.Equal("Program.OnlyGroups", ProgramText.OnlyKind(Term(ReservationKinds.Group)));
        Assert.Equal("Program.OnlyPrivate", ProgramText.OnlyKind(Term(ReservationKinds.Private)));
        Assert.Null(ProgramText.OnlyKind(Term(ReservationKinds.All)));
        Assert.Null(ProgramText.OnlyKind(Term(ReservationKinds.Group, capacity: null)));
        Assert.Null(ProgramText.OnlyKind(Term(ReservationKinds.Private, cancelled: true)));
    }

    [Theory]
    [InlineData("pl")]
    [InlineData("en")]
    public void BookingKindTextsExistInBothLanguages(string culture)
    {
        var texts = new ResourceManager("UbbEvents.Web.Resources.ScheduleResource", typeof(ScheduleResource).Assembly);

        Assert.All(["Program.OnlyGroups", "Program.OnlyPrivate"], key =>
            Assert.False(string.IsNullOrWhiteSpace(texts.GetString(key, CultureInfo.GetCultureInfo(culture)))));
    }
}
