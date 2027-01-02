using Microsoft.Extensions.Logging;

namespace Redactly.Redaction;

/// <summary>
/// Reads the names and values in the state of a log entry or scope.
/// </summary>
internal static class StatePairs
{
    /// <summary>
    /// Returns the names and values, or <c>null</c> if the state is another kind of object.
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, object?>>? Read(object state) =>
        IsFixed(state) && state is IReadOnlyList<KeyValuePair<string, object?>> list ? list : Copy(state);

    /// <summary>
    /// Returns <c>true</c> for the states that Microsoft.Extensions.Logging creates for a message template. Their names and
    /// values never change, and their message only depends on those.
    /// </summary>
    public static bool IsFixed(object state) => state.GetType().Assembly == typeof(ILogger).Assembly;

    /// <summary>
    /// Copies the names and values, so that the redacted values are the ones that were checked. Returns <c>null</c> if the
    /// state is another kind of object.
    /// </summary>
    public static KeyValuePair<string, object?>[]? Copy(object state) => state switch
    {
        // This doesn't use the size of the collection, because that can change while the items are copied
        IEnumerable<KeyValuePair<string, object?>> pairs => pairs.Select(pair => pair).ToArray(),
        IEnumerable<KeyValuePair<string, string?>> pairs => pairs
            .Select(pair => KeyValuePair.Create<string, object?>(pair.Key, pair.Value))
            .ToArray(),
        _ => null
    };
}
