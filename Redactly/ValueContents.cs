using System.Collections;
using System.Reflection;

namespace Redactly;

/// <summary>
/// Reads the contents of values, in the same way for <see cref="ValueRedactor"/> and <see cref="SensitiveValueFinder"/>.
/// </summary>
internal static class ValueContents
{
    /// <summary>
    /// The number of levels of nested values that are read.
    /// </summary>
    public const int MaxDepth = 8;

    /// <summary>
    /// The number of items of one collection that are read.
    /// </summary>
    public const int MaxItems = 100;

    /// <summary>
    /// The number of values in one logged value that are read. Without this limit, objects that refer to each other lead to
    /// millions of values.
    /// </summary>
    public const int MaxValues = 5000;

    public static IEnumerable<KeyValuePair<object, object?>> ReadEntries(IDictionary dictionary) =>
        dictionary.Keys.Cast<object>().Select(key => KeyValuePair.Create(key, dictionary[key]));

    public static IEnumerable<object?> ReadItems(IEnumerable items, SensitiveType type)
    {
        IEnumerator enumerator = type.PairSequence is null
            ? items.GetEnumerator()
            : (IEnumerator)type.PairSequence.GetMethod(nameof(IEnumerable.GetEnumerator))!.Invoke(items, null)!;

        using var disposable = enumerator as IDisposable;
        while (enumerator.MoveNext())
        {
            yield return enumerator.Current;
        }
    }

    public static KeyValuePair<object?, object?> ReadPair(object pair)
    {
        Type type = pair.GetType();
        PropertyInfo key = type.GetProperty(nameof(KeyValuePair<,>.Key))!;
        PropertyInfo value = type.GetProperty(nameof(KeyValuePair<,>.Value))!;

        return KeyValuePair.Create(key.GetValue(pair), value.GetValue(pair));
    }
}
