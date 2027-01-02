namespace Redactly.Redaction;

/// <summary>
/// The result of redacting a value.
/// </summary>
/// <param name="Value">The value to log.</param>
internal readonly record struct RedactionResult(object? Value)
{
    /// <summary>
    /// Gets a value indicating whether <see cref="Value"/> is another object than the original value.
    /// </summary>
    public bool IsReplaced { get; init; }

    /// <summary>
    /// Gets a value indicating whether something was redacted. If not, a replaced value looks the same as the original, but it
    /// can't change anymore.
    /// </summary>
    public bool IsRedacted { get; init; }
}
