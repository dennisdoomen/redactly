using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using Redactly.Inspection;

namespace Redactly.Redaction;

/// <summary>
/// Builds the text of a value from its contents, after those were checked and redacted.
/// </summary>
/// <remarks>
/// This never reads the original value again, because the application can change it after the check.
/// </remarks>
internal static class ValueText
{
    /// <summary>
    /// Describes a value with redacted contents.
    /// </summary>
    public static object FormatRedacted(object value, SensitiveType type, object?[] contents, RedactionContext context)
    {
        string?[] texts = Array.ConvertAll(contents, item => ToText(item, context));

        return value switch
        {
            IDictionary => $"{{ {string.Join(", ", texts)} }}",
            IEnumerable => context.Parents.Count > 1 ? $"[{string.Join(", ", texts)}]" : texts,
            ITuple => $"({string.Join(", ", texts)})",
            _ when type.IsPair => texts[0]!,
            _ => FormatMembers(value, type, texts, context)
        };
    }

    /// <summary>
    /// Only shows the properties of an object that also shows them without Redactly, or when the log statement asks for them.
    /// Otherwise, a property that never reached the log would become visible.
    /// </summary>
    private static string FormatMembers(object value, SensitiveType type, string?[] texts, RedactionContext context)
    {
        if (!type.PrintsMembers && !context.ShowMembers)
        {
            return value.GetType().ToString();
        }

        var members = new string[texts.Length];
        for (int index = 0; index < members.Length; index++)
        {
            members[index] = $"{type.Members[index].Name} = {texts[index]}";
        }

        return $"{value.GetType().Name} {{ {string.Join(", ", members)} }}";
    }

    /// <summary>
    /// Describes a value without anything to redact, in the same way as the value itself does. Returns <c>null</c> if that is
    /// not possible, for example because the value has a text that was written by hand.
    /// </summary>
    public static object? FormatUnchanged(object value, SensitiveType type, object?[] contents) => value switch
    {
        IFormattable => null,
        IDictionary when !value.GetType().IsGenericType => null,
        IEnumerable => type is { ShowsOnlyTypeName: true, PairSequence: null }
            ? new CollectionSnapshot(contents, value.GetType().ToString())
            : null,
        ITuple when value.GetType().Namespace == nameof(System) => $"({string.Join(", ", contents)})",
        _ when type.IsPair => contents[0]!.ToString(),
        _ when type.PrintOrder is { } order => FormatUnchangedMembers(value.GetType(), type.Members, order, contents),
        _ when type.ShowsOnlyTypeName => value.GetType().ToString(),
        _ => null
    };

    /// <summary>
    /// Describes a record or anonymous type. A record shows the properties of its base type first, and an anonymous type
    /// doesn't show its name.
    /// </summary>
    private static string FormatUnchangedMembers(Type type, SensitiveMember[] members, int[] order, object?[] contents)
    {
        string name = type.Name.StartsWith('<') ? "" : $"{type.Name.Split('`')[0]} ";

        string[] texts = Array.ConvertAll(order, index => $"{members[index].Name} = {contents[index]}");

        return $"{name}{{ {string.Join(", ", texts)} }}";
    }

    /// <summary>
    /// Converts a redacted value to text. The items of a collection are only shown when the log statement asks for them.
    /// </summary>
    private static string? ToText(object? value, RedactionContext context) => value switch
    {
        KeyValuePair<object?, object?> pair => $"{ToText(pair.Key, context)} = {ToText(pair.Value, context)}",
        ICollection or CollectionSnapshot when context.ShowMembers =>
            $"[{string.Join(", ", ((IEnumerable)value).Cast<object?>().Take(ValueContents.MaxItems))}]",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)
    };
}
