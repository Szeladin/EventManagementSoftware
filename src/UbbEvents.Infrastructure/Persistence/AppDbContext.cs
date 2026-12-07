using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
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
using UbbEvents.Infrastructure.Identity;

namespace UbbEvents.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser, ApplicationRole, string>(options), IDataProtectionKeyContext
{
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<ScienceField> ScienceFields => Set<ScienceField>();
    public DbSet<ActivityType> ActivityTypes => Set<ActivityType>();
    public DbSet<TargetGroup> TargetGroups => Set<TargetGroup>();
    public DbSet<EquipmentType> EquipmentTypes => Set<EquipmentType>();
    public DbSet<Building> Buildings => Set<Building>();
    public DbSet<Location> Locations => Set<Location>();
    public DbSet<Edition> Editions => Set<Edition>();
    public DbSet<AppSettings> AppSettings => Set<AppSettings>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<CoordinatorScope> CoordinatorScopes => Set<CoordinatorScope>();
    public DbSet<Offer> Offers => Set<Offer>();
    public DbSet<OfferChangeRequest> OfferChangeRequests => Set<OfferChangeRequest>();
    public DbSet<Slot> Slots => Set<Slot>();
    public DbSet<EducationPath> Paths => Set<EducationPath>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<WaitlistEntry> WaitlistEntries => Set<WaitlistEntry>();
    public DbSet<OutgoingEmail> OutgoingEmails => Set<OutgoingEmail>();
    public DbSet<EmailTemplate> EmailTemplates => Set<EmailTemplate>();
    public DbSet<PrivacyClauseVersion> PrivacyClauseVersions => Set<PrivacyClauseVersion>();
    public DbSet<Consent> Consents => Set<Consent>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<StoredImage> StoredImages => Set<StoredImage>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}