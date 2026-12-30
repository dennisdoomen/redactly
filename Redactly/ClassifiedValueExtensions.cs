using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks individual values as sensitive.
/// </summary>
public static class ClassifiedValueExtensions
{
    /// <summary>
    /// Marks a value as sensitive, for example when the name of the placeholder doesn't say what the value is.
    /// </summary>
    /// <param name="value">The value to redact when it is logged.</param>
    /// <param name="classification">The type of sensitive data, which determines the redactor.</param>
    public static ClassifiedValue AsSensitive(this object? value, DataClassification classification) =>
        new(value, classification);
}
