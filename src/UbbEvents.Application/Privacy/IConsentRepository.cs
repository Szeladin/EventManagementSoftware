using UbbEvents.Domain.Privacy;

namespace UbbEvents.Application.Privacy;

public interface IConsentRepository
{
    void Add(Consent consent);
}