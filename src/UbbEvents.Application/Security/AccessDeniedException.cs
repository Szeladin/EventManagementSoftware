namespace UbbEvents.Application.Security;

public sealed class AccessDeniedException(string useCase)
    : Exception($"Brak dostępu do {useCase}.");
