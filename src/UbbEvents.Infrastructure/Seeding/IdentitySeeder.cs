using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using UbbEvents.Domain.Accounts;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Seeding;

internal static partial class IdentitySeeder
{
    public static async Task SeedAsync(IServiceProvider services, bool requireAdmin, CancellationToken ct)
    {
        var roleManager = services.GetRequiredService<RoleManager<ApplicationRole>>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var db = services.GetRequiredService<AppDbContext>();
        var config = services.GetRequiredService<IConfiguration>();
        var time = services.GetRequiredService<TimeProvider>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(IdentitySeeder));

        foreach (var (name, requiresTwoFactor, isScoped, permissions) in BuiltInRoles.Defaults)
        {
            if (await roleManager.RoleExistsAsync(name))
            {
                continue;
            }

            var role = new ApplicationRole(name) { RequiresTwoFactor = requiresTwoFactor, IsScoped = isScoped };
            if ((await roleManager.CreateAsync(role)).Succeeded && permissions.Count > 0)
            {
                db.RolePermissions.AddRange(permissions.Select(p => new RolePermission { RoleId = role.Id, Permission = p }));
                await db.SaveChangesAsync(ct);
            }
        }

        var email = config["InitialAdmin:Email"];
        var password = config["InitialAdmin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            if ((await userManager.GetUsersInRoleAsync(BuiltInRoles.Admin)).Count == 0)
            {
                LogNoAdminSettings(logger);
            }

            return;
        }

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            return;
        }

        var admin = new ApplicationUser { UserName = email, Email = email, EmailConfirmed = true };
        var account = Account.Register(admin.Id, "Administrator", "Systemu", Language.Pl, time.GetUtcNow());
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.Accounts.Add(account);
        var result = await userManager.CreateAsync(admin, password);
        if (result.Succeeded)
        {
            result = await userManager.AddToRolesAsync(admin, [BuiltInRoles.Admin, BuiltInRoles.User]);
        }

        if (result.Succeeded)
        {
            await transaction.CommitAsync(ct);
            return;
        }

        var errors = string.Join("; ", result.Errors.Select(e => e.Description));
        if (requireAdmin)
        {
            throw new InvalidOperationException(
                $"Nie udało się utworzyć administratora z ustawień InitialAdmin: {errors} Popraw InitialAdmin__Email i InitialAdmin__Password.");
        }

        LogAdminFailed(logger, errors);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Brak ustawień InitialAdmin — konto administratora nie zostało utworzone.")]
    private static partial void LogNoAdminSettings(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Nie udało się utworzyć administratora: {Errors}")]
    private static partial void LogAdminFailed(ILogger logger, string errors);
}