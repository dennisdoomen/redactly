using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks data about health. See <see cref="SpecialPersonalData.Health"/>.
/// </summary>
public sealed class HealthDataAttribute() : DataClassificationAttribute(SpecialPersonalData.Health);
