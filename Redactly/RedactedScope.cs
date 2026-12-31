using System.Collections;

namespace Redactly;

/// <summary>
/// Redacts the values of a scope that the application can still change, such as a dictionary.
/// </summary>
/// <remarks>
/// <para>
/// A scope adds its values, such as an order number, to every log entry that is written until the scope ends. The logging
/// library keeps the object that was passed to <c>BeginScope</c>, and reads it again for each of those entries.
/// </para>
/// <para>
/// The application can add values to that object after the scope has started. A redacted copy from the start would miss those
/// values, and the original object would show them without redaction. So this keeps the original, and redacts it each time that
/// it is read.
/// </para>
/// </remarks>
internal sealed class RedactedScope(ICollection<KeyValuePair<string, object?>> source, ValueRedactor redactor)
    : IReadOnlyCollection<KeyValuePair<string, object?>>
{
    public int Count => source.Count;

    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
    {
        KeyValuePair<string, object?>[] items = source.ToArray();
        IEnumerable<KeyValuePair<string, object?>> redacted = redactor.TryRedact(items) ?? items.AsEnumerable();

        return redacted.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public override string? ToString() => redactor.TryRedact(source.ToArray()) is { } redacted
        ? redacted.ToString()
        : source.ToString();
}
