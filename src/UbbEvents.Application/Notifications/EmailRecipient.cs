using UbbEvents.Domain.Accounts;

namespace UbbEvents.Application.Notifications;

public sealed record EmailRecipient(string Email, string? FirstName, string? LastName, Language Language);