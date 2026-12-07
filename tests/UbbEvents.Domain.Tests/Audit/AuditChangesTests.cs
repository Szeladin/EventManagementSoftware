using UbbEvents.Domain.Audit;
using UbbEvents.Domain.Offers;

namespace UbbEvents.Domain.Tests.Audit;

public class AuditChangesTests
{
    [Fact]
    public void UnchangedValueGivesNoChange()
    {
        Assert.Null(AuditChanges.Changed("Title", "Chemia", "Chemia", hidden: false));
        Assert.Null(AuditChanges.Changed("Capacity", null, null, hidden: false));
        Assert.Null(AuditChanges.Changed("RowVersion", new byte[] { 1, 2 }, new byte[] { 1, 2 }, hidden: false));
    }

    [Fact]
    public void ChangedValueKeepsBeforeAndAfter()
    {
        var change = AuditChanges.Changed("Capacity", 20, 25, hidden: false);

        Assert.Equal(new AuditChange("Capacity", "20", "25"), change);
    }

    [Fact]
    public void PersonalFieldIsRecordedWithoutValues()
    {
        var change = AuditChanges.Changed("Email", "jan@example.com", "j.kowalski@example.com", hidden: true);

        Assert.Equal(new AuditChange("Email", Hidden: true), change);
    }

    [Theory]
    [InlineData(true, "true")]
    [InlineData(12.5, "12.5")]
    [InlineData(OfferStatus.Scheduled, "Scheduled")]
    public void ValuesAreFormattedIndependentlyOfCulture(object value, string expected)
    {
        Assert.Equal(expected, AuditChanges.Format(value));
    }

    [Fact]
    public void DatesAndTimesUseFixedFormat()
    {
        Assert.Equal("2027-05-20", AuditChanges.Format(new DateOnly(2027, 5, 20)));
        Assert.Equal("09:05", AuditChanges.Format(new TimeOnly(9, 5)));
        Assert.Equal(
            "2027-05-20 10:00:00 +02:00",
            AuditChanges.Format(new DateTimeOffset(2027, 5, 20, 10, 0, 0, TimeSpan.FromHours(2))));
    }

    [Fact]
    public void LongTextIsCut()
    {
        var formatted = AuditChanges.Format(new string('a', AuditChanges.MaxValueLength + 50));

        Assert.Equal(AuditChanges.MaxValueLength + 1, formatted!.Length);
        Assert.EndsWith("…", formatted);
    }

    [Fact]
    public void NewAndRemovedValuesSkipEmptyOnes()
    {
        Assert.Null(AuditChanges.Value("NameEn", null, hidden: false));
        Assert.Null(AuditChanges.Value("NameEn", "", hidden: false));
        Assert.Equal(new AuditChange("NamePl", After: "Piknik"), AuditChanges.Value("NamePl", "Piknik", hidden: false));
        Assert.Equal(
            new AuditChange("NamePl", Before: "Piknik"), AuditChanges.Value("NamePl", "Piknik", hidden: false, removed: true));
        Assert.Equal(new AuditChange("LastName", Hidden: true), AuditChanges.Value("LastName", "Kowalski", hidden: true));
    }

    [Fact]
    public void DetailsSkipMissingValues()
    {
        var details = AuditChanges.Details(("Kind", "offers"), ("Rows", 12), ("Scope", null));

        Assert.Equal([new AuditChange("Kind", After: "offers"), new AuditChange("Rows", After: "12")], details);
    }

    [Fact]
    public void EntryKeepsShortenedNamesAndNoEmptyUser()
    {
        var at = new DateTimeOffset(2027, 5, 20, 10, 0, 0, TimeSpan.Zero);

        var entry = AuditEntry.Create(at, " ", AuditAction.Update, new string('x', 100), new string('9', 200), []);

        Assert.Null(entry.UserId);
        Assert.Equal(AuditEntry.EntityTypeMaxLength, entry.EntityType.Length);
        Assert.Equal(AuditEntry.EntityIdMaxLength, entry.EntityId!.Length);
        Assert.Equal(at, entry.At);
        Assert.Null(entry.Changes);
    }
}
