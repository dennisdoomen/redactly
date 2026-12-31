using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks an email address. See <see cref="PersonalData.Email"/>.
/// </summary>
public sealed class EmailDataAttribute() : DataClassificationAttribute(PersonalData.Email);
