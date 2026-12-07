using UbbEvents.Domain.Common;
using UbbEvents.Domain.Editions;

namespace UbbEvents.Domain.Tests.Editions;

public class EditionTests
{
    private static readonly DateOnly Start = new(2027, 5, 20);
    private static readonly DateOnly End = new(2027, 5, 22);

    private static Edition NewEdition() =>
        Edition.Create("Festiwal Nauki 2027", "Science Festival 2027", null, null, Start, End);

    [Fact]
    public void EditionIsPublicOnlyWhenPublishedAndUntilItsLastDay()
    {
        var edition = NewEdition();
        Assert.False(edition.IsPublicOn(Start));

        edition.AddMainEvent("Piknik", null, null, null, Start, End);
        edition.Publish();

        Assert.True(edition.IsPublicOn(Start.AddDays(-30)));
        Assert.True(edition.IsPublicOn(End));
        Assert.False(edition.IsPublicOn(End.AddDays(1)));
    }

    [Fact]
    public void CreateTrimsNamesAndStartsAsDraft()
    {
        var edition = Edition.Create("  Festiwal  ", "  ", " opis ", null, Start, End);

        Assert.Equal("Festiwal", edition.NamePl);
        Assert.Null(edition.NameEn);
        Assert.Equal("opis", edition.DescriptionPl);
        Assert.False(edition.IsPublished);
        Assert.Equal(1, edition.ChangeDeadlineDays);
        Assert.Equal(1, edition.ReminderDaysBefore);
    }

    [Fact]
    public void CreateRequiresPolishName()
    {
        var ex = Assert.Throws<DomainException>(() => Edition.Create(" ", null, null, null, Start, End));

        Assert.Equal(DomainErrors.NameRequired, ex.Code);
    }

    [Fact]
    public void CreateRejectsEndBeforeStart()
    {
        var ex = Assert.Throws<DomainException>(() => Edition.Create("Festiwal", null, null, null, End, Start));

        Assert.Equal(DomainErrors.DateRange, ex.Code);
    }

    [Fact]
    public void CreateRejectsTooLongName()
    {
        var name = new string('a', Edition.NameMaxLength + 1);

        var ex = Assert.Throws<DomainException>(() => Edition.Create(name, null, null, null, Start, End));

        Assert.Equal(DomainErrors.TextTooLong, ex.Code);
    }

    [Fact]
    public void AddMainEventRejectsDatesOutsideEdition()
    {
        var edition = NewEdition();

        var ex = Assert.Throws<DomainException>(() =>
            edition.AddMainEvent("Piknik", null, null, null, Start.AddDays(-1), Start));

        Assert.Equal(DomainErrors.MainEventOutsideEdition, ex.Code);
        Assert.Empty(edition.MainEvents);
    }

    [Fact]
    public void UpdateDetailsRejectsDatesThatCutOffMainEvent()
    {
        var edition = NewEdition();
        edition.AddMainEvent("Piknik", null, null, null, End, End);

        var ex = Assert.Throws<DomainException>(() =>
            edition.UpdateDetails("Festiwal", null, null, null, Start, End.AddDays(-1)));

        Assert.Equal(DomainErrors.MainEventOutsideEdition, ex.Code);
        Assert.Equal(End, edition.EndDate);
    }

    [Fact]
    public void PublishWithoutMainEventsCreatesOneLikeTheEdition()
    {
        var edition = NewEdition();

        edition.Publish();

        var only = Assert.Single(edition.MainEvents);
        Assert.True(edition.IsPublished);
        Assert.Equal(edition.NamePl, only.NamePl);
        Assert.Equal((Start, End), (only.StartDate, only.EndDate));
    }

    [Fact]
    public void SingleEventFollowingEditionChangesWithIt()
    {
        var edition = NewEdition();
        edition.Publish();

        edition.UpdateDetails("Dzień Nauki", "Science Day", null, null, Start.AddDays(1), End.AddDays(3));

        var only = Assert.Single(edition.MainEvents);
        Assert.Equal(("Dzień Nauki", "Science Day"), (only.NamePl, only.NameEn));
        Assert.Equal((Start.AddDays(1), End.AddDays(3)), (only.StartDate, only.EndDate));
    }

