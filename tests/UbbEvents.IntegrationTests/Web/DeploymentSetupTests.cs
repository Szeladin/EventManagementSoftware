using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using UbbEvents.Web.Hosting;

namespace UbbEvents.IntegrationTests.Web;

public sealed class DeploymentSetupTests
{
    private static readonly Dictionary<string, string?> Complete = new()
    {
        ["ConnectionStrings:DefaultConnection"] = "Server=db;Database=UbbEvents",
        ["App:PublicUrl"] = "https://wydarzenia.ubb.edu.pl",
        ["Email:Host"] = "smtp.ubb.edu.pl",
        ["Email:FromAddress"] = "wydarzenia@ubb.edu.pl",
        ["Recaptcha:SiteKey"] = "site",
        ["Recaptcha:SecretKey"] = "secret",
    };

    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "UbbEvents.Web";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static IReadOnlyList<string> Missing(string environment, Action<Dictionary<string, string?>>? change = null)
    {
        var values = new Dictionary<string, string?>(Complete);
        change?.Invoke(values);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return DeploymentSetup.MissingSettings(configuration, new Environment(environment));
    }

    [Fact]
    public void CompleteProductionSettingsPass()
    {
        Assert.Empty(Missing(Environments.Production));
    }

    [Fact]
    public void DevelopmentIsNotChecked()
    {
        Assert.Empty(Missing(Environments.Development, v => v.Clear()));
    }

    [Fact]
    public void MissingSettingsAreListedByName()
    {
        var missing = Missing(Environments.Production, v =>
        {
            v.Remove("Email:Host");
            v["Recaptcha:SecretKey"] = " ";
        });

        Assert.Equal(["Email:Host", "Recaptcha:SecretKey"], missing);
    }

    [Fact]
    public void PublicAddressMustUseHttps()
    {
        Assert.Equal(["App:PublicUrl (adres https://)"], Missing(Environments.Staging, v => v["App:PublicUrl"] = "http://wydarzenia.ubb.edu.pl"));
    }

    [Fact]
    public void ProxiesAndTheirNetworksComeFromSettings()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ReverseProxy:KnownProxies:0"] = "10.1.2.3",
            ["ReverseProxy:KnownNetworks:0"] = "10.20.0.0/16",
        }).Build();

        var options = new ServiceCollection().AddReverseProxy(configuration).BuildServiceProvider()
            .GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;

        Assert.Contains(IPAddress.Parse("10.1.2.3"), options.KnownProxies);
        Assert.Contains(options.KnownIPNetworks, n => n.Contains(IPAddress.Parse("10.20.7.8")));
        Assert.DoesNotContain(options.KnownIPNetworks, n => n.Contains(IPAddress.Parse("10.21.0.1")));
    }

    [Theory]
    [InlineData("None", false)]
    [InlineData("Auto", false)]
    [InlineData("StartTlsWhenAvailable", false)]
    [InlineData("starttls", true)]
    [InlineData("SslOnConnect", true)]
    [InlineData(null, true)]
    public void MailLoginNeedsEncryption(string? security, bool accepted)
    {
        var missing = Missing(Environments.Production, v =>
        {
            v["Email:UserName"] = "wydarzenia";
            v["Email:Security"] = security;
        });

        Assert.Equal(accepted ? [] : ["Email:Security (StartTls albo SslOnConnect przy logowaniu do serwera poczty)"], missing);
        Assert.Empty(Missing(Environments.Production, v => v["Email:Security"] = security));
    }

    [Fact]
    public void DisabledRecaptchaNeedsNoKeys()
    {
        Assert.Empty(Missing(Environments.Production, v =>
        {
            v["Recaptcha:Enabled"] = "false";
            v.Remove("Recaptcha:SiteKey");
            v.Remove("Recaptcha:SecretKey");
        }));
    }
}