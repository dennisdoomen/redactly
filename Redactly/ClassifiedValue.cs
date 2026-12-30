using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// A value that was marked as sensitive with <see cref="ClassifiedValueExtensions.AsSensitive"/>.
/// </summary>
/// <remarks>
/// <see cref="ToString"/> never returns the value, so that it doesn't leak when Redactly is not active.
/// </remarks>
public sealed record ClassifiedValue(object? Value, DataClassification Classification)
{
    /// <inheritdoc />
    public override string ToString() => "***";
}
