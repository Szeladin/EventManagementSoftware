using UbbEvents.Domain.Editions;

namespace UbbEvents.Domain.Registrations;

public static class ReservationRules
{
    public static bool CanReserve(Edition edition, DateOnly slotDate, DateOnly today) =>
        edition.AcceptsReservations(today) && slotDate >= today;

    public static bool CanReserve(Edition edition, DateOnly date, TimeOnly start, DateTime localNow)
    {
        var today = DateOnly.FromDateTime(localNow);
        return CanReserve(edition, date, today) && !HasStarted(date, start, localNow);
    }

    public static bool HasStarted(DateOnly date, TimeOnly start, DateTime localNow) => date.ToDateTime(start) <= localNow;

    public static DateOnly LastChangeDay(DateOnly slotDate, int changeDeadlineDays) => slotDate.AddDays(-changeDeadlineDays);

    public static bool CanChange(DateOnly date, TimeOnly? start, int changeDeadlineDays, DateTime localNow)
    {
        var today = DateOnly.FromDateTime(localNow);
        var lastDay = LastChangeDay(date, changeDeadlineDays);
        return today < lastDay
            || (today == lastDay && (changeDeadlineDays > 0 || start is null || start > TimeOnly.FromDateTime(localNow)));
    }

    public static DateOnly ReminderDay(DateOnly targetDate, int daysBefore) => targetDate.AddDays(-daysBefore);

    public static bool ReminderDue(DateOnly targetDate, int daysBefore, DateOnly createdOn, DateOnly today)
    {
        var reminderDay = ReminderDay(targetDate, daysBefore);
        return daysBefore > 0 && today >= reminderDay && today < targetDate && createdOn < reminderDay;
    }
}