namespace UbbEvents.Domain.Tests;

internal static class TestSetter
{
    public static void Id(object entity, int id) => Property(entity, "Id", id);

    public static void Property(object entity, string name, object value) =>
        entity.GetType().GetProperty(name)!.SetValue(entity, value);
}