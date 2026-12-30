using System.Collections;

namespace Redactly;

/// <summary>
/// Replaces the original state of a log entry or scope that contains sensitive data.
/// </summary>
internal sealed class RedactedState(KeyValuePair<string, object?>[] items) : IReadOnlyList<KeyValuePair<string, object?>>
{
    private string? text;

    public int Count => items.Length;

    public KeyValuePair<string, object?> this[int index] => items[index];

    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() =>
        ((IEnumerable<KeyValuePair<string, object?>>)items).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => items.GetEnumerator();

    public override string ToString() => text ??= MessageTemplate.Format(items);
}
