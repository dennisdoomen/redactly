using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks data about sex life or sexual orientation. See <see cref="SpecialPersonalData.SexualOrientation"/>.
/// </summary>
public sealed class SexualOrientationDataAttribute() : DataClassificationAttribute(SpecialPersonalData.SexualOrientation);
