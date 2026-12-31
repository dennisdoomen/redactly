using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks a postal address. See <see cref="PersonalData.Address"/>.
/// </summary>
public sealed class AddressDataAttribute() : DataClassificationAttribute(PersonalData.Address);
