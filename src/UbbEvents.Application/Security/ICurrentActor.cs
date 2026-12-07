using UbbEvents.Application.Accounts;

namespace UbbEvents.Application.Security;

public interface ICurrentActor
{
    Actor? Current { get; }

    bool IsSystem { get; }
}
