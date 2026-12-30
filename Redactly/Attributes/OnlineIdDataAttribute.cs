using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks an online identifier, such as a user name. See <see cref="PersonalData.OnlineId"/>.
/// </summary>
public sealed class OnlineIdDataAttribute() : DataClassificationAttribute(PersonalData.OnlineId);
