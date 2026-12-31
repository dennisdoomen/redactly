using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks a date of birth. See <see cref="PersonalData.BirthDate"/>.
/// </summary>
public sealed class BirthDateDataAttribute() : DataClassificationAttribute(PersonalData.BirthDate);
