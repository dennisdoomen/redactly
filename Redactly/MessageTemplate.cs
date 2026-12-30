using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Redactly;

/// <summary>
/// Formats a message template with redacted values, in the same way as Microsoft.Extensions.Logging.
/// </summary>
internal sealed class MessageTemplate
{
    /// <summary>
    /// The key under which Microsoft.Extensions.Logging stores the message template.
    /// </summary>
    public const string OriginalFormatKey = "{OriginalFormat}";

    private const int MaxCachedTemplates = 1024;

    private static readonly ConcurrentDictionary<string, MessageTemplate> Cache = new(StringComparer.Ordinal);

    private readonly CompositeFormat compositeFormat;
    private readonly string[] names;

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
        names = [.. placeholders];
    }

    public static string Format(KeyValuePair<string, object?>[] items)
    {
        object? template = Array.FindLast(items, item => item.Key == OriginalFormatKey).Value;

        return template is string text
            ? GetOrParse(text).FormatWith(items)
            : string.Join(", ", items.Select(item => $"{item.Key}: {ToDisplayValue(item.Value)}"));
    }

    private static void AppendPlaceholder(string placeholder, StringBuilder format, List<string> placeholders)
    {
        int alignmentOrFormat = placeholder.AsSpan().IndexOfAny(',', ':');
        string name = alignmentOrFormat < 0 ? placeholder : placeholder[..alignmentOrFormat];
        string suffix = alignmentOrFormat < 0 ? "" : placeholder[alignmentOrFormat..];

        format.Append('{').Append(placeholders.Count).Append(suffix).Append('}');
        placeholders.Add(name);
    }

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

    private static ReadOnlySpan<char> WithoutOperator(string name) => name.AsSpan().TrimStart("@$");

    private static object ToDisplayValue(object? value) => value switch
    {
        null => "(null)",
        string => value,
        IEnumerable items => string.Join(", ", items.Cast<object?>().Select(item => item ?? "(null)")),
        _ => value
    };
}
