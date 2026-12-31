using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks racial or ethnic origin. See <see cref="SpecialPersonalData.EthnicOrigin"/>.
/// </summary>
public sealed class EthnicOriginDataAttribute() : DataClassificationAttribute(SpecialPersonalData.EthnicOrigin);
