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
using UbbEvents.Application.Tests.Images;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Locations;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Privacy;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Tests.Persistence;

public sealed class FakeDatabase : IUnitOfWorkFactory
{
    public FakeDictionaryRepository Dictionaries { get; } = new();

    public FakeEditionRepository Editions { get; } = new();

    public FakeBuildingRepository Buildings { get; } = new();

    public FakeLocationRepository Locations { get; } = new();

    public FakeAuditLog AuditLog { get; } = new();

    public FakeEmailOutbox Emails { get; } = new();

    public FakeAppSettingsRepository Settings { get; } = new();

    public FakeAccountRepository Accounts { get; } = new();

    public FakeScopeRepository Scopes { get; } = new();
    public FakeOfferRepository Offers { get; } = new();
    public FakeImageRepository Images { get; } = new();
    public FakeSlotRepository Slots { get; } = new();
    public FakeReservationRepository Reservations { get; } = new();
    public FakeWaitlistRepository Waitlist { get; } = new();
    public FakeClauseRepository Clauses { get; } = new();

    public FakePathRepository Paths { get; } = new();
    public FakeConsentRepository Consents { get; } = new();
    public FakeEmailTemplateRepository EmailTemplates { get; } = new();
    public Result NextSave { get; set; } = Result.Success;

    public int ConflictingSaves { get; set; }

    public int Saves { get; private set; }

    public Task<IUnitOfWork> BeginAsync(CancellationToken ct = default) => Task.FromResult<IUnitOfWork>(new Work(this));

    public Task<Result> SerializableAsync(Func<IUnitOfWork, Task<Result>> action, CancellationToken ct = default) =>
        InTransactionAsync(action);

    public int Transactions { get; private set; }

    public Task<Result> TransactionAsync(Func<IUnitOfWork, Task<Result>> action, CancellationToken ct = default)
    {
        Transactions++;
        return InTransactionAsync(action);
    }

    private async Task<Result> InTransactionAsync(Func<IUnitOfWork, Task<Result>> action)
    {
        var before = FakeSnapshot.Of(this);
        var succeeded = false;
        try
        {
            var result = await action(new Work(this));
            succeeded = result.Succeeded;
            return result;
        }
        finally
        {
            if (!succeeded)
            {
                before.Restore();
            }
        }
    }

    private sealed class Work(FakeDatabase database) : IUnitOfWork
    {
        private FakeSnapshot saved = FakeSnapshot.Of(database);

        public IDictionaryRepository Dictionaries => database.Dictionaries;

        public IEditionRepository Editions => database.Editions;
        public IBuildingRepository Buildings => database.Buildings;

        public ILocationRepository Locations => database.Locations;

        public IAuditLog AuditLog => database.AuditLog;

        public IEmailOutbox Emails => database.Emails;

        public IAppSettingsRepository Settings => database.Settings;

        public IAccountRepository Accounts => database.Accounts;