    [Fact]
    public void SingleEventWithOwnNameKeepsItButFollowsDates()
    {
        var edition = NewEdition();
        edition.AddMainEvent("Piknik", null, null, null, Start, End);

        edition.UpdateDetails("Festiwal 2027", null, null, null, Start, End.AddDays(1));

        var only = Assert.Single(edition.MainEvents);
        Assert.Equal("Piknik", only.NamePl);
        Assert.Equal(End.AddDays(1), only.EndDate);
    }

    [Fact]
    public void PublishWithMainEventSucceeds()
    {
        var edition = NewEdition();
        edition.AddMainEvent("Piknik", null, null, null, Start, Start);

        edition.Publish();

        Assert.True(edition.IsPublished);
    }

    [Fact]
    public void RemoveMainEventKeepsLastOneWhilePublished()
    {
        var edition = NewEdition();
        var mainEvent = edition.AddMainEvent("Piknik", null, null, null, Start, Start);
        edition.Publish();

        var ex = Assert.Throws<DomainException>(() => edition.RemoveMainEvent(mainEvent.Id));

        Assert.Equal(DomainErrors.PublishRequiresMainEvent, ex.Code);
        Assert.Single(edition.MainEvents);
    }

    [Fact]
    public void RemoveMainEventInDraftRemovesIt()
    {
        var edition = NewEdition();
        var mainEvent = edition.AddMainEvent("Piknik", null, null, null, Start, Start);

        Assert.True(edition.RemoveMainEvent(mainEvent.Id));
        Assert.Empty(edition.MainEvents);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(1, -1)]
    [InlineData(61, 1)]
    public void UpdateReservationSettingsRejectsValuesOutOfRange(int changeDays, int reminderDays)
    {
        var edition = NewEdition();

        var ex = Assert.Throws<DomainException>(() => edition.UpdateReservationSettings(changeDays, reminderDays));

        Assert.Equal(DomainErrors.ValueOutOfRange, ex.Code);
    }

