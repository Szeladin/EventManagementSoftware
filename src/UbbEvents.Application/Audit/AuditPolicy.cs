using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Configuration;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Images;
using UbbEvents.Domain.Locations;
using UbbEvents.Domain.Notifications;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Privacy;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Application.Audit;

public sealed record AuditRule(
    string Entity,
    string[]? Hidden = null,
    string[]? Context = null,
    string[]? Ignored = null,
    string? IdProperty = null,
    AuditAction? Action = null)
{
    public bool Hides(string property) => Hidden is not null && Array.IndexOf(Hidden, property) >= 0;

    public bool Ignores(string property) =>
        Array.IndexOf(AuditPolicy.AlwaysIgnored, property) >= 0 || (Ignored is not null && Array.IndexOf(Ignored, property) >= 0);
}

public static class AuditPolicy
{
    public static readonly string[] AlwaysIgnored = ["RowVersion", "UpdatedAt", "UpdatedById", "ReservedPlaces"];

    public static readonly IReadOnlyDictionary<Type, AuditRule> Rules = new Dictionary<Type, AuditRule>
    {
        [typeof(Offer)] = new(AuditEntities.Offer),
        [typeof(OfferLeader)] = new(AuditEntities.OfferLeader, Hidden: [nameof(OfferLeader.FirstName), nameof(OfferLeader.LastName), nameof(OfferLeader.Email)],
            Context: [nameof(OfferLeader.OfferId)]),
        [typeof(OfferEquipment)] = new(AuditEntities.OfferEquipment),
        [typeof(Slot)] = new(AuditEntities.Slot, Context: [nameof(Slot.OfferId)]),
        [typeof(EducationPath)] = new(AuditEntities.Path, Context: [nameof(EducationPath.MainEventId)]),
        [typeof(PathSlot)] = new(AuditEntities.PathSlot),
        [typeof(PathPoint)] = new(AuditEntities.PathPoint, Context: [nameof(PathPoint.PathId)]),
        [typeof(Reservation)] = new(
            AuditEntities.Reservation,
            Hidden:
            [
                nameof(Reservation.UserId), nameof(Reservation.InstitutionName), nameof(Reservation.InstitutionAddress),
                nameof(Reservation.GroupDescription), nameof(Reservation.CancellationNote),
            ],
            Context: [nameof(Reservation.SlotId), nameof(Reservation.PathId)],
            Ignored: [nameof(Reservation.ReminderSentAt)]),
        [typeof(Edition)] = new(AuditEntities.Edition),
        [typeof(MainEvent)] = new(AuditEntities.MainEvent, Context: [nameof(MainEvent.EditionId)]),
        [typeof(TimeWindow)] = new(AuditEntities.TimeWindow, Context: [nameof(TimeWindow.EditionId), nameof(TimeWindow.Kind)]),
        [typeof(Building)] = new(AuditEntities.Building),
        [typeof(Location)] = new(AuditEntities.Location),
        [typeof(Unit)] = new(AuditEntities.Unit),
        [typeof(ScienceField)] = new(AuditEntities.ScienceField),
        [typeof(ActivityType)] = new(AuditEntities.ActivityType),
        [typeof(TargetGroup)] = new(AuditEntities.TargetGroup),
        [typeof(EquipmentType)] = new(AuditEntities.EquipmentType),
        [typeof(AppSettings)] = new(AuditEntities.Settings),
        [typeof(EmailTemplate)] = new(AuditEntities.EmailTemplate, Context: [nameof(EmailTemplate.Kind), nameof(EmailTemplate.Language)]),
        [typeof(Account)] = new(
            AuditEntities.Account,
            Hidden: [nameof(Account.FirstName), nameof(Account.LastName)],
            Ignored: [nameof(Account.LastLoginAt), nameof(Account.InactivityWarnedAt)]),
        [typeof(CoordinatorScope)] = new(AuditEntities.CoordinatorScope),
        [typeof(StoredImage)] = new(AuditEntities.Image),
        [typeof(PrivacyClauseVersion)] = new(AuditEntities.ClauseVersion, Hidden: [nameof(PrivacyClauseVersion.ContentPl), nameof(PrivacyClauseVersion.ContentEn)]),
    };
}