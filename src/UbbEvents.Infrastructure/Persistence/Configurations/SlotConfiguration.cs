using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UbbEvents.Domain.Locations;
using UbbEvents.Domain.Offers;
using UbbEvents.Domain.Schedule;

namespace UbbEvents.Infrastructure.Persistence.Configurations;

internal sealed class SlotConfiguration : IEntityTypeConfiguration<Slot>
{
    public void Configure(EntityTypeBuilder<Slot> builder)
    {
        builder.ToTable("Slots", t =>
        {
            t.HasCheckConstraint("CK_Slots_Time", "[EndTime] > [StartTime]");
            t.HasCheckConstraint("CK_Slots_Capacity", "[Capacity] IS NULL OR [Capacity] > 0");
            t.HasCheckConstraint(
                "CK_Slots_Reserved", "[ReservedPlaces] >= 0 AND ([Capacity] IS NULL OR [ReservedPlaces] <= [Capacity])");
        });
        builder.HasKey(s => s.Id);

        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(s => s.CancellationMessage).HasMaxLength(Slot.CancellationMessageMaxLength);
        builder.HasRowVersion();

        builder.HasOne<Offer>().WithMany().HasForeignKey(s => s.OfferId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Location>().WithMany().HasForeignKey(s => s.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new { s.Date, s.LocationId });
    }
}