    [Fact]
    public void SetTimeWindowReplacesWindowOfSameKind()
    {
        var edition = NewEdition();
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2027, 4, 1), new DateOnly(2027, 4, 30));

        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2027, 4, 10), new DateOnly(2027, 5, 10));

        var window = Assert.Single(edition.TimeWindows);
        Assert.Equal(new DateOnly(2027, 4, 10), window.OpensOn);
        Assert.Equal(new DateOnly(2027, 5, 10), window.ClosesOn);
    }

    [Fact]
    public void SetTimeWindowRejectsCloseBeforeOpen()
    {
        var edition = NewEdition();

        var ex = Assert.Throws<DomainException>(() =>
            edition.SetTimeWindow(TimeWindowKind.Approval, new DateOnly(2027, 4, 2), new DateOnly(2027, 4, 1)));

        Assert.Equal(DomainErrors.DateRange, ex.Code);
    }

    [Fact]
    public void ClearTimeWindowRemovesIt()
    {
        var edition = NewEdition();
        edition.SetTimeWindow(TimeWindowKind.Approval, new DateOnly(2027, 4, 1), new DateOnly(2027, 4, 2));

        edition.ClearTimeWindow(TimeWindowKind.Approval);

        Assert.Empty(edition.TimeWindows);
        Assert.Equal(TimeWindowState.NotSet, edition.WindowState(TimeWindowKind.Approval, new DateOnly(2027, 4, 1)));
    }

    [Theory]
    [InlineData(2027, 3, 31, TimeWindowState.Scheduled)]
    [InlineData(2027, 4, 1, TimeWindowState.Open)]
    [InlineData(2027, 4, 30, TimeWindowState.Open)]
    [InlineData(2027, 5, 1, TimeWindowState.Closed)]
    public void WindowStateIncludesBothBoundaryDays(int year, int month, int day, TimeWindowState expected)
    {
        var edition = NewEdition();
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2027, 4, 1), new DateOnly(2027, 4, 30));

        Assert.Equal(expected, edition.WindowState(TimeWindowKind.Registration, new DateOnly(year, month, day)));
    }

    [Fact]
    public void GetTimeWindowWarningsConsistentWindowsReturnsNone()
    {
        var edition = NewEdition();
        edition.SetTimeWindow(TimeWindowKind.OfferSubmission, new DateOnly(2027, 1, 10), new DateOnly(2027, 2, 28));
        edition.SetTimeWindow(TimeWindowKind.Approval, new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 15));
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2027, 3, 16), new DateOnly(2027, 5, 19));

        Assert.Empty(edition.GetTimeWindowWarnings());
    }

    [Fact]
    public void GetTimeWindowWarningsReportsEachInconsistency()
    {
        var edition = NewEdition();
        edition.SetTimeWindow(TimeWindowKind.OfferSubmission, new DateOnly(2027, 1, 10), Start);
        edition.SetTimeWindow(TimeWindowKind.Approval, new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 15));
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2027, 3, 15), End.AddDays(1));

        var warnings = edition.GetTimeWindowWarnings();

        Assert.Equal(
            [
                TimeWindowWarning.SubmissionEndsAfterEditionStart,
                TimeWindowWarning.ApprovalEndsBeforeSubmission,
                TimeWindowWarning.RegistrationStartsBeforeApprovalEnds,
                TimeWindowWarning.RegistrationEndsAfterEdition,
            ],
            warnings);
    }

    [Fact]
    public void AcceptsOffersOnlyWhenPublishedAndWindowOpen()
    {
        var edition = NewEdition();
        edition.AddMainEvent("Piknik", null, null, null, Start, Start);
        var today = new DateOnly(2027, 2, 10);

        Assert.False(edition.AcceptsOffers(today));

        edition.SetTimeWindow(TimeWindowKind.OfferSubmission, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28));
        Assert.False(edition.AcceptsOffers(today));

        edition.Publish();
        Assert.True(edition.AcceptsOffers(today));
        Assert.True(edition.AcceptsOffers(new DateOnly(2027, 2, 28)));
        Assert.False(edition.AcceptsOffers(new DateOnly(2027, 3, 1)));
    }

    [Fact]
    public void StatusFollowsPublicationAndLastDay()
    {
        var edition = NewEdition();

        Assert.Equal(EditionStatus.Draft, edition.StatusOn(End.AddDays(10)));

        edition.Publish();
        Assert.Equal(EditionStatus.Published, edition.StatusOn(Start.AddDays(-30)));
        Assert.Equal(EditionStatus.Published, edition.StatusOn(End));
        Assert.Equal(EditionStatus.Finished, edition.StatusOn(End.AddDays(1)));
    }

    [Fact]
    public void OnlyDraftCanBeDeleted()
    {
        var edition = NewEdition();
        edition.EnsureCanDelete();

        edition.Publish();
        var ex = Assert.Throws<DomainException>(edition.EnsureCanDelete);
        Assert.Equal(DomainErrors.EditionPublished, ex.Code);

        edition.Unpublish(upcomingReservations: 0);
        edition.EnsureCanDelete();
    }

    [Fact]
    public void EditionWithUpcomingReservationsStaysPublished()
    {
        var edition = NewEdition();
        edition.Publish();

        var ex = Assert.Throws<DomainException>(() => edition.Unpublish(upcomingReservations: 1));

        Assert.Equal(DomainErrors.EditionHasReservations, ex.Code);
        Assert.True(edition.IsPublished);
    }

    [Fact]
    public void ReservationsCloseWhenTheEditionEnds()
    {
        var edition = Edition.Create("Festiwal", null, null, null, new DateOnly(2027, 5, 20), new DateOnly(2027, 5, 22));
        edition.SetTimeWindow(TimeWindowKind.Registration, new DateOnly(2027, 5, 1), new DateOnly(2027, 5, 30));
        edition.Publish();

        Assert.True(edition.AcceptsReservations(new DateOnly(2027, 5, 22)));
        Assert.False(edition.AcceptsReservations(new DateOnly(2027, 5, 23)));
    }
}
