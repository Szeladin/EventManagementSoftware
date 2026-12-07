using System.Collections;
using System.Reflection;

namespace UbbEvents.Application.Tests.Persistence;

public sealed class FakeSnapshot
{
    private readonly List<Action> restore = [];

    private FakeSnapshot()
    {
    }

    public static FakeSnapshot Of(object database)
    {
        var snapshot = new FakeSnapshot();
        foreach (var repository in Fields(database).Where(value => value.GetType().Name.StartsWith("Fake", StringComparison.Ordinal)))
        {
            foreach (var collection in Fields(repository))
            {
                snapshot.Remember(collection);
            }
        }

        return snapshot;
    }

    public void Restore() => restore.ForEach(action => action());

    private static IEnumerable<object> Fields(object owner) =>
        owner.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Select(field => field.GetValue(owner))
            .OfType<object>();

    private void Remember(object collection)
    {
        if (collection is IDictionary dictionary)
        {
            var entries = dictionary.Keys.Cast<object>().Select(key => (Key: key, Value: dictionary[key])).ToList();
            restore.Add(() =>
            {
                dictionary.Clear();
                entries.ForEach(entry => dictionary[entry.Key] = entry.Value);
            });
        }
        else if (collection is IList list)
        {
            var items = list.Cast<object?>().ToList();
            restore.Add(() =>
            {
                list.Clear();
                items.ForEach(item => list.Add(item));
            });
        }
        else if (collection.GetType() is { IsGenericType: true } type && type.GetGenericTypeDefinition() == typeof(HashSet<>))
        {
            var items = ((IEnumerable)collection).Cast<object?>().ToList();
            restore.Add(() =>
            {
                type.GetMethod(nameof(HashSet<int>.Clear))!.Invoke(collection, null);
                items.ForEach(item => type.GetMethod(nameof(HashSet<int>.Add))!.Invoke(collection, [item]));
            });
        }
    }
}
