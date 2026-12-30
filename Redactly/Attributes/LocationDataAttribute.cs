using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks a location. See <see cref="PersonalData.Location"/>.
/// </summary>
public sealed class LocationDataAttribute() : DataClassificationAttribute(PersonalData.Location);
