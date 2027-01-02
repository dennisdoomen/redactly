using System.Collections;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Compliance.Classification;
using Redactly.Inspection;
using Redactly.Redaction;
using Reflectify;

namespace Redactly.Reporting;

/// <summary>
/// Finds the sensitive values that <see cref="ValueRedactor"/> would redact, without changing or redacting anything.
/// </summary>
/// <remarks>
/// The items of a sequence without a fixed number of items, such as a LINQ query, are not read. Reading them could change what
/// the application does.
/// </remarks>
internal sealed class SensitiveValueFinder(SensitiveTypeInspector inspector)
{
    /// <summary>
    /// Finds the sensitive values in a value that is logged under the given name.
    /// </summary>
    public IEnumerable<SensitiveValue> Find(string name, object? value) =>
        Find(name.TrimStart('@', '$'), value, inspector.ClassifyName(name), []).Take(ValueContents.MaxValues);

    /// <summary>
    /// Finds the sensitive values in a state that has no name.
    /// </summary>
    public IEnumerable<SensitiveValue> Find(object state) =>
        Find(state.GetType().Name, state, inherited: null, []).Take(ValueContents.MaxValues);

    /// <summary>
    /// Finds the sensitive values in a nested value. The path describes where the value is, such as
    /// <c>Order.Customer.Email</c>.
    /// </summary>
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
            || parents.Length > ValueContents.MaxDepth
            || Array.Exists(parents, parent => ReferenceEquals(parent, value));

        return canSkip ? [] : FindInContents(path, value, type, [.. parents, value]);
    }

    /// <summary>
    /// Searches the items or properties of a value.
    /// </summary>
    private IEnumerable<SensitiveValue> FindInContents(string path, object value, SensitiveType type, object[] parents)
    {
        return value switch
        {
            IDictionary dictionary => ValueContents.ReadEntries(dictionary)
                .Take(ValueContents.MaxItems)
                .SelectMany(entry => FindInEntry(path, entry.Key, entry.Value, parents)),
            IEnumerable items => type.IsLazy
                ? []
                : ValueContents.ReadItems(items, type)
                    .Take(ValueContents.MaxItems)
                    .SelectMany(item => FindInItem(path, item, parents)),
            ITuple tuple => FindInTuple(path, tuple, parents),
            _ when value.GetType().IsKeyValuePair() => FindInPair(path, value, parents),
            _ => type.Members.SelectMany(member => member.TryGetValue(value, out object? memberValue)
                ? Find($"{path}.{member.Name}", memberValue, member.Classification, parents)
                : [])
        };
    }

    /// <summary>
    /// Searches an item of a collection. The items of some dictionaries are pairs of a name and a value.
    /// </summary>
    private IEnumerable<SensitiveValue> FindInItem(string path, object? item, object[] parents) =>
        item is not null && item.GetType().IsKeyValuePair()
            ? FindInPair(path, item, parents)
            : Find($"{path}[]", item, inherited: null, parents);

    /// <summary>
    /// Searches the items of a tuple. In a tuple of a name and a value, the name can make the value sensitive.
    /// </summary>
    private IEnumerable<SensitiveValue> FindInTuple(string path, ITuple tuple, object[] parents)
    {
        DataClassification? named = inspector.ClassifyName(SensitiveTypeInspector.GetNameInTuple(tuple));

        return Enumerable.Range(0, tuple.Length)
            .SelectMany(index => Find($"{path}.Item{index + 1}", tuple[index], index == 1 ? named : null, parents));
    }

    /// <summary>
    /// Searches the key and the value of a pair.
    /// </summary>
    private IEnumerable<SensitiveValue> FindInPair(string path, object pair, object[] parents)
    {
        (object? key, object? value) = ValueContents.ReadPair(pair);
        return FindInEntry(path, key, value, parents);
    }

    /// <summary>
    /// Only includes the key when it is a known name, because other keys can be sensitive data themselves.
    /// </summary>
    private IEnumerable<SensitiveValue> FindInEntry(string path, object? key, object? value, object[] parents)
    {
        string name = key?.ToString() ?? "";
        DataClassification? classification = inspector.ClassifyName(name);
        string valuePath = classification is null ? $"{path}[]" : $"{path}[{name}]";

        return Find($"{path}[].Key", key, inherited: null, parents)
            .Concat(Find(valuePath, value, classification, parents));
    }
}
