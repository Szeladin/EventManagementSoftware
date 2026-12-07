using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Identity;

namespace UbbEvents.Infrastructure.Persistence.Configurations;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("Accounts");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.Id).HasMaxLength(450);
        builder.Property(a => a.FirstName).HasMaxLength(Account.NameMaxLength).IsRequired();
        builder.Property(a => a.LastName).HasMaxLength(Account.NameMaxLength).IsRequired();
        builder.Property(a => a.Language).HasConversion<string>().HasMaxLength(2).IsRequired();
        builder.HasRowVersion();

        builder.HasOne<ApplicationUser>().WithOne().HasForeignKey<Account>(a => a.Id).OnDelete(DeleteBehavior.Cascade);
    }
}
