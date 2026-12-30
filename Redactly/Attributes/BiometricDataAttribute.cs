using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks biometric data that identifies a person. See <see cref="SpecialPersonalData.Biometric"/>.
/// </summary>
public sealed class BiometricDataAttribute() : DataClassificationAttribute(SpecialPersonalData.Biometric);
