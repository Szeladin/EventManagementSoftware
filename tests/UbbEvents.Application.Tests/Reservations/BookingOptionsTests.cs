using UbbEvents.Application.Reservations;
using UbbEvents.Domain.Registrations;

namespace UbbEvents.Application.Tests.Reservations;

public sealed class BookingOptionsTests
{
    [Fact]
    public void PlacesFitUpToTheFreeOnes()
    {
        var limited = new BookingOptions(ReserveBlocker.None, 3, ReservationKinds.All);

        Assert.True(limited.Fits(3));
        Assert.False(limited.Fits(4));
        Assert.True((limited with { FreePlaces = null }).Fits(1000));
    }

    [Fact]
    public void OnlyMissingBlockerAndIncludedKindAllowBooking()
    {
        var groups = new BookingOptions(ReserveBlocker.None, 3, ReservationKinds.Group);

        Assert.True(groups.CanReserve);
        Assert.False((groups with { Blocker = ReserveBlocker.Full }).CanReserve);
        Assert.True(groups.Allows(ReservationKind.Group));
        Assert.False(groups.Allows(ReservationKind.Private));
    }
}
