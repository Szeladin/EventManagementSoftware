using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Images;
using UbbEvents.Domain.Locations;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Infrastructure.Persistence.Configurations;

internal sealed class OfferConfiguration : IEntityTypeConfiguration<Offer>
{
    public void Configure(EntityTypeBuilder<Offer> builder)
    {
        builder.ToTable("Offers", t => t.HasCheckConstraint(
            "CK_Offers_Numbers",
            "([DurationMinutes] IS NULL OR [DurationMinutes] > 0)"
            + " AND ([Repetitions] IS NULL OR [Repetitions] > 0)"
            + " AND ([MaxParticipants] IS NULL OR [MaxParticipants] > 0)"));
        builder.HasKey(o => o.Id);

        builder.Property(o => o.Title).HasMaxLength(Offer.TitleMaxLength).IsRequired();
        builder.Property(o => o.Description).HasMaxLength(Offer.DescriptionMaxLength);
        builder.Property(o => o.MaterialsNote).HasMaxLength(Offer.MaterialsNoteMaxLength);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(o => o.Recommendation).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(o => o.RecommendationNote).HasMaxLength(Offer.NoteMaxLength);
        builder.Property(o => o.DecisionNote).HasMaxLength(Offer.NoteMaxLength);

        builder.Property(o => o.RecommendedById).HasMaxLength(450);
        builder.Property(o => o.DecidedById).HasMaxLength(450);
        builder.HasRowVersion();
        builder.HasIndex(o => o.ImageId);
        builder.HasOne<StoredImage>().WithMany().HasForeignKey(o => o.ImageId).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Account>().WithMany().HasForeignKey(o => o.AuthorId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<MainEvent>().WithMany().HasForeignKey(o => o.MainEventId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ActivityType>().WithMany().HasForeignKey(o => o.ActivityTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Unit>().WithMany().HasForeignKey(o => o.UnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ScienceField>().WithMany().HasForeignKey(o => o.ScienceFieldId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TargetGroup>().WithMany().HasForeignKey(o => o.TargetGroupId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Location>().WithMany().HasForeignKey(o => o.PreferredLocationId).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(o => o.Leaders).WithOne().HasForeignKey(l => l.OfferId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(o => o.Equipment).WithOne().HasForeignKey(e => e.OfferId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(o => o.History).WithOne().HasForeignKey(h => h.OfferId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(o => o.Comments).WithOne().HasForeignKey(c => c.OfferId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(o => new { o.MainEventId, o.Status });
    }
}

internal sealed class OfferLeaderConfiguration : IEntityTypeConfiguration<OfferLeader>
{
    public void Configure(EntityTypeBuilder<OfferLeader> builder)
    {
        builder.ToTable("OfferLeaders");
        builder.HasKey(l => l.Id);

        builder.Property(l => l.FirstName).HasMaxLength(OfferLeader.NameMaxLength).IsRequired();
        builder.Property(l => l.LastName).HasMaxLength(OfferLeader.NameMaxLength).IsRequired();
        builder.Property(l => l.Email).HasMaxLength(OfferLeader.EmailMaxLength).IsRequired();
    }
}

internal sealed class OfferEquipmentConfiguration : IEntityTypeConfiguration<OfferEquipment>
{
    public void Configure(EntityTypeBuilder<OfferEquipment> builder)
    {
        builder.ToTable("OfferEquipment", t => t.HasCheckConstraint("CK_OfferEquipment_Quantity", "[Quantity] > 0"));
        builder.HasKey(e => new { e.OfferId, e.EquipmentTypeId });

        builder.HasOne<EquipmentType>().WithMany().HasForeignKey(e => e.EquipmentTypeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OfferHistoryEntryConfiguration : IEntityTypeConfiguration<OfferHistoryEntry>
{
    public void Configure(EntityTypeBuilder<OfferHistoryEntry> builder)
    {
        builder.ToTable("OfferHistoryEntries");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.UserId).HasMaxLength(450);
        builder.Property(h => h.Action).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(h => h.ChangedFields).HasJson().HasColumnName("Details").HasMaxLength(OfferHistoryEntry.ChangedFieldsMaxLength);
        builder.Property(h => h.Note).HasMaxLength(Offer.NoteMaxLength);

        builder.HasIndex(h => new { h.OfferId, h.At });
    }
}

internal sealed class OfferCommentConfiguration : IEntityTypeConfiguration<OfferComment>
{
    public void Configure(EntityTypeBuilder<OfferComment> builder)
    {
        builder.ToTable("OfferComments");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.AuthorId).HasMaxLength(450);
        builder.Property(c => c.Content).HasMaxLength(OfferComment.ContentMaxLength).IsRequired();

        builder.HasIndex(c => new { c.OfferId, c.CreatedAt });
    }
}

internal sealed class OfferChangeRequestConfiguration : IEntityTypeConfiguration<OfferChangeRequest>
{
    public void Configure(EntityTypeBuilder<OfferChangeRequest> builder)
    {
        builder.ToTable("OfferChangeRequests");
        builder.HasKey(r => r.Id);

        builder.Property(r => r.RequestedById).HasMaxLength(450);
        builder.Property(r => r.DecidedById).HasMaxLength(450);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(r => r.Proposed).HasJson().HasColumnName("ProposedValues").IsRequired();
        builder.Property(r => r.DecisionNote).HasMaxLength(Offer.NoteMaxLength);
        builder.HasRowVersion();

        builder.HasOne<Offer>().WithMany().HasForeignKey(r => r.OfferId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(r => r.OfferId).IsUnique().HasFilter("[Status] = N'Pending'");
    }
}