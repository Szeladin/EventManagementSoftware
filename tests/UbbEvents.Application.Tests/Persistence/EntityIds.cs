namespace UbbEvents.Application.Tests.Persistence;

internal static class EntityIds
{
    public static T WithId<T>(this T entity, int id)
        where T : class
    {
        typeof(T).GetProperty("Id")!.SetValue(entity, id);
        return entity;
    }
}