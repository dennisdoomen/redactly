using System.Collections;

namespace Redactly.Redaction;

/// <summary>
/// Redacts the values of a scope that the application can still change, such as a dictionary, or a read-only view of one.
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
internal sealed class RedactedScope(IEnumerable source, ValueRedactor redactor)
    : IReadOnlyCollection<KeyValuePair<string, object?>>
{
    /// <inheritdoc />
    public int Count => ReadPairs().Length;

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
    {
        KeyValuePair<string, object?>[] pairs = ReadPairs();
        IEnumerable<KeyValuePair<string, object?>> redacted = redactor.TryRedact(pairs) ?? pairs.AsEnumerable();

        return redacted.GetEnumerator();
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>
    /// Returns the redacted values as text, or the own text of the scope if there is nothing to redact.
    /// </summary>
    public override string? ToString() => redactor.TryRedact(ReadPairs()) is { IsRedacted: true } redacted
        ? redacted.ToString()
        : source.ToString();

    /// <summary>
    /// Copies the current names and values.
    /// </summary>
    private KeyValuePair<string, object?>[] ReadPairs() => StatePairs.Copy(source) ?? [];
}
