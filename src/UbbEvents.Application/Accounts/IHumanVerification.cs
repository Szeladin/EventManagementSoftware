namespace UbbEvents.Application.Accounts;

public interface IHumanVerification
{
    bool LockedOut(string email);

    bool Required(string email);

    void RecordFailure(string email);

    void RecordSuccess(string email);

    Task<bool> PassedAsync(CancellationToken ct = default);
}
