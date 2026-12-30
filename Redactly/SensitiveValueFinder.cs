using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Finds the sensitive values that <see cref="ValueRedactor"/> would redact, without changing or redacting anything.
/// </summary>
/// <remarks>
/// The items of a sequence without a fixed number of items, such as a LINQ query, are not read. Reading them could change what
/// the application does.
/// </remarks>
internal sealed class SensitiveValueFinder(SensitiveTypeInspector inspector)
{
    private const int MaxDepth = 8;
    private const int MaxItems = 100;

    /// <summary>
    /// Finds the sensitive values in a value that is logged under the given name.
    /// </summary>
    public IEnumerable<SensitiveValue> Find(string name, object? value) =>
        Find(name.TrimStart('@', '$'), value, inspector.ClassifyName(name), []);

    /// <summary>
    /// Finds the sensitive values in a state that has no name.
    /// </summary>
    public IEnumerable<SensitiveValue> Find(object state) => Find(state.GetType().Name, state, inherited: null, []);

    private IEnumerable<SensitiveValue> Find(string path, object? value, DataClassification? inherited, object[] parents)
    {
        if (value is null)
        {
            return [];
        }

        if (value is ClassifiedValue classified)
        {
            return Find(path, classified.Value, classified.Classification, parents);
        }

        SensitiveType type = inspector.Inspect(value.GetType());
        if ((inherited ?? type.Classification) is { } classification)
        {
            return [new SensitiveValue(path, classification)];
        }

        bool canSkip = !type.MayContainSensitiveData
            || parents.Length > MaxDepth
            || Array.Exists(parents, parent => ReferenceEquals(parent, value));

        return canSkip ? [] : FindInContents(path, value, type, [.. parents, value]);
    }

    private IEnumerable<SensitiveValue> FindInContents(string path, object value, SensitiveType type, object[] parents)
    {
        return value switch
        {
            IDictionary dictionary => dictionary.Keys.Cast<object>()
                .Take(MaxItems)
                .SelectMany(key => FindInEntry(path, key, dictionary[key], parents)),
            IEnumerable items => HasFixedSize(items)
                ? items.Cast<object?>().Take(MaxItems).SelectMany(item => FindInItem(path, item, parents))
                : [],
            ITuple tuple => Enumerable.Range(0, tuple.Length)
                .SelectMany(index => Find($"{path}.Item{index + 1}", tuple[index], inherited: null, parents)),
            _ when SensitiveTypeInspector.IsKeyValuePair(value.GetType()) => FindInPair(path, value, parents),
            _ => type.Properties.SelectMany(property =>
                Find($"{path}.{property.Property.Name}", GetValue(property.Property, value), property.Classification, parents))
        };
    }

    private IEnumerable<SensitiveValue> FindInItem(string path, object? item, object[] parents) =>
        item is not null && SensitiveTypeInspector.IsKeyValuePair(item.GetType())
            ? FindInPair(path, item, parents)
            : Find($"{path}[]", item, inherited: null, parents);

    private IEnumerable<SensitiveValue> FindInPair(string path, object pair, object[] parents)
    {
        Type type = pair.GetType();
        object? key = type.GetProperty(nameof(KeyValuePair<object, object>.Key))!.GetValue(pair);
        object? value = type.GetProperty(nameof(KeyValuePair<object, object>.Value))!.GetValue(pair);

        return FindInEntry(path, key, value, parents);
    }

    /// <summary>
    /// Only includes the key when it is a known name, because other keys can be sensitive data themselves.
    /// </summary>
    private IEnumerable<SensitiveValue> FindInEntry(string path, object? key, object? value, object[] parents)
    {
        string name = key?.ToString() ?? "";
        DataClassification? classification = inspector.ClassifyName(name);

        return Find(classification is null ? $"{path}[]" : $"{path}[{name}]", value, classification, parents);
    }

    private static bool HasFixedSize(IEnumerable items) => items is ICollection
        || items.GetType().GetInterfaces().Any(type => type.IsGenericType
            && (type.GetGenericTypeDefinition() == typeof(ICollection<>)
                || type.GetGenericTypeDefinition() == typeof(IReadOnlyCollection<>)));

    private static object? GetValue(PropertyInfo property, object owner)
    {
        try
        {
            return property.GetValue(owner);
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }
}
