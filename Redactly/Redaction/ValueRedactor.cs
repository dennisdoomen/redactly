using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.Compliance.Redaction;
using Redactly.Inspection;
using Redactly.Logging;
using Reflectify;

namespace Redactly.Redaction;

/// <summary>
/// Replaces sensitive values, including the ones inside objects and collections.
/// </summary>
/// <remarks>
/// A value without anything to redact is returned as is, so that it is logged in the same way as without Redactly.
/// </remarks>
internal sealed class ValueRedactor(IRedactorProvider redactors, LogRedactionOptions options)
{
    /// <summary>
    /// Replaces a value that can't be read.
    /// </summary>
    public const string Error = "[error]";

    /// <summary>
    /// Knows which types and names are sensitive.
    /// </summary>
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
            if (name != MessageTemplate.OriginalFormatKey && TryRedact(name, value, out object? redacted))
            {
                copy ??= pairs.ToArray();
                copy[index] = new KeyValuePair<string, object?>(name, redacted);
            }
        }

        return copy is null ? null : new RedactedState(copy);
    }

    /// <summary>
    /// Returns <c>false</c> when the value doesn't contain anything to redact.
    /// </summary>
    public bool TryRedact(string name, object? value, out object? redacted)
    {
        redacted = value is null ? null : Redact(name, value);
        return !ReferenceEquals(redacted, value);
    }

    /// <summary>
    /// Redacts a value that was marked with one or more classifications in a <c>[LoggerMessage]</c> method.
    /// </summary>
    public string? RedactMarked(object? value, DataClassificationSet classifications)
    {
#pragma warning disable CA1031 // Redacting must never break the application
        try
        {
            return value is null ? null : redactors.GetRedactor(classifications).Redact(ToSingleText(value));
        }
        catch (Exception)
        {
            return Error;
        }
#pragma warning restore CA1031
    }

    /// <summary>
    /// Redacts a value that is logged under the given name. Returns the same instance if there is nothing to redact.
    /// </summary>
    private object? Redact(string name, object value)
    {
#pragma warning disable CA1031 // Redacting must never break the application, for example when a type can't be loaded
        try
        {
            DataClassification? classification = inspector.ClassifyName(name);
            if (classification is null && !inspector.Inspect(value.GetType()).MayContainSensitiveData)
            {
                return value;
            }

            return Redact(value, classification, new RedactionContext { ShowMembers = name.StartsWith('@') });
        }
        catch (Exception)
        {
            return Error;
        }
#pragma warning restore CA1031
    }

    /// <summary>
    /// Redacts a value at any level. The inherited classification comes from the name, property or collection that contains
    /// it.
    /// </summary>
    private object? Redact(object? value, DataClassification? inherited, RedactionContext context)
    {
        if (value is null)
        {
            return null;
        }

        if (value is ClassifiedValue classified)
        {
            context.MarkChange();
            return Redact(classified.Value, classified.Classification, context);
        }

        if (!context.TryCountValue())
        {
            context.MarkChange();
            return "[max size]";
        }

        SensitiveType type = inspector.Inspect(value.GetType());
        DataClassification? classification = inherited ?? type.Classification;

        // The items of a marked collection are redacted one by one
        if (classification is not null && !type.HasItems)
        {
            context.MarkChange();
            return redactors.GetRedactor(classification.Value).Redact(ToSingleText(value));
        }

        return classification is null && !type.MayContainSensitiveData
            ? value
            : RedactNested(value, type, classification, context);
    }

    /// <summary>
    /// Redacts the contents of a value, and returns the value itself if nothing in it was redacted. Stops at circular
    /// references and at too many levels.
    /// </summary>
    private object RedactNested(object value, SensitiveType type, DataClassification? classification, RedactionContext context)
    {
        if (context.Parents.Exists(parent => ReferenceEquals(parent, value)))
        {
            return "[circular]";
        }

        if (context.Parents.Count > ValueContents.MaxDepth)
        {
            context.MarkChange();
            return "[max depth]";
        }

        int changes = context.Changes;
        context.Parents.Add(value);
        try
        {
            object contents = RedactContents(value, type, classification, context);
            return context.Changes == changes ? value : contents;
        }
#pragma warning disable CA1031 // A collection can fail, for example because another thread changes it
        catch (Exception)
        {
            context.MarkChange();
            return Error;
        }
#pragma warning restore CA1031
        finally
        {
            context.Parents.RemoveAt(context.Parents.Count - 1);
        }
    }

    /// <summary>
    /// Redacts the items or properties of a value.
    /// </summary>
    private object RedactContents(object value, SensitiveType type, DataClassification? classification, RedactionContext context)
    {
        return value switch
        {
            IDictionary dictionary => RedactDictionary(dictionary, classification, context),
            IEnumerable items => RedactItems(items, type, classification, context),
            ITuple tuple => RedactTuple(tuple, context),
            _ when value.GetType().IsKeyValuePair() => RedactPair(value, context),
            _ => RedactMembers(value, type, context)
        };
    }

    /// <summary>
    /// Redacts the keys and values of a dictionary, and returns them as text.
    /// </summary>
    private string RedactDictionary(IDictionary dictionary, DataClassification? classification, RedactionContext context)
    {
        IEnumerable<string> entries = context.Limit(ValueContents.ReadEntries(dictionary))
            .Select(entry => RedactEntry(entry.Key, entry.Value, classification, context));

        return $"{{ {string.Join(", ", entries)} }}";
    }

    /// <summary>
    /// Handles the items of dictionaries that don't implement <see cref="IDictionary"/>.
    /// </summary>
    private string RedactPair(object pair, RedactionContext context)
    {
        (object? key, object? value) = ValueContents.ReadPair(pair);
        return RedactEntry(key, value, classification: null, context);
    }

    /// <summary>
    /// Redacts a key and its value. The key can be a name that makes the value sensitive.
    /// </summary>
    private string RedactEntry(object? key, object? value, DataClassification? classification, RedactionContext context)
    {
        DataClassification? valueClassification = classification ?? inspector.ClassifyName(key?.ToString() ?? "");

        string? keyText = ToText(Redact(key, classification, context), context);
        string? valueText = ToText(Redact(value, valueClassification, context), context);
        return $"{keyText} = {valueText}";
    }

    /// <summary>
    /// Redacts the items one by one. Returns text for a nested collection, and the separate items for the logged value
    /// itself.
    /// </summary>
    private object RedactItems(IEnumerable items, SensitiveType type, DataClassification? classification,
        RedactionContext context)
    {
        bool isNested = context.Parents.Count > 1;
        if (type.IsLazy)
        {
            // The items can be different, or gone, when they are read again. So the original value can't be passed on.
            context.MarkChange();
            if (isNested && !context.ShowMembers)
            {
                return items.GetType().ToString();
            }
        }

        object?[] texts = context.Limit(ValueContents.ReadItems(items, type))
            .Select(object? (item) => classification is null && item?.GetType().IsKeyValuePair() == true
                ? RedactPair(item, context)
                : ToText(Redact(item, classification, context), context))
            .ToArray();

        return isNested ? $"[{string.Join(", ", texts)}]" : texts;
    }

    /// <summary>
    /// Redacts the items of a tuple. In a tuple of a name and a value, the name can make the value sensitive.
    /// </summary>
    private string RedactTuple(ITuple tuple, RedactionContext context)
    {
        string name = SensitiveTypeInspector.GetNameInTuple(tuple);

        IEnumerable<string?> items = Enumerable.Range(0, tuple.Length)
            .Select(index => Redact(tuple[index], index == 1 ? inspector.ClassifyName(name) : null, context))
            .Select(item => ToText(item, context));

        return $"({string.Join(", ", items)})";
    }

    /// <summary>
    /// Only shows the properties of an object that also shows them without Redactly, or when the log statement asks for them.
    /// Otherwise, a property that never reached the log would become visible.
    /// </summary>
    private string RedactMembers(object value, SensitiveType type, RedactionContext context)
    {
        IEnumerable<string> members = type.Members
            .Select(member => $"{member.Name} = {RedactMember(member, value, context)}")
            .ToArray();

        return type.PrintsMembers || context.ShowMembers
            ? $"{value.GetType().Name} {{ {string.Join(", ", members)} }}"
            : value.GetType().ToString();
    }

    /// <summary>
    /// Redacts the value of a property or field, or returns <see cref="Error"/> if it can't be read.
    /// </summary>
    private string? RedactMember(SensitiveMember member, object owner, RedactionContext context)
    {
        if (member.TryGetValue(owner, out object? value))
        {
            return ToText(Redact(value, member.Classification, context), context);
        }

        // The next time, the property can succeed and show a sensitive value in the text of its owner
        if (member.Classification is not null || !member.Type.IsSealed || inspector.Inspect(member.Type).MayContainSensitiveData)
        {
            context.MarkChange();
        }

        return Error;
    }

    /// <summary>
    /// Converts a redacted value to text. The items of a collection are only shown when the log statement asks for them.
    /// </summary>
    private static string? ToText(object? value, RedactionContext context) =>
        context.ShowMembers && value is ICollection items
            ? $"[{string.Join(", ", items.Cast<object?>().Take(ValueContents.MaxItems))}]"
            : Convert.ToString(value, CultureInfo.InvariantCulture);

    /// <summary>
    /// Characters and bytes are redacted together, because a redactor that keeps the first characters would keep all of them.
    /// </summary>
    private static string? ToSingleText(object value) => value switch
    {
        string text => text,
        IEnumerable<char> characters => string.Concat(characters),
        IEnumerable<byte> bytes => Convert.ToHexString(bytes.ToArray()),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)
    };
}
