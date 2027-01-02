using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// The special categories of personal data in article 9 of the General Data Protection Regulation (GDPR), which need extra
/// protection.
/// </summary>
public static class SpecialPersonalData
{
    /// <summary>
    /// The name of the group that all classifications in this class belong to.
    /// </summary>
    private const string Taxonomy = "Redactly.SpecialPersonalData";

    /// <summary>
    /// Gets the category for racial or ethnic origin.
    /// </summary>
    public static DataClassification EthnicOrigin { get; } = new(Taxonomy, nameof(EthnicOrigin));

    /// <summary>
    /// Gets the category for political opinions.
    /// </summary>
    public static DataClassification PoliticalOpinion { get; } = new(Taxonomy, nameof(PoliticalOpinion));

    /// <summary>
    /// Gets the category for religious or philosophical beliefs.
    /// </summary>
    public static DataClassification Belief { get; } = new(Taxonomy, nameof(Belief));

    /// <summary>
    /// Gets the category for trade union membership.
    /// </summary>
    public static DataClassification TradeUnionMembership { get; } = new(Taxonomy, nameof(TradeUnionMembership));

    /// <summary>
    /// Gets the category for genetic data.
    /// </summary>
    public static DataClassification Genetic { get; } = new(Taxonomy, nameof(Genetic));

    /// <summary>
    /// Gets the category for biometric data that identifies a person.
    /// </summary>
    public static DataClassification Biometric { get; } = new(Taxonomy, nameof(Biometric));

    /// <summary>
    /// Gets the category for data about health.
    /// </summary>
    public static DataClassification Health { get; } = new(Taxonomy, nameof(Health));

    /// <summary>
    /// Gets the category for data about sex life or sexual orientation.
    /// </summary>
    public static DataClassification SexualOrientation { get; } = new(Taxonomy, nameof(SexualOrientation));
}
