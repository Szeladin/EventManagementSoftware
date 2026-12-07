using Microsoft.EntityFrameworkCore;
using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Common;
using UbbEvents.Application.Configuration;
using UbbEvents.Application.Dictionaries;
using UbbEvents.Application.Editions;
using UbbEvents.Application.Images;
using UbbEvents.Application.Locations;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Paths;
using UbbEvents.Application.Persistence;
using UbbEvents.Application.Privacy;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Schedule;
using System.Data;
using UbbEvents.Infrastructure.Accounts;
using UbbEvents.Infrastructure.Audit;
using UbbEvents.Infrastructure.Configuration;
using UbbEvents.Infrastructure.Dictionaries;
using UbbEvents.Infrastructure.Editions;
using UbbEvents.Infrastructure.Locations;
using UbbEvents.Infrastructure.Notifications;
using UbbEvents.Infrastructure.Offers;
using UbbEvents.Infrastructure.Paths;
using UbbEvents.Infrastructure.Privacy;
using UbbEvents.Infrastructure.Reservations;
using UbbEvents.Infrastructure.Images;
using UbbEvents.Infrastructure.Schedule;

namespace UbbEvents.Infrastructure.Persistence;

public sealed class UnitOfWork(AppDbContext db) : IUnitOfWork
{
    private DictionaryRepository? dictionaries;
    private EditionRepository? editions;
    private BuildingRepository? buildings;
    private LocationRepository? locations;
    private AuditLogRepository? auditLog;
    private EmailOutboxRepository? emails;
    private AppSettingsRepository? settings;
    private AccountRepository? accounts;
    private CoordinatorScopeRepository? scopes;
    private OfferRepository? offers;
    private ImageRepository? images;
    private SlotRepository? slots;
    private ReservationRepository? reservations;
    private WaitlistRepository? waitlist;
    private PathRepository? paths;
    private ConsentRepository? consents;
    private ClauseRepository? clauses;
    private EmailTemplateRepository? templates;
    public IAppSettingsRepository Settings => settings ??= new AppSettingsRepository(db);

    public IAccountRepository Accounts => accounts ??= new AccountRepository(db);

    public ICoordinatorScopeRepository Scopes => scopes ??= new CoordinatorScopeRepository(db);
    public IOfferRepository Offers => offers ??= new OfferRepository(db);
    public IImageRepository Images => images ??= new ImageRepository(db);
    public ISlotRepository Slots => slots ??= new SlotRepository(db);
    public IReservationRepository Reservations => reservations ??= new ReservationRepository(db);
    public IWaitlistRepository Waitlist => waitlist ??= new WaitlistRepository(db);
    public IPathRepository Paths => paths ??= new PathRepository(db);
    public IConsentRepository Consents => consents ??= new ConsentRepository(db);
    public IClauseRepository Clauses => clauses ??= new ClauseRepository(db);
    public IEmailTemplateRepository EmailTemplates => templates ??= new EmailTemplateRepository(db);
    public IDictionaryRepository Dictionaries => dictionaries ??= new DictionaryRepository(db);

    public IEditionRepository Editions => editions ??= new EditionRepository(db);

    public IBuildingRepository Buildings => buildings ??= new BuildingRepository(db);

    public ILocationRepository Locations => locations ??= new LocationRepository(db);

    public IAuditLog AuditLog => auditLog ??= new AuditLogRepository(db);

    public IEmailOutbox Emails => emails ??= new EmailOutboxRepository(db);

    public Task<Result> SaveAsync(CancellationToken ct = default) => db.TrySaveAsync(ct);

    public ValueTask DisposeAsync() => db.DisposeAsync();
}

public sealed class UnitOfWorkFactory(IDbContextFactory<AppDbContext> factory) : IUnitOfWorkFactory
{
    public async Task<IUnitOfWork> BeginAsync(CancellationToken ct = default) =>
        new UnitOfWork(await factory.CreateDbContextAsync(ct));

    public Task<Result> SerializableAsync(Func<IUnitOfWork, Task<Result>> action, CancellationToken ct = default) =>
        InTransactionAsync(IsolationLevel.Serializable, action, ct);

    public Task<Result> TransactionAsync(Func<IUnitOfWork, Task<Result>> action, CancellationToken ct = default) =>
        InTransactionAsync(IsolationLevel.ReadCommitted, action, ct);

    private async Task<Result> InTransactionAsync(IsolationLevel isolation, Func<IUnitOfWork, Task<Result>> action, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(isolation, ct);
            var result = await action(new UnitOfWork(db));
            if (result.Succeeded)
            {
                await transaction.CommitAsync(ct);
            }

            return result;
        }
        catch (Exception ex) when (SqlErrors.Classify(ex) == DbFailure.Deadlock)
        {
            return Result.Fail(AppErrors.Concurrency);
        }
    }
}