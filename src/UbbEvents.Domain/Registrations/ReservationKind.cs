namespace UbbEvents.Domain.Registrations;

public enum ReservationKind
{
    Private = 0,
    Group = 1,
}

[Flags]
public enum ReservationKinds
{
    None = 0,
    Private = 1,
    Group = 2,
    All = Private | Group,
}

public enum ReservationStatus
{
    Confirmed = 0,
    CancelledByUser = 1,
    CancelledByOrganizer = 2,
}

public static class ReservationKindExtensions
{
    public static ReservationKinds AsFlag(this ReservationKind kind) =>
        kind == ReservationKind.Group ? ReservationKinds.Group : ReservationKinds.Private;

    public static ReservationKinds Without(this ReservationKinds kinds, ReservationKind kind) => kinds & ~kind.AsFlag();

    public static bool Includes(this ReservationKinds kinds, ReservationKind kind) => (kinds & kind.AsFlag()) != 0;

    public static bool Covers(this ReservationKinds kinds, ReservationKinds reserved) => (reserved & ~kinds) == ReservationKinds.None;
}