using UbbEvents.Application.Accounts;
using UbbEvents.Application.Audit;
using UbbEvents.Application.Common;
using UbbEvents.Application.Configuration;
using UbbEvents.Application.Dictionaries;
using UbbEvents.Application.Editions;
using UbbEvents.Application.Locations;
using UbbEvents.Application.Notifications;
using UbbEvents.Application.Offers;
using UbbEvents.Application.Paths;
using UbbEvents.Application.Reservations;
using UbbEvents.Application.Images;
using UbbEvents.Application.Schedule;
using UbbEvents.Application.Privacy;

namespace UbbEvents.Application.Persistence;

public interface IUnitOfWork : IAsyncDisposable
{
    IDictionaryRepository Dictionaries { get; }
    IEditionRepository Editions { get; }
    IBuildingRepository Buildings { get; }

    ILocationRepository Locations { get; }

    IAuditLog AuditLog { get; }

    IEmailOutbox Emails { get; }

    IAppSettingsRepository Settings { get; }

    IAccountRepository Accounts { get; }

    ICoordinatorScopeRepository Scopes { get; }
    IOfferRepository Offers { get; }
    IImageRepository Images { get; }
    ISlotRepository Slots { get; }
    IReservationRepository Reservations { get; }
    IWaitlistRepository Waitlist { get; }
    IPathRepository Paths { get; }
    IConsentRepository Consents { get; }
    IClauseRepository Clauses { get; }
    IEmailTemplateRepository EmailTemplates { get; }
    Task<Result> SaveAsync(CancellationToken ct = default);
}

public interface IUnitOfWorkFactory
{
    Task<IUnitOfWork> BeginAsync(CancellationToken ct = default);

    Task<Result> SerializableAsync(Func<IUnitOfWork, Task<Result>> action, CancellationToken ct = default);

    Task<Result> TransactionAsync(Func<IUnitOfWork, Task<Result>> action, CancellationToken ct = default);
}