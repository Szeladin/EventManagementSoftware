using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UbbEvents.Domain.Configuration;
using UbbEvents.Domain.Editions;
using UbbEvents.Domain.Images;
using UbbEvents.Domain.Locations;

namespace UbbEvents.Infrastructure.Persistence.Configurations;

internal sealed class EditionConfiguration : IEntityTypeConfiguration<Edition>
{
    public void Configure(EntityTypeBuilder<Edition> builder)
    {
        builder.ToTable("Editions", t => t.HasCheckConstraint("CK_Editions_Dates", "[StartDate] <= [EndDate]"));
        builder.HasKey(e => e.Id);

        builder.Property(e => e.NamePl).HasMaxLength(Edition.NameMaxLength).IsRequired();
        builder.Property(e => e.NameEn).HasMaxLength(Edition.NameMaxLength);
        builder.Property(e => e.DescriptionPl).HasMaxLength(Edition.DescriptionMaxLength);
        builder.Property(e => e.DescriptionEn).HasMaxLength(Edition.DescriptionMaxLength);
        builder.HasRowVersion();

        builder.HasMany(e => e.MainEvents).WithOne().HasForeignKey(m => m.EditionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(e => e.TimeWindows).WithOne().HasForeignKey(w => w.EditionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany<Location>().WithOne().HasForeignKey(l => l.EditionId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(e => new { e.IsPublished, e.EndDate });
        builder.HasIndex(e => e.ImageId);
        builder.HasOne<StoredImage>().WithMany().HasForeignKey(e => e.ImageId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MainEventConfiguration : IEntityTypeConfiguration<MainEvent>
{
    public void Configure(EntityTypeBuilder<MainEvent> builder)
    {
        builder.ToTable("MainEvents", t => t.HasCheckConstraint("CK_MainEvents_Dates", "[StartDate] <= [EndDate]"));
        builder.HasKey(e => e.Id);

        builder.Property(e => e.NamePl).HasMaxLength(Edition.NameMaxLength).IsRequired();
        builder.Property(e => e.NameEn).HasMaxLength(Edition.NameMaxLength);
        builder.Property(e => e.DescriptionPl).HasMaxLength(Edition.DescriptionMaxLength);
        builder.Property(e => e.DescriptionEn).HasMaxLength(Edition.DescriptionMaxLength);

        builder.HasIndex(e => e.ImageId);
        builder.HasOne<StoredImage>().WithMany().HasForeignKey(e => e.ImageId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TimeWindowConfiguration : IEntityTypeConfiguration<TimeWindow>
{
    public void Configure(EntityTypeBuilder<TimeWindow> builder)
    {
        builder.ToTable("TimeWindows", t => t.HasCheckConstraint("CK_TimeWindows_Dates", "[OpensOn] <= [ClosesOn]"));
        builder.HasKey(w => w.Id);

        builder.Property(w => w.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();

        builder.HasIndex(w => new { w.EditionId, w.Kind }).IsUnique();
    }
}

internal sealed class AppSettingsConfiguration : IEntityTypeConfiguration<AppSettings>
{
    public void Configure(EntityTypeBuilder<AppSettings> builder)
    {
        builder.ToTable("AppSettings", t => t.HasCheckConstraint("CK_AppSettings_Single", "[Id] = 1"));
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.HasRowVersion();
    }
}