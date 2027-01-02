using System.Collections;

namespace Redactly.Redaction;

/// <summary>
/// The items of a collection without anything to redact, at the moment that they were checked.
/// </summary>
/// <remarks>
/// The application can add sensitive data to the original collection before a log provider reads it. That doesn't change this
/// snapshot.
/// </remarks>
internal sealed class CollectionSnapshot(object?[] items, string? text) : IEnumerable<object?>
{
    /// <inheritdoc />
    public IEnumerator<object?> GetEnumerator() => ((IEnumerable<object?>)items).GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => items.GetEnumerator();

    /// <summary>
    /// Returns the own text of the original collection.
    /// </summary>
    public override string? ToString() => text;
}
