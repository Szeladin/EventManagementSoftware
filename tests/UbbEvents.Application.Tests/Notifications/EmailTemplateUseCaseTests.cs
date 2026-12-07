using Microsoft.Extensions.Time.Testing;
using UbbEvents.Application.Common;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Security;
using UbbEvents.Application.Tests.Persistence;
using UbbEvents.Application.Tests.Security;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Common;
using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Tests.Notifications;

public sealed class EmailTemplateUseCaseTests
{
    private static readonly EmailTemplateContent Custom = new(
        "Rezerwacja: {Tytuł}", "Do zobaczenia", "Czekamy {Data} o {Godziny}.", "Moje rezerwacje", null);

    private readonly FakeTimeProvider time = new(new DateTimeOffset(2030, 5, 10, 8, 0, 0, TimeSpan.Zero));
    private const string Version = FakeEditionRepository.CurrentVersion;

    private readonly FakeDatabase database = new();

    private sealed class Queries(FakeDatabase database) : IEmailTemplateQueries
    {
        public Task<IReadOnlyList<EmailTemplateRow>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<EmailTemplateRow>>([.. database.EmailTemplates.Stored.Select(t => new EmailTemplateRow(t.Kind, t.Language, t.UpdatedAt))]);

        public Task<EmailTemplateContent?> FindAsync(string kind, Language language, CancellationToken ct = default) =>
            Task.FromResult(database.EmailTemplates.Stored.Find(t => t.Kind == kind && t.Language == language)?.Content);

        public async Task<EmailTemplateItem?> GetAsync(string kind, Language language, CancellationToken ct = default) =>
            await FindAsync(kind, language, ct) is { } content ? new EmailTemplateItem(content, Version) : null;
    }

    private Task<Result> SaveAsync(string kind, EmailTemplateContent content, Language language = Language.Pl, string? version = null) =>
        new SaveEmailTemplate(database, Access.Guard(Access.Admin), time).ExecuteAsync(new EmailTemplateInput(kind, language, content, version));

    private Task<Result> ResetAsync(string kind, string? version = Version) =>
        new ResetEmailTemplate(database, Access.Guard(Access.Admin)).ExecuteAsync(kind, Language.Pl, version);

    [Fact]
    public async Task EditingNeedsTheEmailPermission()
    {
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            new SaveEmailTemplate(database, Access.Guard(Access.User), time).ExecuteAsync(new EmailTemplateInput(EmailKinds.ReservationConfirmed, Language.Pl, Custom)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => new ListEmailTemplates(new Queries(database), Access.Guard(Access.User)).ExecuteAsync());
    }

    [Fact]
    public async Task FirstSaveCreatesTheOverrideAndNextOneUpdatesIt()
    {
        Assert.True((await SaveAsync(EmailKinds.ReservationConfirmed, Custom)).Succeeded);
        Assert.True((await SaveAsync(EmailKinds.ReservationConfirmed, Custom with { Title = "Do zobaczenia wkrótce" }, version: Version)).Succeeded);
        Assert.True((await SaveAsync(EmailKinds.ReservationConfirmed, Custom, Language.En)).Succeeded);

        Assert.Equal(2, database.EmailTemplates.Stored.Count);
        var polish = database.EmailTemplates.Stored.Single(t => t.Language == Language.Pl);
        Assert.Equal(("Do zobaczenia wkrótce", Access.Admin.UserId, time.GetUtcNow()), (polish.Title, polish.UpdatedById, polish.UpdatedAt));
        var rows = await new ListEmailTemplates(new Queries(database), Access.Guard(Access.Admin)).ExecuteAsync();
        Assert.Equal(2, rows.Count);
    }

    [Fact]
    public async Task UnknownFieldOrKindChangesNothing()
    {
        Assert.Equal(DomainErrors.UnknownTemplateField, (await SaveAsync(EmailKinds.ReservationConfirmed, Custom with { Intro = "Kod: {Kod}" })).Error);
        Assert.Equal(AppErrors.NotFound, (await SaveAsync(EmailKinds.ResetCode, Custom)).Error);
        Assert.Equal(AppErrors.NotFound, (await SaveAsync("Nieznany", Custom)).Error);

        Assert.Empty(database.EmailTemplates.Stored);
        Assert.Equal(0, database.Saves);
    }

    [Fact]
    public async Task ResetRemovesOnlyTheChosenLanguage()
    {
        await SaveAsync(EmailKinds.ReservationConfirmed, Custom);
        await SaveAsync(EmailKinds.ReservationConfirmed, Custom, Language.En);

        Assert.True((await ResetAsync(EmailKinds.ReservationConfirmed)).Succeeded);
        Assert.True((await ResetAsync(EmailKinds.ReservationConfirmed)).Succeeded);

        Assert.Equal(Language.En, Assert.Single(database.EmailTemplates.Stored).Language);
        var get = new GetEmailTemplate(new Queries(database), Access.Guard(Access.Admin));
        Assert.Null(await get.ExecuteAsync(EmailKinds.ReservationConfirmed, Language.Pl));
        Assert.Equal(new EmailTemplateItem(Custom, Version), await get.ExecuteAsync(EmailKinds.ReservationConfirmed, Language.En));
    }

    [Fact]
    public async Task TemplateChangedMeanwhileIsNeitherOverwrittenNorReset()
    {
        const string kind = EmailKinds.ReservationConfirmed;
        Assert.Equal(AppErrors.Concurrency, (await SaveAsync(kind, Custom, version: Version)).Error);
        Assert.True((await SaveAsync(kind, Custom)).Succeeded);

        Assert.Equal(AppErrors.Concurrency, (await SaveAsync(kind, Custom with { Title = "Inny" })).Error);
        Assert.Equal(AppErrors.Concurrency, (await SaveAsync(kind, Custom with { Title = "Inny" }, version: "v0")).Error);
        Assert.Equal(AppErrors.Concurrency, (await ResetAsync(kind, "v0")).Error);
        Assert.Equal(Custom, Assert.Single(database.EmailTemplates.Stored).Content);

        database.NextSave = Result.Fail(AppErrors.DuplicateName);
        Assert.Equal(AppErrors.Concurrency, (await SaveAsync(kind, Custom, Language.En)).Error);
    }
}