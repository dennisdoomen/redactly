using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks an IP address. See <see cref="PersonalData.IpAddress"/>.
/// </summary>
public sealed class IpAddressDataAttribute() : DataClassificationAttribute(PersonalData.IpAddress);
