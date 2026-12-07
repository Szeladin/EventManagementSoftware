using UbbEvents.Application.Audit;
using UbbEvents.Domain.Audit;
using UbbEvents.Infrastructure.Persistence;

namespace UbbEvents.Infrastructure.Audit;

public sealed class AuditLogRepository(AppDbContext db) : IAuditLog
{
    public void Add(AuditEntry entry) => db.AuditEntries.Add(entry);
}