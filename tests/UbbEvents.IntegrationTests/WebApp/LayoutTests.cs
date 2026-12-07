using UbbEvents.Domain.Accounts;
using UbbEvents.IntegrationTests.Database;

namespace UbbEvents.IntegrationTests.WebApp;

[Collection(AppCollection.Name)]
public sealed class LayoutTests(AppFactory factory)
{
    [LocalDbFact]
    public async Task SkipLinkLeadsToContentThatTakesFocus()
    {
        var admin = new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.Admin], TwoFactor: true);

        foreach (var page in new[] { await factory.ClientFor().GetStringAsync("/"), await factory.ClientFor(admin).GetStringAsync("/admin") })
        {
            Assert.Contains("class=\"skip-link\"", page, StringComparison.Ordinal);
            Assert.Contains("id=\"main-content\" tabindex=\"-1\"", page, StringComparison.Ordinal);
        }
    }

    [LocalDbFact]
    public async Task StaticPanelPageKeepsItsTitleInTheHead()
    {
        var client = factory.ClientFor(new TestUser(Guid.NewGuid().ToString(), [BuiltInRoles.Admin], TwoFactor: true));

        var dashboard = Head(await client.GetStringAsync("/admin"));
        var schedule = Head(await client.GetStringAsync("/admin/schedule"));

        Assert.Contains("<title>Pulpit</title>", dashboard, StringComparison.Ordinal);
        Assert.DoesNotContain("<!--Blazor:", dashboard, StringComparison.Ordinal);
        Assert.Contains("<!--Blazor:", schedule, StringComparison.Ordinal);
        Assert.DoesNotContain("<title>", schedule, StringComparison.Ordinal);
    }

    [LocalDbFact]
    public async Task AccountNameShowsInFullOnHover()
    {
        var id = Guid.NewGuid().ToString();

        var page = await factory.ClientFor(new TestUser(id, [BuiltInRoles.User])).GetStringAsync("/");

        Assert.Contains($"<span class=\"user-badge__name\" title=\"{id}\">{id}</span>", page, StringComparison.Ordinal);
    }

    private static string Head(string page) => page[..page.IndexOf("</head>", StringComparison.Ordinal)];
}
