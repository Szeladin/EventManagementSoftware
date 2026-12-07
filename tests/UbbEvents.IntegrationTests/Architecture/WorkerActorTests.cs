using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using UbbEvents.Infrastructure.Privacy;
using UbbEvents.Infrastructure.Reservations;
using UbbEvents.Infrastructure.Security;

namespace UbbEvents.IntegrationTests.Architecture;

public sealed class WorkerActorTests
{
    [Fact]
    public async Task EveryWorkerActsAsSystem()
    {
        var workers = typeof(ActorContext).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(BackgroundService)) && !t.IsAbstract).ToList();
        Assert.Equal(6, workers.Count);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2030, 5, 10, 12, 0, 0, TimeSpan.Zero)));
        services.AddSingleton<WaitlistSignal>();
        services.Configure<PrivacyOptions>(o => o.Enabled = true);
        await using var provider = services.BuildServiceProvider();

        foreach (var type in workers)
        {
            var scopes = new CapturingScopes();
            using var worker = (BackgroundService)ActivatorUtilities.CreateInstance(provider, type, scopes);
            await worker.StartAsync(CancellationToken.None);
            var system = await scopes.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await worker.StopAsync(CancellationToken.None);

            Assert.True(system, type.Name);
        }

        Assert.False(ActorContext.IsSystem);
    }

    private sealed class CapturingScopes : IServiceScopeFactory
    {
        public TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IServiceScope CreateScope()
        {
            Started.TrySetResult(ActorContext.IsSystem);
            throw new InvalidOperationException("Test");
        }
    }
}