        public ICoordinatorScopeRepository Scopes => database.Scopes;
        public IOfferRepository Offers => database.Offers;
        public IImageRepository Images => database.Images;
        public ISlotRepository Slots => database.Slots;
        public IReservationRepository Reservations => database.Reservations;
        public IWaitlistRepository Waitlist => database.Waitlist;
        public IPathRepository Paths => database.Paths;
        public IClauseRepository Clauses => database.Clauses;
        public IConsentRepository Consents => database.Consents;
        public IEmailTemplateRepository EmailTemplates => database.EmailTemplates;
        public Task<Result> SaveAsync(CancellationToken ct = default)
        {
            database.Saves++;
            var result = database.NextSave;
            if (database.ConflictingSaves > 0)
            {
                database.ConflictingSaves--;
                result = Result.Fail(AppErrors.Concurrency);
            }

            if (result.Succeeded)
            {
                saved = FakeSnapshot.Of(database);
            }
            else
            {
                saved.Restore();
            }

            return Task.FromResult(result);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
public sealed class FakeReservationRepository : IReservationRepository
{
    public List<Reservation> Added { get; } = [];

    public Dictionary<int, int> FreePlaces { get; } = [];

    public Dictionary<int, SlotToReserve> Slots { get; } = [];

    public Task<Reservation?> FindAsync(int id, CancellationToken ct = default) => Task.FromResult(Added.Find(r => r.Id == id));

    public Task<SlotToReserve?> FindSlotAsync(int slotId, CancellationToken ct = default) => Task.FromResult(Slots.GetValueOrDefault(slotId));

    public Dictionary<int, SlotToReserve> OutsideProgram { get; } = [];

    public Task<SlotToReserve?> FindAnySlotAsync(int slotId, CancellationToken ct = default) =>
        Task.FromResult(Slots.GetValueOrDefault(slotId) ?? OutsideProgram.GetValueOrDefault(slotId));

    public Task<int> CountActiveAsync(string userId, int slotId, CancellationToken ct = default) =>
        Task.FromResult(Added.Count(r => r.UserId == userId && r.SlotId == slotId && r.IsActive));

    public Task<bool> HasActivePrivateOnSlotAsync(string userId, int slotId, CancellationToken ct = default) =>
        Task.FromResult(Added.Any(r => r.UserId == userId && r.SlotId == slotId && r.Kind == ReservationKind.Private && r.IsActive));

    public Task<bool> HasActivePrivateOnPathAsync(string userId, int pathId, CancellationToken ct = default) =>
        Task.FromResult(Added.Any(r => r.UserId == userId && r.PathId == pathId && r.Kind == ReservationKind.Private && r.IsActive));

    public void Add(Reservation reservation) => Added.Add(reservation);

    public Task<bool> TryTakeSlotPlacesAsync(int slotId, int places, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(places);
        if (FreePlaces.GetValueOrDefault(slotId) < places)
        {
            return Task.FromResult(false);
        }

        FreePlaces[slotId] -= places;
        return Task.FromResult(true);
    }

    public Task ReturnSlotPlacesAsync(int slotId, int places, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(places);
        var capacity = Slots.TryGetValue(slotId, out var found)
            ? found.Slot.Capacity
            : Paths.Values.SelectMany(p => p.Terms).FirstOrDefault(t => t.SlotId == slotId)?.Capacity;
        var free = FreePlaces.GetValueOrDefault(slotId) + places;
        if (capacity is not int limit || free > limit)
        {
            throw new InvalidOperationException($"Termin {slotId} nie ma {places} zajętych miejsc do zwolnienia.");
        }

        FreePlaces[slotId] = free;
        return Task.CompletedTask;
    }

    public Dictionary<int, PathToReserve> Paths { get; } = [];

    public Dictionary<int, int> PathFree { get; } = [];

    public HashSet<int> TakenPaths { get; } = [];

    public Task<PathToReserve?> FindPathAsync(int pathId, CancellationToken ct = default) => Task.FromResult(Paths.GetValueOrDefault(pathId));

    public const int WithoutLimit = 1000;

    public async Task<bool> TryTakePathPlacesAsync(
        int pathId, int places, bool firstBooking, IReadOnlyCollection<int> slotIds, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(places);
        var exclusive = Paths.GetValueOrDefault(pathId)?.Path.Mode == PathMode.Exclusive;
        if ((firstBooking && exclusive && TakenPaths.Contains(pathId)) || PathFree.GetValueOrDefault(pathId) < places
            || slotIds.Any(s => FreePlaces.GetValueOrDefault(s) < places))
        {
            return false;
        }

        PathFree[pathId] -= places;
        TakenPaths.Add(pathId);
        foreach (var slotId in slotIds)
        {
            await TryTakeSlotPlacesAsync(slotId, places, ct);
        }

        return true;
    }

    public async Task ReturnPathPlacesAsync(int pathId, int places, IReadOnlyCollection<int> slotIds, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(places);
        var free = PathFree.GetValueOrDefault(pathId) + places;
        if (!Paths.TryGetValue(pathId, out var found) || free > (found.Path.Capacity ?? WithoutLimit))
        {
            throw new InvalidOperationException($"Ścieżka {pathId} nie ma {places} zajętych miejsc do zwolnienia.");
        }

        PathFree[pathId] = free;
        foreach (var slotId in slotIds)
        {
            await ReturnSlotPlacesAsync(slotId, places, ct);
        }
    }

    public Task<IReadOnlyList<Reservation>> ActiveOnPathAsync(int pathId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Reservation>>([.. Added.Where(r => r.PathId == pathId && r.IsActive)]);

    public List<ReminderCandidate> ReminderCandidates { get; } = [];

    public Task<IReadOnlyList<ReminderCandidate>> ReminderCandidatesAsync(DateOnly today, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ReminderCandidate>>([.. ReminderCandidates.Where(c => Added.Find(r => r.Id == c.ReservationId)?.ReminderSentAt is null)]);
}

public sealed class FakeWaitlistRepository : IWaitlistRepository
{
    public List<WaitlistEntry> Stored { get; } = [];

    public Task<WaitlistEntry?> FindAsync(int id, CancellationToken ct = default) => Task.FromResult(Stored.Find(e => e.Id == id));

    public Task<WaitlistEntry?> FindWaitingAsync(string userId, int slotId, CancellationToken ct = default) =>
        Task.FromResult(Stored.Find(e => e.UserId == userId && e.SlotId == slotId && e.IsWaiting));

    public Task<IReadOnlyList<WaitlistEntry>> WaitingForSlotAsync(int slotId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<WaitlistEntry>>([.. Stored.Where(e => e.SlotId == slotId && e.IsWaiting).OrderBy(e => e.CreatedAt)]);

    public Task<IReadOnlyList<int>> SlotsWithWaitingAsync(int limit, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<int>>([.. Stored.Where(e => e.IsWaiting).Select(e => e.SlotId).Distinct().Take(limit)]);

    public void Add(WaitlistEntry entry) => Stored.Add(entry);
}

public sealed class FakeClauseRepository : IClauseRepository
{
    public List<PrivacyClauseVersion> Added { get; } = [];

    public int Last { get; set; } = 1;

    public Task<int> LastNumberAsync(CancellationToken ct = default) => Task.FromResult(Last);

    public void Add(PrivacyClauseVersion version) => Added.Add(version);
}

public sealed class FakePathRepository : IPathRepository
{
    public List<EducationPath> Stored { get; } = [];

    public List<PathTerm> Terms { get; } = [];

    public HashSet<int> WithReservations { get; } = [];

    public List<EducationPath> Touched { get; } = [];

    public Task<EducationPath?> FindAsync(int id, CancellationToken ct = default) => Task.FromResult(Stored.Find(p => p.Id == id));

    public Task<IReadOnlyList<PathTerm>> TermsAsync(IReadOnlyCollection<int> slotIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PathTerm>>([.. Terms.Where(t => slotIds.Contains(t.SlotId))]);

    public Task<bool> HadReservationsAsync(int pathId, CancellationToken ct = default) => Task.FromResult(WithReservations.Contains(pathId));

    public Dictionary<int, ReservationKinds> Kinds { get; } = [];

    public Task<ReservationKinds> ReservedKindsAsync(int pathId, CancellationToken ct = default) =>
        Task.FromResult(Kinds.GetValueOrDefault(pathId));

    public void Touch(EducationPath path) => Touched.Add(path);

    public void Add(EducationPath path) => Stored.Add(path);

    public void Remove(EducationPath path) => Stored.Remove(path);
}

public sealed class FakeWaitlistSignal : IWaitlistSignal
{
    public int Signals { get; private set; }

    public void PlacesFreed() => Signals++;
}

public sealed class FakeEmailTemplateRepository : IEmailTemplateRepository
{
    public List<EmailTemplate> Stored { get; } = [];

    public Task<EmailTemplate?> FindAsync(string kind, Language language, CancellationToken ct = default) =>
        Task.FromResult(Stored.Find(t => t.Kind == kind && t.Language == language));

    public bool TrySetVersion(EmailTemplate emailTemplate, string? rowVersion) => rowVersion == FakeEditionRepository.CurrentVersion;

    public void Add(EmailTemplate emailTemplate) => Stored.Add(emailTemplate);

    public void Remove(EmailTemplate emailTemplate) => Stored.Remove(emailTemplate);
}

public sealed class FakeConsentRepository : IConsentRepository
{
    public List<Consent> Added { get; } = [];

    public void Add(Consent consent) => Added.Add(consent);
}

public sealed class FakeAccountRepository : IAccountRepository
{
    public Dictionary<string, Account> Stored { get; } = [];

    public Account Add(string id) => Stored[id] = Account.Register(id, "Anna", "Nowak", Language.Pl, DateTimeOffset.UnixEpoch);

    public Task<Account?> FindAsync(string userId, CancellationToken ct = default) => Task.FromResult(Stored.GetValueOrDefault(userId));
}

public sealed class FakeSlotRepository : ISlotRepository
{
    public List<Slot> Added { get; } = [];

    public Task<Slot?> FindAsync(int offerId, int slotId, CancellationToken ct = default) => Task.FromResult<Slot?>(null);

    public void Add(Slot slot) => Added.Add(slot);

    public void Remove(Slot slot) => Added.Remove(slot);

    public Task<int> CountActiveAsync(int offerId, CancellationToken ct = default) => Task.FromResult(Added.Count);

    public Task<IReadOnlyList<Slot>> ForOfferAsync(int offerId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Slot>>([]);

    public Task<IReadOnlyList<PlannedSlot>> OnDaysAsync(IReadOnlyCollection<DateOnly> days, int exceptOfferId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PlannedSlot>>([]);

    public Task<bool> InPublishedPathAsync(IReadOnlyCollection<int> slotIds, CancellationToken ct = default) => Task.FromResult(false);

    public Task RemoveAllAsync(IReadOnlyCollection<Slot> slots, CancellationToken ct = default) => Task.CompletedTask;

    public Task<IReadOnlySet<int>> WithHistoryAsync(IReadOnlyCollection<int> slotIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<int>>(new HashSet<int>());

    public Task<IReadOnlyList<PlannedSlot>> OverlappingAsync(
        DateOnly day, TimeOnly startTime, TimeOnly endTime, int exceptSlotId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PlannedSlot>>([]);

    public Task<IReadOnlyList<SlotConflictItem>> DescribeAsync(IReadOnlyList<SlotConflict> conflicts, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<SlotConflictItem>>([]);

    public Task<SlotPlace?> PlaceAsync(int locationId, CancellationToken ct = default) => Task.FromResult<SlotPlace?>(null);

    public Task<int> HeldPlacesAsync(int slotId, CancellationToken ct = default) => Task.FromResult(0);

    public Task<ReservationKinds> ReservedKindsAsync(int slotId, CancellationToken ct = default) => Task.FromResult(ReservationKinds.None);

    public Task<bool> OfferInActivePathAsync(int offerId, CancellationToken ct = default) => Task.FromResult(false);

    public Task<bool> IsInPathAsync(int slotId, CancellationToken ct = default) => Task.FromResult(false);

    public Task<IReadOnlyList<Reservation>> AffectedAsync(int slotId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<Reservation>>([]);

    public Task<IReadOnlyList<PathWithTerms>> ActivePathsAsync(int slotId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PathWithTerms>>([]);

    public Task<string> PlaceNameAsync(int locationId, CancellationToken ct = default) => Task.FromResult("Sala");

    public Task<IReadOnlyList<TermLine>> TermsAsync(int offerId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<TermLine>>([]);
}

public sealed class FakeDictionaryRepository : IDictionaryRepository
{
    private readonly Dictionary<(DictionaryKind Kind, int Id), DictionaryEntry> stored = [];

    public List<DictionaryEntry> Added { get; } = [];

    public List<DictionaryEntry> Removed { get; } = [];

    public DictionaryEntry Store(DictionaryKind kind, int id, string namePl)
    {
        var entry = DictionaryEntry.Create(kind, namePl, null, 10);
        stored[(kind, id)] = entry;
        return entry;
    }

    public Task<DictionaryEntry?> FindAsync(DictionaryKind kind, int id, CancellationToken ct = default) =>
        Task.FromResult(stored.GetValueOrDefault((kind, id)));

    public Task<bool> NameTakenAsync(DictionaryKind kind, string namePl, int? exceptId, CancellationToken ct = default) =>
        Task.FromResult(stored.Any(s => s.Key.Kind == kind && s.Key.Id != exceptId
            && string.Equals(s.Value.NamePl, namePl, StringComparison.OrdinalIgnoreCase)));

    public void Add(DictionaryEntry entry) => Added.Add(entry);

    public void Remove(DictionaryEntry entry) => Removed.Add(entry);
}

public sealed class FakeBuildingRepository : IBuildingRepository
{
    private readonly Dictionary<int, Building> stored = [];

    public List<Building> Added { get; } = [];

    public List<Building> Removed { get; } = [];

    public Building Store(int id, string name)
    {
        var building = Building.Create(name, null);
        stored[id] = building;
        return building;
    }

    public Task<Building?> FindAsync(int id, CancellationToken ct = default) => Task.FromResult(stored.GetValueOrDefault(id));

    public Task<bool> ExistsAsync(int id, CancellationToken ct = default) => Task.FromResult(stored.ContainsKey(id));

    public Task<bool> NameTakenAsync(string name, int? exceptId, CancellationToken ct = default) =>
        Task.FromResult(stored.Any(s => s.Key != exceptId && string.Equals(s.Value.Name, name, StringComparison.OrdinalIgnoreCase)));

    public void Add(Building building) => Added.Add(building);

    public void Remove(Building building) => Removed.Add(building);
}

public sealed class FakeLocationRepository : ILocationRepository
{
    private readonly Dictionary<int, Location> stored = [];

    public List<Location> Added { get; } = [];

    public List<Location> Removed { get; } = [];

    public Location Store(int buildingId, int id, string name) => stored[id] = Location.CreatePermanent(buildingId, name, null);

    public Location StoreTemporary(int editionId, int id, string name) => stored[id] = Location.CreateTemporary(editionId, name, null);

    public Task<Location?> FindPermanentAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(Find(id, l => l.Kind == LocationKind.Permanent));

    public Task<Location?> FindInBuildingAsync(int buildingId, int id, CancellationToken ct = default) =>
        Task.FromResult(Find(id, l => l.BuildingId == buildingId));

    public Task<bool> NameTakenInBuildingAsync(int buildingId, string name, int? exceptId, CancellationToken ct = default) =>
        Task.FromResult(NameTaken(l => l.BuildingId == buildingId, name, exceptId));

    public Task<Location?> FindTemporaryAsync(int editionId, int id, CancellationToken ct = default) =>
        Task.FromResult(Find(id, l => l.EditionId == editionId));

    public Task<bool> NameTakenInEditionAsync(int editionId, string name, int? exceptId, CancellationToken ct = default) =>
        Task.FromResult(NameTaken(l => l.EditionId == editionId, name, exceptId));

    private Location? Find(int id, Func<Location, bool> belongs) =>
        stored.TryGetValue(id, out var location) && belongs(location) ? location : null;

    private bool NameTaken(Func<Location, bool> belongs, string name, int? exceptId) =>
        stored.Any(s => s.Key != exceptId && belongs(s.Value) && string.Equals(s.Value.Name, name, StringComparison.OrdinalIgnoreCase));

    public void Add(Location location) => Added.Add(location);

    public void Remove(Location location) => Removed.Add(location);
}

public sealed class FakeAuditLog : IAuditLog
{
    public List<AuditEntry> Entries { get; } = [];

    public void Add(AuditEntry entry) => Entries.Add(entry);
}

public sealed class FakeEmailOutbox : IEmailOutbox
{
    public List<OutgoingEmail> Queued { get; } = [];

    public List<OutgoingEmail> Forgotten { get; } = [];

    public void Enqueue(EmailMessage message, DateTimeOffset now) =>
        Queued.Add(OutgoingEmail.Create(message.To, message.ToName, message.Subject, message.HtmlBody, message.TextBody, now));

    public Task<IReadOnlyList<OutgoingEmail>> DueAsync(DateTimeOffset now, int take, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<OutgoingEmail>>([.. Queued.Where(e => e.Status == EmailStatus.Pending && e.NextAttemptAt <= now).Take(take)]);

    public void Forget(OutgoingEmail email) => Forgotten.Add(email);

    public Task<int> DeleteOldAsync(DateTimeOffset sentBefore, DateTimeOffset failedBefore, CancellationToken ct = default) =>
        Task.FromResult(0);
}