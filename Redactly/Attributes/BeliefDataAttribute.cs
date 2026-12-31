using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks a religious or philosophical belief. See <see cref="SpecialPersonalData.Belief"/>.
/// </summary>
public sealed class BeliefDataAttribute() : DataClassificationAttribute(SpecialPersonalData.Belief);
