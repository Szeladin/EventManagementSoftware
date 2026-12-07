using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Images;
using UbbEvents.Domain.Registrations;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Infrastructure.Persistence.Configurations;

internal sealed class EducationPathConfiguration : IEntityTypeConfiguration<EducationPath>
{
    public void Configure(EntityTypeBuilder<EducationPath> builder)
    {
        builder.ToTable("EducationPaths", t =>
        {
            t.HasCheckConstraint(
                "CK_EducationPaths_Capacity",
                "([Mode] = N'Limited' AND [Capacity] > 0) OR ([Mode] = N'Exclusive' AND [Capacity] IS NULL)");
            t.HasCheckConstraint(
                "CK_EducationPaths_Reserved",
                "[ReservedPlaces] >= 0 AND ([Capacity] IS NULL OR [ReservedPlaces] <= [Capacity])");
        });
        builder.HasKey(p => p.Id);

        builder.Property(p => p.NamePl).HasMaxLength(EducationPath.NameMaxLength).IsRequired();
        builder.Property(p => p.NameEn).HasMaxLength(EducationPath.NameMaxLength);
        builder.Property(p => p.DescriptionPl).HasMaxLength(EducationPath.DescriptionMaxLength);
        builder.Property(p => p.DescriptionEn).HasMaxLength(EducationPath.DescriptionMaxLength);
        builder.Property(p => p.MeetingPoint).HasMaxLength(EducationPath.MeetingPointMaxLength);
        builder.Property(p => p.Mode).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(p => p.CancellationMessage).HasMaxLength(EducationPath.CancellationMessageMaxLength);
        builder.HasRowVersion();

        builder.HasOne<MainEvent>().WithMany().HasForeignKey(p => p.MainEventId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(p => p.Slots).WithOne().HasForeignKey(s => s.PathId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(p => p.Points).WithOne().HasForeignKey(p => p.PathId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(p => new { p.MainEventId, p.Date });
        builder.HasIndex(p => p.ImageId);
        builder.HasOne<StoredImage>().WithMany().HasForeignKey(p => p.ImageId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PathPointConfiguration : IEntityTypeConfiguration<PathPoint>
{
    public void Configure(EntityTypeBuilder<PathPoint> builder)
    {
        builder.ToTable("PathPoints", t => t.HasCheckConstraint("CK_PathPoints_Times", "[EndTime] > [StartTime]"));
        builder.HasKey(p => p.Id);

        builder.Property(p => p.NamePl).HasMaxLength(PathPoint.NameMaxLength).IsRequired();
        builder.Property(p => p.NameEn).HasMaxLength(PathPoint.NameMaxLength);
        builder.Property(p => p.Place).HasMaxLength(PathPoint.PlaceMaxLength);
    }
}

internal sealed class PathSlotConfiguration : IEntityTypeConfiguration<PathSlot>
{
    public void Configure(EntityTypeBuilder<PathSlot> builder)
    {
        builder.ToTable("PathSlots");
        builder.HasKey(s => new { s.PathId, s.SlotId });

        builder.HasOne<Slot>().WithMany().HasForeignKey(s => s.SlotId).OnDelete(DeleteBehavior.Restrict);
    }
}