using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks a phone number. See <see cref="PersonalData.PhoneNumber"/>.
/// </summary>
public sealed class PhoneNumberDataAttribute() : DataClassificationAttribute(PersonalData.PhoneNumber);
