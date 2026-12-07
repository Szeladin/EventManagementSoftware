namespace UbbEvents.Application.Programme;

public interface IPlacesChanges
{
    long Version { get; }

    Task<long> WaitAsync(long seen, CancellationToken ct = default);
}
