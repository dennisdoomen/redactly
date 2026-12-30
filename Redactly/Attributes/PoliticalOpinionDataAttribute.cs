using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks a political opinion. See <see cref="SpecialPersonalData.PoliticalOpinion"/>.
/// </summary>
public sealed class PoliticalOpinionDataAttribute() : DataClassificationAttribute(SpecialPersonalData.PoliticalOpinion);
