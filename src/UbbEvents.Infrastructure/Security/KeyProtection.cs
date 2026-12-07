using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Security;

public static class KeyProtection
{
    public const string PathKey = "DataProtection:CertificatePath";
    public const string PasswordKey = "DataProtection:CertificatePassword";

    public static IServiceCollection AddKeyProtection(this IServiceCollection services, IConfiguration configuration)
    {
        var keys = services.AddDataProtection().SetApplicationName("UbbEvents").PersistKeysToDbContext<AppDbContext>();
        if (configuration[PathKey] is { Length: > 0 } path)
        {
            keys.ProtectKeysWithCertificate(Load(path, configuration[PasswordKey]));
        }

        return services;
    }

    private static X509Certificate2 Load(string path, string? password)
    {
        try
        {
            return X509CertificateLoader.LoadPkcs12FromFile(path, password, X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"Nie można wczytać certyfikatu z ustawień {PathKey} i {PasswordKey}.", ex);
        }
    }
}
