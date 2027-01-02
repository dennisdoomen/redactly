using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Redactly.Logging;

/// <summary>
/// Formats a message template with redacted values, in the same way as Microsoft.Extensions.Logging.
/// </summary>
internal sealed class MessageTemplate
{
    /// <summary>
    /// The key under which Microsoft.Extensions.Logging stores the message template.
    /// </summary>
    public const string OriginalFormatKey = "{OriginalFormat}";

    /// <summary>
    /// The number of parsed templates to keep. Templates that are built at runtime would otherwise use more and more memory.
    /// </summary>
    private const int MaxCachedTemplates = 1024;

    /// <summary>
    /// The templates that are already parsed, by their original text.
    /// </summary>
    private static readonly ConcurrentDictionary<string, MessageTemplate> Cache = new(StringComparer.Ordinal);

    /// <summary>
    /// The template with numbers instead of names, such as <c>Paid {0} to {1}</c>.
    /// </summary>
    private readonly CompositeFormat compositeFormat;

    /// <summary>
    /// The names of the placeholders, in the order in which they occur in the template.
    /// </summary>
    private readonly string[] names;

    /// <summary>
    /// The format of each placeholder, such as <c>N2</c>, or <c>null</c> if it has none.
    /// </summary>
    private readonly string?[] formats;

    /// <summary>
    /// Parses a template by replacing the name of each placeholder with its position.
    /// </summary>
    private MessageTemplate(string template)
    {
        var format = new StringBuilder();
        var placeholders = new List<string>();

        int index = 0;
        while (index < template.Length)
        {
            char character = template[index];
            bool isBrace = character is '{' or '}';
            bool isEscaped = isBrace && index + 1 < template.Length && template[index + 1] == character;
            int end = character == '{' && !isEscaped ? template.IndexOf('}', index) : -1;

            if (end >= 0)
            {
                AppendPlaceholder(template[(index + 1)..end], format, placeholders);
                index = end + 1;
            }
            else
            {
                // A brace without a counterpart is escaped, so that it is shown as is
                format.Append(character, isBrace ? 2 : 1);
                index += isEscaped ? 2 : 1;
            }
        }

        compositeFormat = CompositeFormat.Parse(format.ToString());
        names = Array.ConvertAll([.. placeholders], GetName);
        formats = Array.ConvertAll([.. placeholders], FindFormat);
    }

    /// <summary>
    /// Builds the message of a log entry from its values. Without a template, this lists the names and values.
    /// </summary>
    public static string Format(KeyValuePair<string, object?>[] items)
    {
        object? template = Array.FindLast(items, item => item.Key == OriginalFormatKey).Value;

        return template is string text
            ? GetOrParse(text).FormatWith(items)
            : string.Join(", ", items.Select(item => $"{item.Key}: {ToDisplayValue(item.Value)}"));
    }

    /// <summary>
    /// Returns the format that the message template uses for one of its values, or <c>null</c> if it has none.
    /// </summary>
    public static string? FindFormat(IReadOnlyList<KeyValuePair<string, object?>> items, int index)
    {
        if (items.LastOrDefault(item => item.Key == OriginalFormatKey).Value is not string text)
        {
            return null;
        }

        MessageTemplate template = GetOrParse(text);
        string name = items[index].Key;

        int position = index < template.names.Length && template.names[index] == name
            ? index
            : Array.FindIndex(template.names, x => WithoutOperator(x).SequenceEqual(WithoutOperator(name)));

        return position < 0 ? null : template.formats[position];
    }

    /// <summary>
    /// Adds a placeholder, and keeps its alignment and format, such as <c>,10:N2</c>.
    /// </summary>
    private static void AppendPlaceholder(string placeholder, StringBuilder format, List<string> placeholders)
    {
        string suffix = placeholder[GetName(placeholder).Length..];

        format.Append('{').Append(placeholders.Count).Append(suffix).Append('}');
        placeholders.Add(placeholder);
    }

    /// <summary>
    /// Returns the part of a placeholder before the alignment and format.
    /// </summary>
    private static string GetName(string placeholder)
    {
        int alignmentOrFormat = placeholder.AsSpan().IndexOfAny(',', ':');
        return alignmentOrFormat < 0 ? placeholder : placeholder[..alignmentOrFormat];
    }

    /// <summary>
    /// Returns the part of a placeholder after the colon, or <c>null</c> if it has no format.
    /// </summary>
    private static string? FindFormat(string placeholder)
    {
        int colon = placeholder.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? null : placeholder[(colon + 1)..];
    }

    /// <summary>
    /// Parses a template the first time that it is used, and keeps the result while there is room in the cache.
    /// </summary>
    private static MessageTemplate GetOrParse(string text)
    {
        if (!Cache.TryGetValue(text, out MessageTemplate? template))
        {
            template = new MessageTemplate(text);
            if (Cache.Count < MaxCachedTemplates)
            {
                Cache.TryAdd(text, template);
            }
        }

        return template;
    }

    /// <summary>
    /// Fills in the values in the template.
    /// </summary>
    private string FormatWith(KeyValuePair<string, object?>[] items)
    {
        var arguments = new object?[names.Length];
        for (int index = 0; index < arguments.Length; index++)
        {
            arguments[index] = ToDisplayValue(FindValue(items, index));
        }

        return string.Format(CultureInfo.InvariantCulture, compositeFormat, arguments);
    }

    /// <summary>
    /// The values of ordinary log statements have the same order as the placeholders, and a name can occur more than once.
    /// Generated log methods can use another order, so those are found by name.
    /// </summary>
    private object? FindValue(KeyValuePair<string, object?>[] items, int index)
    {
        string name = names[index];
        if (index < items.Length && items[index].Key == name)
        {
            return items[index].Value;
        }

        return Array.Find(items, item => WithoutOperator(item.Key).SequenceEqual(WithoutOperator(name))).Value;
    }

    /// <summary>
    /// Removes the <c>@</c> or <c>$</c> at the start of a name, because generated log methods leave it out.
    /// </summary>
    private static ReadOnlySpan<char> WithoutOperator(string name) => name.AsSpan().TrimStart("@$");

    /// <summary>
    /// Shows missing values and collections in the same way as Microsoft.Extensions.Logging does.
    /// </summary>
    private static object ToDisplayValue(object? value) => value switch
    {
        null => "(null)",
        string => value,
        IEnumerable items => string.Join(", ", items.Cast<object?>()
            .Select(item => item is null ? "(null)" : Convert.ToString(item, CultureInfo.InvariantCulture))),
        _ => value
    };
}
