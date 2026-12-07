using UbbEvents.Domain.Common;
using UbbEvents.Domain.Configuration;

namespace UbbEvents.Domain.Tests.Configuration;

public class AppSettingsTests
{
    [Fact]
    public void CreateDefaultUsesDefaultRetention()
    {
        var settings = AppSettings.CreateDefault();

        Assert.Equal(AppSettings.SingletonId, settings.Id);
        Assert.Equal(7, settings.AnonymizationDaysAfterEdition);
        Assert.Equal(1, settings.AuditRetentionMonths);
        Assert.Equal(24, settings.InactiveAccountMonths);
        Assert.Equal(30, settings.InactiveDeletionDays);
    }

    [Fact]
    public void UpdateStoresNewValues()
    {
        var settings = AppSettings.CreateDefault();

        settings.Update(14, 3, 12, 60);

        Assert.Equal(14, settings.AnonymizationDaysAfterEdition);
        Assert.Equal(3, settings.AuditRetentionMonths);
        Assert.Equal(12, settings.InactiveAccountMonths);
        Assert.Equal(60, settings.InactiveDeletionDays);
    }

    [Fact]
    public void PeriodsGiveTheDatesUsedByRetention()
    {
        var settings = AppSettings.CreateDefault();
        settings.Update(10, 1, 24, 30);
        var now = new DateTimeOffset(2027, 3, 31, 12, 0, 0, TimeSpan.Zero);
        var today = new DateOnly(2027, 3, 31);

        Assert.Equal(new DateTimeOffset(2027, 2, 28, 12, 0, 0, TimeSpan.Zero), settings.AuditEntriesKeptSince(now));
        Assert.Equal(new DateOnly(2027, 3, 21), settings.LastDayToAnonymize(today));
        Assert.Equal(new DateTimeOffset(2025, 3, 31, 12, 0, 0, TimeSpan.Zero), settings.InactiveBefore(now));
        Assert.Equal(new DateTimeOffset(2027, 3, 1, 12, 0, 0, TimeSpan.Zero), settings.WarnedBefore(now));
        Assert.Equal(new DateOnly(2027, 4, 30), settings.DeletionDate(today));
    }

    [Theory]
    [InlineData(0, 1, 24, 30)]
    [InlineData(366, 1, 24, 30)]
    [InlineData(7, 0, 24, 30)]
    [InlineData(7, 61, 24, 30)]
    [InlineData(7, 1, 5, 30)]
    [InlineData(7, 1, 121, 30)]
    [InlineData(7, 1, 24, 6)]
    [InlineData(7, 1, 24, 366)]
    public void UpdateRejectsValuesOutOfRange(int anonymizationDays, int auditMonths, int inactiveMonths, int deletionDays)
    {
        var settings = AppSettings.CreateDefault();

        var ex = Assert.Throws<DomainException>(() =>
            settings.Update(anonymizationDays, auditMonths, inactiveMonths, deletionDays));

        Assert.Equal(DomainErrors.ValueOutOfRange, ex.Code);
        Assert.Equal(7, settings.AnonymizationDaysAfterEdition);
    }
}