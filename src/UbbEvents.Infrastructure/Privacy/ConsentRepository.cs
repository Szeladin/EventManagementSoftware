using UbbEvents.Application.Privacy;
using UbbEvents.Domain.Privacy;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Privacy;

public sealed class ConsentRepository(AppDbContext db) : IConsentRepository
{
    public void Add(Consent consent) => db.Consents.Add(consent);
}