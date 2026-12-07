using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;
using UbbEvents.Web;
using UbbEvents.Web.Components.Pages.Admin.Emails;

namespace UbbEvents.IntegrationTests.Web;

public sealed class EmailTemplateFormTests
{
    private static EmailKind Kind(string code) => EmailKinds.Find(code)!;

    private static EmailTemplateForm Default(string code, Language language)
    {
        using var services = EmailServices.Create().BuildServiceProvider();
        return EmailTemplateForm.Default(Kind(code), language, services.GetRequiredService<IStringLocalizer<EmailResource>>());
    }

    [Fact]
    public void DefaultTextUsesNamedFieldsOfItsLanguage()
    {
        var polish = Default(EmailKinds.ReservationConfirmed, Language.Pl);
        var english = Default(EmailKinds.ReservationConfirmed, Language.En);

        Assert.Equal("Potwierdzamy rezerwację zajęć „{Tytuł}”: {Data}, godz. {Godziny}, {Miejsce}. Liczba miejsc: {LiczbaMiejsc}.", polish.Intro);
        Assert.Equal(("Booking confirmed – UBB Events", "My bookings"), (english.Subject, english.Button));
        Assert.Contains("{Title}", english.Intro, StringComparison.Ordinal);
        Assert.Empty(polish.UnknownFields(Kind(EmailKinds.ReservationConfirmed)));
    }

    [Fact]
    public void EveryKindHasDefaultTextsInBothLanguages()
    {
        foreach (var kind in EmailKinds.All)
        {
            foreach (var language in new[] { Language.Pl, Language.En })
            {
                var form = Default(kind.Code, language);
                Assert.DoesNotContain(kind.Code + ".", form.Subject + form.Title + form.Intro + form.Button + form.Note, StringComparison.Ordinal);
                Assert.Equal(kind.HasButton, form.Button is not null);
            }
        }
    }

    [Fact]
    public void AccountMessagesStartFromTheSharedNote()
    {
        var form = Default(EmailKinds.Confirm, Language.Pl);

        Assert.False(string.IsNullOrWhiteSpace(form.Note));
        Assert.Equal(form.Note, Default(EmailKinds.Reset, Language.Pl).Note);
    }

    [Fact]
    public void PreviewFillsFieldsAndUnknownOnesAreListed()
    {
        var kind = Kind(EmailKinds.TermMoved);
        var values = EmailTemplateForm.SampleValues(kind, Language.Pl);
        var form = new EmailTemplateForm { Subject = "{Tytuł}", Title = "x", Intro = "Było: {PoprzedniTermin}, jest {Data} {Kod}", Button = "{Tytuł}" };

        Assert.Equal("Było: piątek, 11 grudnia 2026, 09:00–10:30, jest sobota, 12 grudnia 2026 {Kod}", EmailTemplateText.Render(form.Intro, kind, values));
        Assert.Equal(["{Kod}", "{Tytuł}"], form.UnknownFields(kind));
        Assert.Null(form.ToContent(Kind(EmailKinds.ResetCode)).Button);
        Assert.Null(new EmailTemplateForm { Note = " " }.ToContent(kind).Note);
    }
}