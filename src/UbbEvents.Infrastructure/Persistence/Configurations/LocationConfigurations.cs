using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UbbEvents.Domain.Locations;

namespace UbbEvents.Infrastructure.Persistence.Configurations;

internal sealed class BuildingConfiguration : IEntityTypeConfiguration<Building>
{
    public void Configure(EntityTypeBuilder<Building> builder)
    {
        builder.ToTable("Buildings");
        builder.HasKey(b => b.Id);

        builder.Property(b => b.Name).HasMaxLength(Building.NameMaxLength).IsRequired();
        builder.Property(b => b.Address).HasMaxLength(Building.AddressMaxLength);

        builder.HasIndex(b => b.Name).IsUnique();
    }
}

internal sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    public void Configure(EntityTypeBuilder<Location> builder)
    {
        builder.ToTable("Locations", t => t.HasCheckConstraint(
            "CK_Locations_Kind",
            "([Kind] = 'Permanent' AND [BuildingId] IS NOT NULL AND [EditionId] IS NULL)"
            + " OR ([Kind] = 'Temporary' AND [EditionId] IS NOT NULL AND [BuildingId] IS NULL)"));
        builder.HasKey(l => l.Id);

        builder.Property(l => l.Kind).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(l => l.Name).HasMaxLength(Location.NameMaxLength).IsRequired();

        builder.HasOne<Building>().WithMany().HasForeignKey(l => l.BuildingId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => new { l.BuildingId, l.Name }).IsUnique();
        builder.HasIndex(l => new { l.EditionId, l.Name }).IsUnique();
    }
}