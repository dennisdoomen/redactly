using System.Collections;
using Redactly.Logging;

namespace Redactly.Redaction;

/// <summary>
/// Replaces the original state of a log entry or scope that contains sensitive data.
/// </summary>
internal sealed class RedactedState(KeyValuePair<string, object?>[] items)
    : IReadOnlyList<KeyValuePair<string, object?>>
{
    /// <summary>
    /// The message, or <c>null</c> as long as nobody has asked for it.
    /// </summary>
    private string? text;

    /// <summary>
    /// Sets a message that is already formatted. By default, the message is based on the message template.
    /// </summary>
    public string Message
    {
        init => text = value;
    }

    /// <inheritdoc />
    public int Count => items.Length;

    /// <inheritdoc />
    public KeyValuePair<string, object?> this[int index] => items[index];

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() =>
        ((IEnumerable<KeyValuePair<string, object?>>)items).GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => items.GetEnumerator();

    /// <summary>
    /// Returns the message with the redacted values.
    /// </summary>
    public override string ToString() => text ??= MessageTemplate.Format(items);
}
