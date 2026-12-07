using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Images;
using UbbEvents.Domain.Privacy;
using UbbEvents.Infrastructure.Audit;

namespace UbbEvents.Infrastructure.Persistence.Configurations;

internal sealed class PrivacyClauseVersionConfiguration : IEntityTypeConfiguration<PrivacyClauseVersion>
{
    public void Configure(EntityTypeBuilder<PrivacyClauseVersion> builder)
    {
        builder.ToTable("PrivacyClauseVersions");
        builder.HasKey(v => v.Id);

        builder.Property(v => v.ContentPl).IsRequired();
        builder.Property(v => v.CreatedById).HasMaxLength(450);

        builder.HasIndex(v => v.VersionNo).IsUnique();
    }
}

internal sealed class ConsentConfiguration : IEntityTypeConfiguration<Consent>
{
    public void Configure(EntityTypeBuilder<Consent> builder)
    {
        builder.ToTable("Consents");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.Context).HasConversion<string>().HasMaxLength(16).IsRequired();

        builder.HasOne<Account>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<PrivacyClauseVersion>().WithMany().HasForeignKey(c => c.ClauseVersionId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => c.ReservationId);
    }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditEntries");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.UserId).HasMaxLength(450);
        builder.Property(e => e.Action).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(e => e.EntityType).HasMaxLength(AuditEntry.EntityTypeMaxLength).IsRequired();
        builder.Property(e => e.EntityId).HasMaxLength(AuditEntry.EntityIdMaxLength);
        builder.Property(e => e.Changes).HasConversion(AuditJson.Converter, AuditJson.Comparer);

        builder.HasIndex(e => e.At);
        builder.HasIndex(e => new { e.EntityType, e.EntityId });
        builder.HasIndex(e => e.UserId);
    }
}

internal sealed class StoredImageConfiguration : IEntityTypeConfiguration<StoredImage>
{
    public void Configure(EntityTypeBuilder<StoredImage> builder)
    {
        builder.ToTable("StoredImages");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).ValueGeneratedNever();
        builder.Property(i => i.Owner).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(i => i.UploadedById).HasMaxLength(450).IsRequired();
        builder.Property(i => i.RemovedById).HasMaxLength(450);
        builder.Property(i => i.RemovedReason).HasMaxLength(StoredImage.ReasonMaxLength);

        builder.HasIndex(i => i.UploadedAt);
    }
}