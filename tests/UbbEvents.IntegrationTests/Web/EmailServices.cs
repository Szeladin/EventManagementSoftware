using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using UbbEvents.Application.Notifications;
using UbbEvents.Domain.Accounts;
using UbbEvents.Domain.Notifications;
using UbbEvents.Web.Notifications;

namespace UbbEvents.IntegrationTests.Web;

public static class EmailServices
{
    public static ServiceCollection Create(string? publicUrl = "https://wydarzenia.test", params string[] listening)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization(options => options.ResourcesPath = "Resources");
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["App:PublicUrl"] = publicUrl })
            .Build());
        services.AddSingleton<IServer>(new ListeningServer(listening));
        services.AddScoped<HtmlRenderer>();
        services.AddScoped<IEmailComposer, ActionEmailBuilder>();
        services.AddSingleton<AppLinks>();
        services.AddSingleton<TestEmailTemplates>();
        services.AddSingleton<IEmailTemplateQueries>(provider => provider.GetRequiredService<TestEmailTemplates>());
        return services;
    }

    public sealed class TestEmailTemplates : IEmailTemplateQueries
    {
        public Dictionary<(string Kind, Language Language), EmailTemplateContent> Stored { get; } = [];

        public Task<IReadOnlyList<EmailTemplateRow>> ListAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<EmailTemplateRow>>([]);

        public Task<EmailTemplateContent?> FindAsync(string kind, Language language, CancellationToken ct = default) =>
            Task.FromResult(Stored.TryGetValue((kind, language), out var content) ? content : null);

        public Task<EmailTemplateItem?> GetAsync(string kind, Language language, CancellationToken ct = default) =>
            Task.FromResult(Stored.TryGetValue((kind, language), out var content) ? new EmailTemplateItem(content, "v1") : null);
    }

    private sealed class ListeningServer : IServer
    {
        public ListeningServer(string[] addresses)
        {
            var feature = new ServerAddressesFeature();
            foreach (var address in addresses)
            {
                feature.Addresses.Add(address);
            }

            Features.Set<IServerAddressesFeature>(feature);
        }

        public IFeatureCollection Features { get; } = new FeatureCollection();

        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken)
            where TContext : notnull => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public void Dispose()
        {
        }
    }
}