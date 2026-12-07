using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.Infrastructure.Security;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.Security;

[Collection(DatabaseCollection.Name)]
public sealed class KeyProtectionTests(DatabaseFixture fixture) : IDisposable
{
    private readonly string file = Path.Combine(Path.GetTempPath(), $"ubb-{Guid.NewGuid():N}.pfx");

    public void Dispose() => File.Delete(file);

    private ServiceProvider Services(string? path, string? password) => fixture.Build(
        DatabaseFixture.AdminEmail, "Admin123!test",
        new Dictionary<string, string?> { [KeyProtection.PathKey] = path, [KeyProtection.PasswordKey] = password });

    private async Task<string> CertificateAsync()
    {
        var password = Guid.NewGuid().ToString("N");
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=UbbEvents test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(TestClock.Now.AddYears(-10), TestClock.Now.AddYears(10));
        await File.WriteAllBytesAsync(file, certificate.Export(X509ContentType.Pkcs12, password));
        return password;
    }

    private async Task<string> StoredKeyAsync(Guid id, bool remove)
    {
        await using var db = await fixture.Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContextAsync();
        var key = (await db.Set<DataProtectionKey>().ToListAsync()).Single(k => k.Xml!.Contains(id.ToString(), StringComparison.Ordinal));
        if (remove)
        {
            db.Remove(key);
            await db.SaveChangesAsync();
        }

        return XElement.Parse(key.Xml!).ToString();
    }

    private static IKey NewKey(IServiceProvider services) =>
        services.GetRequiredService<IKeyManager>().CreateNewKey(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2020, 2, 1, 0, 0, 0, TimeSpan.Zero));

    [LocalDbFact]
    public async Task KeyIsEncryptedWithTheCertificateAndReadBackAfterRestart()
    {
        var password = await CertificateAsync();
        Guid id;
        await using (var services = Services(file, password))
        {
            id = NewKey(services).KeyId;
        }

        Assert.Contains("EncryptedData", await StoredKeyAsync(id, remove: false), StringComparison.Ordinal);
        await using (var restarted = Services(file, password))
        {
            var key = restarted.GetRequiredService<IKeyManager>().GetAllKeys().Single(k => k.KeyId == id);
            Assert.NotNull(key.CreateEncryptor());
        }

        Assert.DoesNotContain("<value>", await StoredKeyAsync(id, remove: true), StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task WithoutCertificateKeysWorkAsBefore()
    {
        await using var services = Services(null, null);

        var id = NewKey(services).KeyId;

        Assert.Contains("<value>", await StoredKeyAsync(id, remove: true), StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task UnreadableCertificateStopsTheStart()
    {
        await CertificateAsync();

        var wrongPassword = Assert.Throws<InvalidOperationException>(() => Services(file, "zle-haslo"));
        var missing = Assert.Throws<InvalidOperationException>(() => Services(file + ".brak", null));

        Assert.All([wrongPassword, missing], e => Assert.Contains(KeyProtection.PathKey, e.Message, StringComparison.Ordinal));
        Assert.DoesNotContain("zle-haslo", wrongPassword.Message, StringComparison.Ordinal);
    }
}
