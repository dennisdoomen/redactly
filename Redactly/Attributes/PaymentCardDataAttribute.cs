using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks the data of a payment card. See <see cref="PersonalData.PaymentCard"/>.
/// </summary>
public sealed class PaymentCardDataAttribute() : DataClassificationAttribute(PersonalData.PaymentCard);
