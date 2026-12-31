using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// A value that was marked as sensitive with <see cref="ClassifiedValueExtensions.AsSensitive"/>.
/// </summary>
/// <remarks>
/// The value is not public and <see cref="ToString"/> never returns it, so that it doesn't leak when Redactly is not active.
/// </remarks>
public sealed class ClassifiedValue
{
    internal ClassifiedValue(object? value, DataClassification classification)
    {
        Value = value;
        Classification = classification;
    }

    /// <summary>
    /// Gets the type of sensitive data, which determines the redactor.
    /// </summary>
    public DataClassification Classification { get; }

    internal object? Value { get; }

    /// <inheritdoc />
    public override string ToString() => "***";
}
