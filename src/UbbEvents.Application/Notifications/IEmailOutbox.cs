using UbbEvents.Domain.Notifications;

namespace UbbEvents.Application.Notifications;

public interface IEmailOutbox
{
    void Enqueue(EmailMessage message, DateTimeOffset now);

    Task<IReadOnlyList<OutgoingEmail>> DueAsync(DateTimeOffset now, int take, CancellationToken ct = default);

    void Forget(OutgoingEmail email);

    Task<int> DeleteOldAsync(DateTimeOffset sentBefore, DateTimeOffset failedBefore, CancellationToken ct = default);
}