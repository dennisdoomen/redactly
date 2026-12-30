using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Marks a bank account number. See <see cref="PersonalData.BankAccount"/>.
/// </summary>
public sealed class BankAccountDataAttribute() : DataClassificationAttribute(PersonalData.BankAccount);
