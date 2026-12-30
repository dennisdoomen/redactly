using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks a national identification number, such as a passport number. See <see cref="PersonalData.NationalId"/>.
/// </summary>
public sealed class NationalIdDataAttribute() : DataClassificationAttribute(PersonalData.NationalId);
