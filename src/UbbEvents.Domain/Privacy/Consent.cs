namespace UbbEvents.Domain.Privacy;

public enum ConsentContext
{
    Registration = 0,
    Reservation = 1,
}

public sealed class Consent
{
    private Consent()
    {
    }

    public long Id { get; private set; }
    public string? UserId { get; private set; }
    public int ClauseVersionId { get; private set; }
    public ConsentContext Context { get; private set; }
    public int? ReservationId { get; private set; }
    public DateTimeOffset GivenAt { get; private set; }

    public static Consent ForRegistration(string userId, int clauseVersionId, DateTimeOffset now) =>
        New(userId, clauseVersionId, ConsentContext.Registration, null, now);

    public static Consent ForReservation(string userId, int clauseVersionId, int reservationId, DateTimeOffset now) =>
        New(userId, clauseVersionId, ConsentContext.Reservation, reservationId, now);

    private static Consent New(string userId, int clauseVersionId, ConsentContext context, int? reservationId, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        return new Consent
        {
            UserId = userId,
            ClauseVersionId = clauseVersionId,
            Context = context,
            ReservationId = reservationId,
            GivenAt = now,
        };
    }
}