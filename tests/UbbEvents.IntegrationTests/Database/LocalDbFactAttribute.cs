namespace UbbEvents.IntegrationTests.Database;

public sealed class LocalDbFactAttribute : FactAttribute
{
    public LocalDbFactAttribute() => Skip = LocalDb.SkipReason;
}
