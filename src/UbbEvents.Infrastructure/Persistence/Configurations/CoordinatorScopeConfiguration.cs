using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Dictionaries;
using UbbEvents.Domain.Editions;

namespace UbbEvents.Infrastructure.Persistence.Configurations;

internal sealed class CoordinatorScopeConfiguration : IEntityTypeConfiguration<CoordinatorScope>
{
    public void Configure(EntityTypeBuilder<CoordinatorScope> builder)
    {
        builder.ToTable("CoordinatorScopes", t => t.HasCheckConstraint(
            "CK_CoordinatorScopes_Target",
            "([MainEventId] IS NOT NULL AND [UnitId] IS NULL AND [EditionId] IS NULL)"
            + " OR ([MainEventId] IS NULL AND [UnitId] IS NOT NULL AND [EditionId] IS NOT NULL)"));
        builder.HasKey(s => s.Id);

        builder.HasOne<Account>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<MainEvent>().WithMany().HasForeignKey(s => s.MainEventId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<Edition>().WithMany().HasForeignKey(s => s.EditionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Unit>().WithMany().HasForeignKey(s => s.UnitId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(s => new { s.UserId, s.MainEventId }).IsUnique();
        builder.HasIndex(s => new { s.UserId, s.EditionId, s.UnitId }).IsUnique();
    }
}