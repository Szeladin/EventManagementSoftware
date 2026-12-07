using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Infrastructure;
using UbbEvents.Infrastructure.Identity;
using UbbEvents.Infrastructure.Persistence;
using UbbEvents.IntegrationTests.Database;
using UbbEvents.Web;

namespace UbbEvents.IntegrationTests.WebApp;

public sealed class AppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string SelectorScheme = "TestOrCookie";

    private readonly string connection = LocalDb.Connection($"UbbEvents_WebTests_{Guid.NewGuid():N}");

    public async Task InitializeAsync()
    {
        if (!LocalDb.IsAvailable)
        {
            return;
        }

        await using var services = DatabaseServices();
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        if (!LocalDb.IsAvailable)
        {
            return;
        }

        SqlConnection.ClearAllPools();
        await using var services = DatabaseServices();
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureDeletedAsync();
    }

    private ServiceProvider DatabaseServices()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = connection })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure(config);
        services.AddSingleton<TimeProvider>(TestClock.Instance);
        services.AddIdentityCore<ApplicationUser>(options => options.Stores.SchemaVersion = IdentitySchemaVersions.Version3)
            .AddRoles<ApplicationRole>()
            .AddEntityFrameworkStores<AppDbContext>();
        return services.BuildServiceProvider();
    }

    public HttpClient ClientFor(TestUser? user = null)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        if (user is not null)
        {
            client.DefaultRequestHeaders.Add(TestAuthHandler.HeaderName, user.Header);
        }

        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:DefaultConnection", connection);
        builder.UseSetting("App:PublicUrl", "http://localhost");
        builder.UseSetting("Email:Host", string.Empty);
        builder.UseSetting("Recaptcha:Enabled", "false");
        builder.UseSetting("Privacy:Enabled", "false");
        builder.UseSetting("Images:Path", Path.Combine(Path.GetTempPath(), "UbbEvents.Tests.Images"));

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(TestClock.Instance);
            services.AddAuthentication()
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, null)
                .AddPolicyScheme(SelectorScheme, null, options => options.ForwardDefaultSelector = context =>
                    context.Request.Headers.ContainsKey(TestAuthHandler.HeaderName)
                        ? TestAuthHandler.SchemeName
                        : IdentityConstants.ApplicationScheme);

            services.PostConfigure<AuthenticationOptions>(options => options.DefaultAuthenticateScheme = SelectorScheme);
        });
    }
}

[CollectionDefinition(Name)]
public sealed class AppCollection : ICollectionFixture<AppFactory>
{
    public const string Name = "WebApp";
}