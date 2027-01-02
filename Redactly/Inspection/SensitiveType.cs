using Microsoft.Extensions.Compliance.Classification;

namespace Redactly.Inspection;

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
    /// Gets the readable properties and fields of the type.
    /// </summary>
    public required SensitiveMember[] Members { get; init; }

    /// <summary>
    /// Gets the positions in <see cref="Members"/> in the order in which a record shows them, so starting with its base type.
    /// This is <c>null</c> if the type is not a record or anonymous type, or if the order is not known.
    /// </summary>
    public required int[]? PrintOrder { get; init; }

    /// <summary>
    /// Gets a value indicating whether an instance of the type must be inspected when it is logged.
    /// </summary>
    public required bool MayContainSensitiveData { get; init; }

    /// <summary>
    /// Gets a value indicating whether <see cref="object.ToString"/> already shows all properties, like that of a record.
    /// </summary>
    public required bool PrintsMembers { get; init; }

    /// <summary>
    /// Gets a value indicating whether <see cref="object.ToString"/> returns the name of the type, because nothing overrides it.
    /// </summary>
    public required bool ShowsOnlyTypeName { get; init; }

    /// <summary>
    /// Gets a value indicating whether the type is a <see cref="KeyValuePair{TKey,TValue}"/>.
    /// </summary>
    public required bool IsPair { get; init; }

    /// <summary>
    /// Gets a value indicating whether the type is a collection of separate values, unlike a text or an array of bytes.
    /// </summary>
    public required bool HasItems { get; init; }

    /// <summary>
    /// Gets a value indicating whether reading the items can execute code of the application, such as a LINQ query.
    /// </summary>
    public required bool IsLazy { get; init; }

    /// <summary>
    /// Gets the interface that returns the names and values of a type that is more than one kind of collection.
    /// </summary>
    public required Type? PairSequence { get; init; }
}
