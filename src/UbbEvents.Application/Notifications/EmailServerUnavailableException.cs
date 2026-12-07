namespace UbbEvents.Application.Notifications;

public sealed class EmailServerUnavailableException(string message, Exception inner) : Exception(message, inner);