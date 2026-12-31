using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks the name of a person. See <see cref="PersonalData.Name"/>.
/// </summary>
public sealed class NameDataAttribute() : DataClassificationAttribute(PersonalData.Name);
