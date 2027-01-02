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
/// A value without anything to redact is logged with the same text as without Redactly.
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
    /// <param name="pairs">
    /// The names and values. They must not change while this method runs, so pass on a copy if that is possible.
    /// </param>
    public RedactedState? TryRedact(IReadOnlyList<KeyValuePair<string, object?>> pairs)
    {
        KeyValuePair<string, object?>[]? copy = null;
        bool isRedacted = false;

        for (int index = 0; index < pairs.Count; index++)
        {
            string name = pairs[index].Key;
            RedactionResult result = name == MessageTemplate.OriginalFormatKey ? default : RedactWithFormat(pairs, index);
            if (result.IsReplaced)
            {
                copy ??= pairs.ToArray();
                copy[index] = new KeyValuePair<string, object?>(name, result.Value);
                isRedacted |= result.IsRedacted;
            }
        }

        return copy is null ? null : new RedactedState(copy) { IsRedacted = isRedacted };
    }

    /// <summary>
    /// Redacts one of the values. If there is nothing to redact, this keeps the format that the message template asks for.
    /// </summary>
    public RedactionResult RedactWithFormat(IReadOnlyList<KeyValuePair<string, object?>> pairs, int index)
    {
        (string name, object? value) = pairs[index];
        RedactionResult result = Redact(name, value);

        if (result is not { IsReplaced: true, IsRedacted: false }
            || value is IEnumerable or not IFormattable
            || MessageTemplate.FindFormat(pairs, index) is not { } format)
        {
            return result;
        }

        string formatted = ((IFormattable)value).ToString(format, CultureInfo.InvariantCulture);

        // The formatted text can contain any property, so the value is checked again
        RedactionResult check = Redact(name, value);
        return check.IsRedacted ? check : check with { Value = new FormattedText($"{check.Value}", formatted) };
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
    /// Redacts a value that is logged under the given name.
    /// </summary>
    /// <remarks>
    /// A value that can't contain sensitive data is returned as is. Any other value is replaced, even if there is nothing to
    /// redact, because the application can still add sensitive data to it before a log provider reads it.
    /// </remarks>
    public RedactionResult Redact(string name, object? value)
    {
        if (value is null)
        {
            return default;
        }

#pragma warning disable CA1031 // Redacting must never break the application, for example when a type can't be loaded
        try
        {
            DataClassification? classification = inspector.ClassifyName(name);
            if (classification is null && !inspector.Inspect(value.GetType()).MayContainSensitiveData)
            {
                return new RedactionResult(value);
            }

            var context = new RedactionContext { ShowMembers = name.StartsWith('@') };
            object? redacted = Redact(value, classification, context);
            return new RedactionResult(redacted) { IsReplaced = true, IsRedacted = context.Changes > 0 };
        }
        catch (Exception)
        {
            return new RedactionResult(Error) { IsReplaced = true, IsRedacted = true };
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
    /// Redacts the contents of a value. Stops at circular references and at too many levels.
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

        context.Parents.Add(value);
        try
        {
            return RedactContents(value, type, classification, context);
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
    /// Redacts the items or properties of a value, and returns them as text. Without anything to redact, this is the same text
    /// as that of the value itself.
    /// </summary>
    private object RedactContents(object value, SensitiveType type, DataClassification? classification, RedactionContext context)
    {
        int changes = context.Changes;
        if (type.IsLazy)
        {
            // The items can be different, or gone, when they are read again. So the original value can't be passed on.
            context.MarkChange();
            if (context.Parents.Count > 1 && !context.ShowMembers)
            {
                return value.GetType().ToString();
            }
        }

        object?[] contents = ReadContents(value, type, classification, context);
        if (context.Changes > changes)
        {
            return ValueText.FormatRedacted(value, type, contents, context);
        }

        return context.OnlyChecks ? value : ValueText.FormatUnchanged(value, type, contents) ?? KeepOwnText(value, type, context);
    }

    /// <summary>
    /// Returns the redacted items or properties of a value, in the order in which they are shown.
    /// </summary>
    private object?[] ReadContents(object value, SensitiveType type, DataClassification? classification, RedactionContext context)
    {
        return value switch
        {
            IDictionary dictionary => context.Limit(ValueContents.ReadEntries(dictionary))
                .Select(object? (entry) => RedactEntry(entry.Key, entry.Value, classification, context))
                .ToArray(),
            IEnumerable items => context.Limit(ValueContents.ReadItems(items, type))
                .Select(item => RedactItem(item, classification, context))
                .ToArray(),
            ITuple tuple => RedactTuple(tuple, context),
            _ when type.IsPair => [RedactPair(value, context)],
            _ => Array.ConvertAll(type.Members, member => RedactMember(member, value, context))
        };
    }

    /// <summary>
    /// Redacts an item of a collection. The items of dictionaries that don't implement <see cref="IDictionary"/> are pairs.
    /// </summary>
    private object? RedactItem(object? item, DataClassification? classification, RedactionContext context) =>
        classification is null && item?.GetType().IsKeyValuePair() == true
            ? RedactPair(item, context)
            : Redact(item, classification, context);

    /// <summary>
    /// Redacts the key and value of a pair.
    /// </summary>
    private KeyValuePair<object?, object?> RedactPair(object pair, RedactionContext context)
    {
        (object? key, object? value) = ValueContents.ReadPair(pair);
        return RedactEntry(key, value, classification: null, context);
    }

    /// <summary>
    /// Redacts a key and its value. The key can be a name that makes the value sensitive.
    /// </summary>
    private KeyValuePair<object?, object?> RedactEntry(object? key, object? value, DataClassification? classification,
        RedactionContext context)
    {
        DataClassification? valueClassification = classification ?? inspector.ClassifyName(key?.ToString() ?? "");

        return KeyValuePair.Create(Redact(key, classification, context), Redact(value, valueClassification, context));
    }

    /// <summary>
    /// Redacts the items of a tuple. In a tuple of a name and a value, the name can make the value sensitive.
    /// </summary>
    private object?[] RedactTuple(ITuple tuple, RedactionContext context)
    {
        string name = SensitiveTypeInspector.GetNameInTuple(tuple);

        return Enumerable.Range(0, tuple.Length)
            .Select(index => Redact(tuple[index], index == 1 ? inspector.ClassifyName(name) : null, context))
            .ToArray();
    }

    /// <summary>
    /// Redacts the value of a property or field, or returns <see cref="Error"/> if it can't be read.
    /// </summary>
    private object? RedactMember(SensitiveMember member, object owner, RedactionContext context)
    {
        if (member.TryGetValue(owner, out object? value))
        {
            return Redact(value, member.Classification, context);
        }

        // The next time, the property can succeed and show a sensitive value in the text of its owner
        if (member.Classification is not null || !member.Type.IsSealed || inspector.Inspect(member.Type).MayContainSensitiveData)
        {
            context.MarkChange();
        }

        return Error;
    }

    /// <summary>
    /// Returns the text that the value has now, for values with a text that was written by hand.
    /// </summary>
    /// <remarks>
    /// That text can contain any property, so the value is checked again. If it was changed in the meantime, only the name of
    /// its type is logged.
    /// </remarks>
    private object KeepOwnText(object value, SensitiveType type, RedactionContext context)
    {
        // A record or dictionary uses the current culture for its values, unlike the logging library
        bool isPartOfText = context.Parents.Count > 1 && context.Parents[^2] is IDictionary or not IEnumerable;
        string? text = isPartOfText ? value.ToString() : Convert.ToString(value, CultureInfo.InvariantCulture);
        object?[]? items = value is IEnumerable sequence
            ? sequence.Cast<object?>().Take(ValueContents.MaxItems).Select(object? (item) => item?.ToString()).ToArray()
            : null;

        var check = new RedactionContext { ShowMembers = context.ShowMembers, OnlyChecks = true };
        RedactNested(value, type, classification: null, check);
        if (check.Changes > 0)
        {
            context.MarkChange();
            return value.GetType().ToString();
        }

        return items is null ? text ?? "" : new CollectionSnapshot(items, text);
    }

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
