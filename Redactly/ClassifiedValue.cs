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
    /// <summary>
    /// Marks a value as sensitive. Applications use <see cref="ClassifiedValueExtensions.AsSensitive"/> for this.
    /// </summary>
    internal ClassifiedValue(object? value, DataClassification classification)
    {
        Value = value;
        Classification = classification;
    }

    /// <summary>
    /// Gets the type of sensitive data, which determines the redactor.
    /// </summary>
    public DataClassification Classification { get; }

    /// <summary>
    /// Gets the original value, without any redaction.
    /// </summary>
    internal object? Value { get; }

    /// <inheritdoc />
    public override string ToString() => "***";
}
