using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UbbEvents.Domain.Dictionaries;

namespace UbbEvents.Infrastructure.Persistence.Configurations;

internal abstract class DictionaryEntryConfiguration<T>(string table) : IEntityTypeConfiguration<T>
    where T : DictionaryEntry
{
    public void Configure(EntityTypeBuilder<T> builder)
    {
        builder.ToTable(table);
        builder.HasKey(e => e.Id);

        builder.Property(e => e.NamePl).HasMaxLength(DictionaryEntry.NameMaxLength).IsRequired();
        builder.Property(e => e.NameEn).HasMaxLength(DictionaryEntry.NameMaxLength);

        builder.HasIndex(e => e.NamePl).IsUnique();
    }
}

internal sealed class UnitConfiguration() : DictionaryEntryConfiguration<Unit>("Units");

internal sealed class ScienceFieldConfiguration() : DictionaryEntryConfiguration<ScienceField>("ScienceFields");

internal sealed class ActivityTypeConfiguration() : DictionaryEntryConfiguration<ActivityType>("ActivityTypes");

internal sealed class TargetGroupConfiguration() : DictionaryEntryConfiguration<TargetGroup>("TargetGroups");

internal sealed class EquipmentTypeConfiguration() : DictionaryEntryConfiguration<EquipmentType>("EquipmentTypes");