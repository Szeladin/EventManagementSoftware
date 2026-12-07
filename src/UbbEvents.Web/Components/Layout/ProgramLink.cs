using System.Data.Common;
using System.Globalization;
using UbbEvents.Application.Common;
using UbbEvents.Application.Programme;
using UbbEvents.Web.Components.Pages.Programme;

namespace UbbEvents.Web.Components.Layout;

public sealed class ProgramLink(ListPublicEditions editions, ProgramLiveCache cache, TimeProvider time)
{
    public async Task<string> HrefAsync()
    {
        try
        {
            var key = "program-link|" + time.Today().DayNumber.ToString(CultureInfo.InvariantCulture);
            return await cache.GetAsync(key, async () => Href(await editions.ExecuteAsync())) ?? "";
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException)
        {
            return "";
        }
    }

    public static string Href(IReadOnlyList<PublicEdition> current) =>
        current.Count == 1 ? "wydarzenie/" + current[0].Id.ToString(CultureInfo.InvariantCulture) : "";
}
