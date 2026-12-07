using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace UbbEvents.Infrastructure.Persistence.Configurations;

internal static class ConcurrencyConfiguration
{
    public static void HasRowVersion<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : class =>
        builder.Property<byte[]>(DbContextExtensions.RowVersion).IsRowVersion().IsRequired();
}