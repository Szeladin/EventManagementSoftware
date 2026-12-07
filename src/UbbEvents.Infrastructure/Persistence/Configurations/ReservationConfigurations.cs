using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;
using UbbEvents.Domain.Accounts;

namespace UbbEvents.Infrastructure.Persistence.Configurations;

internal sealed class ReservationConfiguration : IEntityTypeConfiguration<Reservation>
{
    public void Configure(EntityTypeBuilder<Reservation> builder)
    {
        builder.ToTable("Reservations", t =>
        {
            t.HasCheckConstraint("CK_Reservations_Counts", "[ParticipantsCount] > 0 AND [GuardiansCount] >= 0");
            t.HasCheckConstraint(
                "CK_Reservations_Target",
                "([SlotId] IS NOT NULL AND [PathId] IS NULL) OR ([SlotId] IS NULL AND [PathId] IS NOT NULL)");
        });
        builder.HasKey(r => r.Id);

        builder.Property(r => r.UserId).HasMaxLength(450);
        builder.Property(r => r.Kind).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(r => r.InstitutionName).HasMaxLength(Reservation.InstitutionNameMaxLength);
        builder.Property(r => r.InstitutionAddress).HasMaxLength(Reservation.InstitutionAddressMaxLength);
        builder.Property(r => r.GroupDescription).HasMaxLength(Reservation.GroupDescriptionMaxLength);
        builder.Property(r => r.CancellationNote).HasMaxLength(Reservation.NoteMaxLength);
        builder.HasRowVersion();

        builder.HasOne<Slot>().WithMany().HasForeignKey(r => r.SlotId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Account>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<EducationPath>().WithMany().HasForeignKey(r => r.PathId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(r => new { r.SlotId, r.Status });
        builder.HasIndex(r => new { r.PathId, r.Status });
        builder.HasIndex(r => r.UserId);
    }
}

internal sealed class WaitlistEntryConfiguration : IEntityTypeConfiguration<WaitlistEntry>
{
    public void Configure(EntityTypeBuilder<WaitlistEntry> builder)
    {
        builder.ToTable("WaitlistEntries", t =>
            t.HasCheckConstraint("CK_WaitlistEntries_Counts", "[ParticipantsCount] > 0 AND [GuardiansCount] >= 0"));
        builder.HasKey(w => w.Id);

        builder.Property(w => w.UserId).HasMaxLength(450);
        builder.Property(w => w.Kind).HasConversion<string>().HasMaxLength(16).IsRequired();

        builder.Property(w => w.Status).HasConversion<string>().HasMaxLength(16).IsRequired().IsConcurrencyToken();
        builder.Property(w => w.InstitutionName).HasMaxLength(Reservation.InstitutionNameMaxLength);
        builder.Property(w => w.InstitutionAddress).HasMaxLength(Reservation.InstitutionAddressMaxLength);
        builder.Property(w => w.GroupDescription).HasMaxLength(Reservation.GroupDescriptionMaxLength);

        builder.HasOne<Slot>().WithMany().HasForeignKey(w => w.SlotId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Account>().WithMany().HasForeignKey(w => w.UserId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(w => new { w.SlotId, w.Status, w.CreatedAt });
        builder.HasIndex(w => new { w.SlotId, w.UserId }).IsUnique().HasFilter("[Status] = 'Waiting'");
        builder.HasIndex(w => w.UserId);
    }
}