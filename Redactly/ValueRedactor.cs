using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.Compliance.Redaction;

namespace Redactly;

/// <summary>
/// Replaces sensitive values, including the ones inside objects and collections.
/// </summary>
internal sealed class ValueRedactor(IRedactorProvider redactors, LogRedactionOptions options)
{
    private const int MaxDepth = 8;
    private const int MaxItems = 100;

    private readonly SensitiveTypeInspector inspector = new(options);

    /// <summary>
    /// Returns <c>null</c> when nothing has to change, so that the original state can be passed on untouched.
    /// </summary>
    public RedactedState? TryRedact(IReadOnlyList<KeyValuePair<string, object?>> pairs)
    {
        KeyValuePair<string, object?>[]? copy = null;

        for (int index = 0; index < pairs.Count; index++)
        {
            (string name, object? value) = pairs[index];
            if (name != MessageTemplate.OriginalFormatKey && NeedsRedaction(name, value))
            {
                copy ??= pairs.ToArray();
                copy[index] = new KeyValuePair<string, object?>(name, Redact(name, value));
            }
        }

        return copy is null ? null : new RedactedState(copy);
    }

    public bool NeedsRedaction(string name, object? value) => value is not null
        && (inspector.ClassifyName(name) is not null || inspector.Inspect(value.GetType()).MayContainSensitiveData);

    public object? Redact(string name, object? value) => Redact(value, inspector.ClassifyName(name), depth: 0, []);

    public static string? ToText(object? value) => value is object?[] items
        ? $"[{string.Join(", ", items)}]"
        : Convert.ToString(value, CultureInfo.InvariantCulture);

    private object? Redact(object? value, DataClassification? inherited, int depth, List<object> path)
    {
        if (value is null)
        {
            return null;
        }

        if (value is ClassifiedValue classified)
        {
            return Redact(classified.Value, classified.Classification, depth, path);
        }

        if (depth > MaxDepth)
        {
            return "[max depth]";
        }

        SensitiveType type = inspector.Inspect(value.GetType());
        DataClassification? classification = inherited ?? type.Classification;

        // The items of a marked collection are redacted one by one
        bool isCollection = value is IEnumerable and not string;
        if (classification is not null && !isCollection)
        {
            return redactors.GetRedactor(classification.Value).Redact(Convert.ToString(value, CultureInfo.InvariantCulture));
        }

        if (classification is null && !type.MayContainSensitiveData)
        {
            return value;
        }

        if (path.Exists(parent => ReferenceEquals(parent, value)))
        {
            return "[circular]";
        }

        path.Add(value);
        try
        {
            return RedactContents(value, type, classification, depth + 1, path);
        }
        finally
        {
            path.RemoveAt(path.Count - 1);
        }
    }

    private object RedactContents(object value, SensitiveType type, DataClassification? classification, int depth,
        List<object> path)
    {
        return value switch
        {
            IDictionary dictionary => RedactDictionary(dictionary, classification, depth, path),
            IEnumerable items => RedactItems(items, classification, depth, path),
            ITuple tuple => RedactTuple(tuple, depth, path),
            _ when SensitiveTypeInspector.IsKeyValuePair(value.GetType()) => RedactPair(value, depth, path),
            _ => RedactProperties(value, type, depth, path)
        };
    }

    private string RedactDictionary(IDictionary dictionary, DataClassification? classification, int depth, List<object> path)
    {
        IEnumerable<string> entries = dictionary.Keys.Cast<object>()
            .Take(MaxItems)
            .Select(key => RedactEntry(key, dictionary[key], classification, depth, path));

        return $"{{ {string.Join(", ", entries)} }}";
    }

    /// <summary>
    /// Handles the items of dictionaries that don't implement <see cref="IDictionary"/>.
    /// </summary>
    private string RedactPair(object pair, int depth, List<object> path)
    {
        Type type = pair.GetType();
        object? key = type.GetProperty(nameof(KeyValuePair<object, object>.Key))!.GetValue(pair);
        object? value = type.GetProperty(nameof(KeyValuePair<object, object>.Value))!.GetValue(pair);

        return RedactEntry(key, value, classification: null, depth, path);
    }

    private string RedactEntry(object? key, object? value, DataClassification? classification, int depth, List<object> path)
    {
        DataClassification? entryClassification = classification ?? inspector.ClassifyName(key?.ToString() ?? "");
        return $"{key} = {ToText(Redact(value, entryClassification, depth, path))}";
    }

    private object?[] RedactItems(IEnumerable items, DataClassification? classification, int depth, List<object> path) =>
        items.Cast<object?>()
            .Take(MaxItems)
            .Select(object? (item) => ToText(Redact(item, classification, depth, path)))
            .ToArray();

    private string RedactTuple(ITuple tuple, int depth, List<object> path)
    {
        IEnumerable<string?> items = Enumerable.Range(0, tuple.Length)
            .Select(index => ToText(Redact(tuple[index], inherited: null, depth, path)));

        return $"({string.Join(", ", items)})";
    }

    private string RedactProperties(object value, SensitiveType type, int depth, List<object> path)
    {
        StringBuilder text = new StringBuilder(value.GetType().Name).Append(" { ");

        for (int index = 0; index < type.Properties.Length; index++)
        {
            SensitiveProperty property = type.Properties[index];
            text.Append(index == 0 ? "" : ", ")
                .Append(property.Property.Name)
                .Append(" = ")
                .Append(TryGetValue(property, value, out object? propertyValue)
                    ? ToText(Redact(propertyValue, property.Classification, depth, path))
                    : "[error]");
        }

        return text.Append(" }").ToString();
    }

    private static bool TryGetValue(SensitiveProperty property, object owner, out object? value)
    {
        try
        {
            value = property.Property.GetValue(owner);
            return true;
        }
        catch (TargetInvocationException)
        {
            value = null;
            return false;
        }
    }
}
