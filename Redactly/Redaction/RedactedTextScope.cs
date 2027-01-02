using System.Collections;

namespace Redactly.Redaction;

/// <summary>
/// Does the same as <see cref="RedactedScope"/> for a scope with only texts. It stays a collection of texts, so that logging
/// libraries treat it in the same way as the original.
/// </summary>
internal sealed class RedactedTextScope(IEnumerable<KeyValuePair<string, string?>> source, ValueRedactor redactor)
    : IReadOnlyCollection<KeyValuePair<string, string?>>
{
    /// <summary>
    /// Redacts the values each time that they are read.
    /// </summary>
    private readonly RedactedScope scope = new(source, redactor);

    /// <inheritdoc />
    public int Count => scope.Count;

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, string?>> GetEnumerator() => scope
        .Select(pair => KeyValuePair.Create(pair.Key, pair.Value?.ToString()))
        .GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc />
    public override string? ToString() => scope.ToString();
}
