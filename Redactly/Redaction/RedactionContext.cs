using Redactly.Inspection;

namespace Redactly.Redaction;

/// <summary>
/// Keeps track of the progress while a single logged value is redacted.
/// </summary>
internal sealed class RedactionContext
{
    /// <summary>
    /// The number of values that were read so far, including the nested ones.
    /// </summary>
    private int valueCount;

    /// <summary>
    /// Gets a value indicating whether to show the properties of all objects, because the placeholder starts with <c>@</c>.
    /// </summary>
    public required bool ShowMembers { get; init; }

    /// <summary>
    /// Gets a value indicating whether the result is ignored, and only <see cref="Changes"/> matters.
    /// </summary>
    public bool OnlyChecks { get; init; }

    /// <summary>
    /// Gets the objects that contain the current value.
    /// </summary>
    public List<object> Parents { get; } = [];

    /// <summary>
    /// Gets the number of values that were redacted, or that were not read completely.
    /// </summary>
    public int Changes { get; private set; }

    /// <summary>
    /// Registers that the result differs from the original value, so that the original is not logged.
    /// </summary>
    public void MarkChange() => Changes++;

    /// <summary>
    /// Returns <c>false</c> when the logged value contains too many values.
    /// </summary>
    public bool TryCountValue() => ++valueCount <= ValueContents.MaxValues;

    /// <summary>
    /// Returns the first items. It is unknown whether the other items contain sensitive data, so skipping them is a change.
    /// </summary>
    public IEnumerable<T> Limit<T>(IEnumerable<T> items)
    {
        int count = 0;
        foreach (T item in items)
        {
            if (count++ == ValueContents.MaxItems)
            {
                MarkChange();
                yield break;
            }

            yield return item;
        }
    }
}
