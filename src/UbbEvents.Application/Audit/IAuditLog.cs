using UbbEvents.Domain.Audit;

namespace UbbEvents.Application.Audit;

public interface IAuditLog
{
    void Add(AuditEntry entry);
}