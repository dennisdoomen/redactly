using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks genetic data. See <see cref="SpecialPersonalData.Genetic"/>.
/// </summary>
public sealed class GeneticDataAttribute() : DataClassificationAttribute(SpecialPersonalData.Genetic);
