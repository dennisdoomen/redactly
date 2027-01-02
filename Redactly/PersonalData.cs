using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Common categories of personal data, based on the General Data Protection Regulation (GDPR) of the European Union.
/// </summary>
/// <remarks>
/// The GDPR has no fixed list of personal data. Any information about an identifiable person counts, so these categories
/// are a starting point and don't make an application compliant.
/// </remarks>
public static class PersonalData
{
    /// <summary>
    /// The name of the group that all classifications in this class belong to.
    /// </summary>
    private const string Taxonomy = "Redactly.PersonalData";

    /// <summary>
    /// Gets the category for the name of a person.
    /// </summary>
    public static DataClassification Name { get; } = new(Taxonomy, nameof(Name));

    /// <summary>
    /// Gets the category for email addresses.
    /// </summary>
    public static DataClassification Email { get; } = new(Taxonomy, nameof(Email));

    /// <summary>
    /// Gets the category for phone numbers.
    /// </summary>
    public static DataClassification PhoneNumber { get; } = new(Taxonomy, nameof(PhoneNumber));

    /// <summary>
    /// Gets the category for postal addresses.
    /// </summary>
    public static DataClassification Address { get; } = new(Taxonomy, nameof(Address));

    /// <summary>
    /// Gets the category for dates of birth.
    /// </summary>
    public static DataClassification BirthDate { get; } = new(Taxonomy, nameof(BirthDate));

    /// <summary>
    /// Gets the category for national identification numbers, passport numbers and driving licence numbers.
    /// </summary>
    public static DataClassification NationalId { get; } = new(Taxonomy, nameof(NationalId));

    /// <summary>
    /// Gets the category for bank account numbers, such as an IBAN.
    /// </summary>
    public static DataClassification BankAccount { get; } = new(Taxonomy, nameof(BankAccount));

    /// <summary>
    /// Gets the category for the details of a credit card or debit card.
    /// </summary>
    public static DataClassification PaymentCard { get; } = new(Taxonomy, nameof(PaymentCard));

    /// <summary>
    /// Gets the category for IP addresses.
    /// </summary>
    public static DataClassification IpAddress { get; } = new(Taxonomy, nameof(IpAddress));

    /// <summary>
    /// Gets the category for online identifiers, such as a user name, a cookie ID or a device ID.
    /// </summary>
    public static DataClassification OnlineId { get; } = new(Taxonomy, nameof(OnlineId));

    /// <summary>
    /// Gets the category for the location of a person.
    /// </summary>
    public static DataClassification Location { get; } = new(Taxonomy, nameof(Location));
}
