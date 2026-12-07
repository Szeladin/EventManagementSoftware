namespace UbbEvents.Application.Accounts;

public sealed record Actor(string UserId, IReadOnlyCollection<string> Roles, bool HasTwoFactor);