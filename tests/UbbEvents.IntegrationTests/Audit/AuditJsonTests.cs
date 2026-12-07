using UbbEvents.Domain.Audit;
using UbbEvents.Infrastructure.Audit;

namespace UbbEvents.IntegrationTests.Audit;

public sealed class AuditJsonTests
{
    [Fact]
    public void RoundTripKeepsChangesAndPolishLetters()
    {
        IReadOnlyList<AuditChange> changes =
        [
            new("Title", "Żółw", "Gęś"),
            new("Email", Hidden: true),
            new("Capacity", After: "20"),
        ];

        var json = AuditJson.Write(changes);

        Assert.Contains("Żółw", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"h\":false", json, StringComparison.Ordinal);
        Assert.Equal(changes, AuditJson.Read(json));
    }

    [Fact]
    public void EarlierStoredFormatIsRead()
    {
        var changes = AuditJson.Read("[{\"f\":\"NamePl\",\"b\":\"Stara\",\"a\":\"Nowa\"},{\"f\":\"Email\",\"h\":true}]");

        Assert.Equal([new AuditChange("NamePl", "Stara", "Nowa"), new AuditChange("Email", Hidden: true)], changes);
    }

    [Fact]
    public void BrokenJsonGivesEmptyList() => Assert.Empty(AuditJson.Read("{not json"));
}
