using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks trade union membership. See <see cref="SpecialPersonalData.TradeUnionMembership"/>.
/// </summary>
public sealed class TradeUnionMembershipDataAttribute() : DataClassificationAttribute(SpecialPersonalData.TradeUnionMembership);
