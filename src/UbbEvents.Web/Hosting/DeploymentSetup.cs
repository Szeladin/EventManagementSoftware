using System.Net;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.HttpOverrides;

namespace UbbEvents.Web.Hosting;

public static class DeploymentSetup
{
    private const string HealthPath = "/health";

    private static readonly string[] RecaptchaKeys = ["Recaptcha:SiteKey", "Recaptcha:SecretKey"];

    private static readonly string[] EncryptedSecurity = ["StartTls", "SslOnConnect"];

    private static readonly string[] Required =
        ["ConnectionStrings:DefaultConnection", "App:PublicUrl", "Email:Host", "Email:FromAddress"];

    public static IReadOnlyList<string> MissingSettings(IConfiguration configuration, IHostEnvironment environment)
    {
        if (environment.IsDevelopment())
        {
            return [];
        }

        var missing = Required.Where(key => string.IsNullOrWhiteSpace(configuration[key])).ToList();
        if (configuration.GetValue("Recaptcha:Enabled", true))
        {
            missing.AddRange(RecaptchaKeys.Where(key => string.IsNullOrWhiteSpace(configuration[key])));
        }

        var publicUrl = configuration["App:PublicUrl"];
        if (!string.IsNullOrWhiteSpace(publicUrl)
            && (!Uri.TryCreate(publicUrl, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps))
        {
            missing.Add("App:PublicUrl (adres https://)");
        }

        if (!string.IsNullOrWhiteSpace(configuration["Email:UserName"])
            && !EncryptedSecurity.Contains(configuration["Email:Security"] ?? EncryptedSecurity[0], StringComparer.OrdinalIgnoreCase))
        {
            missing.Add("Email:Security (StartTls albo SslOnConnect przy logowaniu do serwera poczty)");
        }

        return missing;
    }

    public static void CheckSettings(IConfiguration configuration, IHostEnvironment environment)
    {
        var missing = MissingSettings(configuration, environment);
        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                "Brak wymaganych ustawień: " + string.Join(", ", missing)
                + ". Ustaw je w zmiennych środowiskowych (np. Email__Host) — patrz instrukcja wdrożenia.");
        }
    }

    public static IServiceCollection AddReverseProxy(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            foreach (var address in configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
            {
                options.KnownProxies.Add(IPAddress.Parse(address));
            }

            foreach (var network in configuration.GetSection("ReverseProxy:KnownNetworks").Get<string[]>() ?? [])
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });
        return services;
    }

    public static IServiceCollection AddHostRestriction(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.PostConfigure<HostFilteringOptions>(options =>
        {
            if (!environment.IsDevelopment()
                && options.AllowedHosts.All(host => host == "*")
                && Uri.TryCreate(configuration["App:PublicUrl"], UriKind.Absolute, out var url))
            {
                options.AllowedHosts = [url.Host, "localhost"];
            }
        });
        return services;
    }

    public static IServiceCollection AddHttpsPort(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddHttpsRedirection(options =>
        {
            if (!environment.IsDevelopment() && Uri.TryCreate(configuration["App:PublicUrl"], UriKind.Absolute, out var url))
            {
                options.HttpsPort = url.Port;
            }
        });
        return services;
    }

    public static WebApplication UseHttpsOutsideHealth(this WebApplication app)
    {
        app.UseWhen(context => context.Request.Path != HealthPath, branch => branch.UseHttpsRedirection());
        return app;
    }

    public static WebApplication UseReverseProxy(this WebApplication app)
    {
        if (app.Configuration.GetValue("ReverseProxy:Enabled", false))
        {
            app.UseForwardedHeaders();
        }

        return app;
    }

    public static WebApplication MapHealth(this WebApplication app)
    {
        app.MapHealthChecks(HealthPath, new HealthCheckOptions
        {
            ResponseWriter = (context, report) =>
            {
                context.Response.ContentType = "text/plain";
                return context.Response.WriteAsync(report.Status.ToString());
            },
        }).AllowAnonymous().DisableRateLimiting();
        return app;
    }
}