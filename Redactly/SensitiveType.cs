using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// What is known about the sensitive data in a type.
/// </summary>
internal sealed class SensitiveType
{
    /// <summary>
    /// Gets the classification of the type itself, if it is marked.
    /// </summary>
    public required DataClassification? Classification { get; init; }

    /// <summary>
    /// Gets the readable properties of the type.
    /// </summary>
    public required SensitiveProperty[] Properties { get; init; }

    /// <summary>
    /// Gets a value indicating whether an instance of the type must be inspected when it is logged.
    /// </summary>
    public required bool MayContainSensitiveData { get; init; }
}
