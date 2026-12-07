using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Domain.Tests.Notifications;

public class EmailTemplateTests
{
    private const string User = "user-1";
    private static readonly DateTimeOffset Now = new(2027, 5, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly EmailKind Accepted = EmailKinds.Find(EmailKinds.OfferAccepted)!;
    private static readonly EmailKind Moved = EmailKinds.Find(EmailKinds.TermMoved)!;
    private static readonly EmailKind Code = EmailKinds.Find(EmailKinds.ResetCode)!;

    private static EmailTemplateContent Content(
        string subject = "Zaakceptowano: {Tytuł}", string intro = "Oferta „{Tytuł}” została zaakceptowana.",
        string? button = "Zobacz ofertę", string? note = null) =>
        new(subject, "Oferta zaakceptowana", intro, button, note);

    [Fact]
    public void KindCodesAreUnique()
    {
        Assert.Equal(EmailKinds.All.Count, EmailKinds.All.Select(k => k.Code).Distinct().Count());
    }

    [Fact]
    public void FieldNamesAreUniqueWithinKind()
    {
        foreach (var kind in EmailKinds.All)
        {
            var names = kind.Fields.SelectMany(f => new[] { f.NamePl, f.NameEn }).Distinct(StringComparer.OrdinalIgnoreCase);
            Assert.Equal(kind.Fields.Select(f => f.Index).Distinct().Count(), kind.Fields.Count);
            Assert.True(names.Count() >= kind.Fields.Count);
        }
    }

    [Fact]
    public void ResetCodeIsNotEditable()
    {
        Assert.DoesNotContain(EmailKinds.Editable, k => k.Code == EmailKinds.ResetCode);
        Assert.Equal(EmailKinds.All.Count - 1, EmailKinds.Editable.Count);
    }

    [Fact]
    public void CreateKeepsTrimmedContent()
    {
        var template = EmailTemplate.Create(Accepted, Language.Pl, Content(subject: "  Zaakceptowano: {Tytuł} ", note: " "), User, Now);

        Assert.Equal(EmailKinds.OfferAccepted, template.Kind);
        Assert.Equal(Language.Pl, template.Language);
        Assert.Equal("Zaakceptowano: {Tytuł}", template.Subject);
        Assert.Null(template.Note);
        Assert.Equal(Now, template.UpdatedAt);
        Assert.Equal(User, template.UpdatedById);
    }

    [Theory]
    [InlineData("Zaakceptowano: {Termin}")]
    [InlineData("Zaakceptowano: {Edycja}")]
    public void FieldOutsideKindIsRejected(string subject)
    {
        var ex = Assert.Throws<DomainException>(() => EmailTemplate.Create(Accepted, Language.Pl, Content(subject: subject), User, Now));

        Assert.Equal(DomainErrors.UnknownTemplateField, ex.Code);
    }

    [Fact]
    public void FieldInNoteIsChecked()
    {
        var ex = Assert.Throws<DomainException>(
            () => EmailTemplate.Create(Accepted, Language.Pl, Content(note: "Sala: {Miejsce}"), User, Now));

        Assert.Equal(DomainErrors.UnknownTemplateField, ex.Code);
    }

    [Fact]
    public void ButtonTextCannotContainFields()
    {
        var ex = Assert.Throws<DomainException>(
            () => EmailTemplate.Create(Accepted, Language.Pl, Content(button: "Zobacz {Tytuł}"), User, Now));

        Assert.Equal(DomainErrors.UnknownTemplateField, ex.Code);
    }

    [Fact]
    public void ButtonTextIsRequiredWhenKindHasButton()
    {
        var ex = Assert.Throws<DomainException>(() => EmailTemplate.Create(Accepted, Language.Pl, Content(button: " "), User, Now));

        Assert.Equal(DomainErrors.NameRequired, ex.Code);
    }

    [Fact]
    public void ButtonTextIsDroppedWhenKindHasNoButton()
    {
        var template = EmailTemplate.Create(
            Code, Language.Pl, new EmailTemplateContent("Kod", "Kod do zmiany hasła", "Wpisz kod.", "Przycisk", null), User, Now);

        Assert.Null(template.Button);
    }

    [Fact]
    public void TooLongSubjectIsRejected()
    {
        var subject = new string('a', EmailTemplate.SubjectMaxLength + 1);

        var ex = Assert.Throws<DomainException>(() => EmailTemplate.Create(Accepted, Language.Pl, Content(subject: subject), User, Now));

        Assert.Equal(DomainErrors.TextTooLong, ex.Code);
    }

    [Fact]
    public void UpdateReplacesContentAndAuthor()
    {
        var template = EmailTemplate.Create(Accepted, Language.En, Content(), User, Now);

        template.Update(Accepted, Content(subject: "Accepted: {Title}"), "user-2", Now.AddHours(1));

        Assert.Equal("Accepted: {Title}", template.Subject);
        Assert.Equal("user-2", template.UpdatedById);
        Assert.Equal(Now.AddHours(1), template.UpdatedAt);
    }

    [Fact]
    public void FailedUpdateLeavesTemplateUnchanged()
    {
        var template = EmailTemplate.Create(Accepted, Language.Pl, Content(), User, Now);

        Assert.Throws<DomainException>(() => template.Update(Accepted, Content(intro: "{Nieznane}"), "user-2", Now.AddHours(1)));

        Assert.Equal("Oferta „{Tytuł}” została zaakceptowana.", template.Intro);
        Assert.Equal(User, template.UpdatedById);
    }

    [Theory]
    [InlineData("Termin: {Data}, {Godziny}", "Termin: sobota, 10:00–10:45")]
    [InlineData("Date: {Date}, {Time}", "Date: sobota, 10:00–10:45")]
    [InlineData("{tytuł} / {TITLE}", "Chemia / Chemia")]
    [InlineData("Poprzednio: {PoprzedniTermin}", "Poprzednio: piątek")]
    [InlineData("Miejsc: {LiczbaMiejsc}", "Miejsc: 3")]
    public void RenderPutsValuesInPlaceOfFields(string text, string expected)
    {
        object[] values = ["Chemia", "sobota", "10:00–10:45", "Sala 12", 3, "piątek"];

        Assert.Equal(expected, EmailTemplateText.Render(text, Moved, values));
    }

    [Fact]
    public void RenderLeavesUnknownFieldsAndBracesAsTheyAre()
    {
        Assert.Equal("{Zajęcia} {} { Tytuł }", EmailTemplateText.Render("{Zajęcia} {} { Tytuł }", Moved, ["Chemia"]));
    }

    [Fact]
    public void RenderDoesNotExpandFieldsInsideValues()
    {
        Assert.Equal("Oferta {Tytuł}", EmailTemplateText.Render("Oferta {Tytuł}", Accepted, ["{Tytuł}"]));
    }

    [Fact]
    public void UnknownFieldsAreListedOnce()
    {
        Assert.Equal(["{Sala}", "{Kod}"], EmailTemplateText.UnknownFields("{Sala} {Tytuł} {Kod} {Sala}", Accepted));
        Assert.Empty(EmailTemplateText.UnknownFields(null, Accepted));
    }

    [Fact]
    public void DefaultTextGetsNamedFieldsInTemplateLanguage()
    {
        const string text = "Nowy termin: {1}, godz. {2}. Miejsce: {3}. Poprzednio: {5}.";

        Assert.Equal(
            "Nowy termin: {Data}, godz. {Godziny}. Miejsce: {Miejsce}. Poprzednio: {PoprzedniTermin}.",
            EmailTemplateText.FromPositional(text, Moved, english: false));
        Assert.Equal(
            "Nowy termin: {Date}, godz. {Time}. Miejsce: {Place}. Poprzednio: {PreviousTerm}.",
            EmailTemplateText.FromPositional(text, Moved, english: true));
    }
}