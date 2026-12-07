using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace UbbEvents.Web.Notifications;

public sealed class AppLinks(IConfiguration configuration, IServer server)
{
    public string To(string path) => new Uri(new Uri(BaseAddress()), path.TrimStart('/')).ToString();

    private string BaseAddress()
    {
        var address = configuration["App:PublicUrl"] is { Length: > 0 } configured ? configured : ListeningAddress();
        return address.EndsWith('/') ? address : address + "/";
    }

    private string ListeningAddress()
    {
        var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses ?? [];
        var address = addresses.FirstOrDefault(a => a.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            ?? addresses.FirstOrDefault()
            ?? "http://localhost";

        foreach (var any in new[] { "://+", "://*", "://0.0.0.0", "://[::]" })
        {
            address = address.Replace(any, "://localhost", StringComparison.Ordinal);
        }

        return address;
    }
}