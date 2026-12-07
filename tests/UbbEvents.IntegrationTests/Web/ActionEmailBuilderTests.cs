using Microsoft.Extensions.DependencyInjection;
using System.Globalization;
using System.Net;
using UbbEvents.Application.Notifications;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.IntegrationTests.Web;

public sealed class ActionEmailBuilderTests
{
    private static string Visible(EmailMessage email) => WebUtility.HtmlDecode(email.HtmlBody);

    private static async Task<EmailMessage> BuildAsync(EmailRequest request, params (string Kind, Language Language, EmailTemplateContent Content)[] custom)
    {
        await using var services = EmailServices.Create().BuildServiceProvider();
        foreach (var (kind, language, content) in custom)
        {
            services.GetRequiredService<EmailServices.TestEmailTemplates>().Stored[(kind, language)] = content;
        }

        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IEmailComposer>().ComposeAsync(request);
    }

    [Fact]
    public async Task ConfirmationInPolishGreetsByNameAndLinksTheButton()
    {
        var recipient = new EmailRecipient("anna@test.local", "Anna", "Nowak", Language.Pl);
        const string url = "https://wydarzenia.test/Account/ConfirmEmail?userId=1&code=abc";

        var email = await BuildAsync(new EmailRequest(recipient, EmailKinds.Confirm, url));

        Assert.Equal(("anna@test.local", "Anna Nowak"), (email.To, email.ToName));
        Assert.Equal("Potwierdź adres e-mail – Wydarzenia UBB", email.Subject);
        Assert.Contains("<html lang=\"pl\">", email.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("Dzień dobry, Anna!", Visible(email), StringComparison.Ordinal);
        Assert.Contains("href=\"https://wydarzenia.test/Account/ConfirmEmail?userId=1&amp;code=abc\"", email.HtmlBody, StringComparison.Ordinal);
        Assert.Contains(url, email.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SavedTemplateReplacesDefaultTextOnlyInItsLanguage()
    {
        var term = new EmailReservationTerm("Druk 3D", null, new DateOnly(2030, 5, 20), new TimeOnly(10, 0), new TimeOnly(11, 30), "A, sala 016", 2);
        var custom = new EmailTemplateContent(
            "Rezerwacja: {Tytuł}", "Do zobaczenia", "Czekamy {Data}, {Godziny}, {Miejsce}. Miejsc: {LiczbaMiejsc}.", "Zobacz rezerwacje", null);
        var polish = new EmailRecipient("anna@test.local", "Anna", "Nowak", Language.Pl);
        var english = new EmailRecipient("john@test.local", "John", "Smith", Language.En);

        var changed = await BuildAsync(
            new EmailRequest(polish, EmailKinds.ReservationConfirmed, "https://wydarzenia.test/reservations", Reservation: term),
            (EmailKinds.ReservationConfirmed, Language.Pl, custom));
        var standard = await BuildAsync(
            new EmailRequest(english, EmailKinds.ReservationConfirmed, "https://wydarzenia.test/reservations", Reservation: term),
            (EmailKinds.ReservationConfirmed, Language.Pl, custom));

        Assert.Equal("Rezerwacja: Druk 3D", changed.Subject);
        Assert.Contains("Czekamy poniedziałek, 20 maja 2030, 10:00–11:30, A, sala 016. Miejsc: 2.", changed.TextBody, StringComparison.Ordinal);
        Assert.Contains("Zobacz rezerwacje", Visible(changed), StringComparison.Ordinal);
        Assert.DoesNotContain("Moje rezerwacje do terminu", changed.TextBody, StringComparison.Ordinal);
        Assert.Equal("Booking confirmed – UBB Events", standard.Subject);
    }

    [Fact]
    public async Task RecipientLanguageWinsOverCurrentCulture()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("pl");
        var recipient = new EmailRecipient("john@test.local", "John", "Smith", Language.En);

        var email = await BuildAsync(new EmailRequest(recipient, EmailKinds.Reset, "https://wydarzenia.test/Account/ResetPassword"));

        Assert.Equal("Password reset – UBB Events", email.Subject);
        Assert.Contains("Hello John,", email.TextBody, StringComparison.Ordinal);
        Assert.Equal("pl", CultureInfo.CurrentUICulture.Name);
    }

    [Fact]
    public async Task CodeEmailWithoutNameHasNoButton()
    {
        var recipient = new EmailRecipient("anna@test.local", null, null, Language.Pl);

        var email = await BuildAsync(new EmailRequest(recipient, EmailKinds.ResetCode, Code: "123456"));

        Assert.Null(email.ToName);
        Assert.Contains("Dzień dobry!", Visible(email), StringComparison.Ordinal);
        Assert.Contains("123456", email.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("<a ", email.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NameIsEncodedInHtml()
    {
        var recipient = new EmailRecipient("anna@test.local", "<b>Anna</b>", "Nowak", Language.Pl);

        var email = await BuildAsync(new EmailRequest(recipient, EmailKinds.Confirm, "https://wydarzenia.test/"));

        Assert.Contains("&lt;b&gt;Anna&lt;/b&gt;", email.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>Anna", email.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InactiveAccountWarningGivesDeletionDateAndSignInButton()
    {
        var recipient = new EmailRecipient("anna@test.local", "Anna", "Nowak", Language.Pl);

        var email = await BuildAsync(new EmailRequest(
            recipient, EmailKinds.AccountInactive, "https://wydarzenia.test/Account/Login", Values: [new DateOnly(2030, 6, 19)]));

        Assert.Equal("Konto nieaktywne – Wydarzenia UBB", email.Subject);
        Assert.Contains("Jeśli nie zalogujesz się do 19.06.2030, usuniemy konto", Visible(email), StringComparison.Ordinal);
        Assert.Contains("href=\"https://wydarzenia.test/Account/Login\"", email.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReturnedOfferQuotesTheReason()
    {
        var recipient = new EmailRecipient("anna@test.local", "Anna", "Nowak", Language.Pl);

        var email = await BuildAsync(new EmailRequest(
            recipient, EmailKinds.OfferReturned, "https://wydarzenia.test/offers/7", Values: ["Druk 3D"], Quote: "Uzupełnij opis."));

        Assert.Equal("Oferta do poprawy – Wydarzenia UBB", email.Subject);
        Assert.Contains("Koordynator zwrócił ofertę „Druk 3D” do poprawy.", Visible(email), StringComparison.Ordinal);
        Assert.Contains("Uzupełnij opis.", Visible(email), StringComparison.Ordinal);
        Assert.Contains("Uzupełnij opis.", email.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TermsAreListedInRecipientLanguageWithCancelledOnesMarked()
    {
        var recipient = new EmailRecipient("john@test.local", "John", "Smith", Language.En);
        TermLine[] terms =
        [
            new(new DateOnly(2030, 5, 20), new TimeOnly(10, 0), new TimeOnly(11, 30), "Budynek L, L-101", false),
        new(new DateOnly(2030, 5, 21), new TimeOnly(9, 0), new TimeOnly(10, 0), "Namiot", true),
    ];

        var email = await BuildAsync(new EmailRequest(
            recipient, EmailKinds.OfferTermsChanged, "https://wydarzenia.test/offers/7", Values: ["Druk 3D"], Terms: terms));

        Assert.Contains("<li", email.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("- Monday, 20 May 2030, 10:00–11:30, Budynek L, L-101", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("- Tuesday, 21 May 2030, 09:00–10:00, Namiot (cancelled)", email.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MovedTermShowsNewAndPreviousTerm()
    {
        var recipient = new EmailRecipient("anna@test.local", "Anna", "Nowak", Language.Pl);
        var previous = new TermLine(new DateOnly(2030, 5, 20), new TimeOnly(10, 0), new TimeOnly(11, 0), "Budynek L, L-101", false);
        var term = new EmailReservationTerm(
            "Druk 3D", null, new DateOnly(2030, 5, 21), new TimeOnly(12, 0), new TimeOnly(13, 0), "Namiot", 2, Previous: previous);

        var email = await BuildAsync(new EmailRequest(
            recipient, EmailKinds.TermMoved, "https://wydarzenia.test/reservations", Quote: "Awaria sali.", Reservation: term));

        Assert.Contains("wtorek, 21 maja 2030, godz. 12:00–13:00. Miejsce: Namiot", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("Poprzednio: poniedziałek, 20 maja 2030, 10:00–11:00, Budynek L, L-101", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("Awaria sali.", email.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OfferWithoutTermsSaysSoAndOtherEmailsHaveNoList()
    {
        var recipient = new EmailRecipient("anna@test.local", "Anna", "Nowak", Language.Pl);

        var empty = await BuildAsync(new EmailRequest(
            recipient, EmailKinds.OfferTermsChanged, "https://wydarzenia.test/offers/7", Values: ["Druk 3D"], Terms: []));
        var other = await BuildAsync(new EmailRequest(recipient, EmailKinds.Confirm, "https://wydarzenia.test/"));

        Assert.Contains("<li", empty.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("<li", other.HtmlBody, StringComparison.Ordinal);
    }
}