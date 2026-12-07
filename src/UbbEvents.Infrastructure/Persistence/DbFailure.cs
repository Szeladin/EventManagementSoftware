namespace UbbEvents.Infrastructure.Persistence;

public enum DbFailure
{
    None = 0,
    Duplicate = 1,
    InUse = 2,
    Deadlock = 3,
}