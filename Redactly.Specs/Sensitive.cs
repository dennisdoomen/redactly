using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.Compliance.Redaction;

namespace Redactly.Specs;

public static class Sensitive
{
    public static DataClassification Iban => new("Specs", nameof(Iban));

    /// <summary>
    /// Gets a classification for which the specs don't register a redactor.
    /// </summary>
    public static DataClassification Personal => new("Specs", nameof(Personal));
}

public sealed class IbanDataAttribute() : DataClassificationAttribute(Sensitive.Iban);

public sealed class PersonalDataAttribute() : DataClassificationAttribute(Sensitive.Personal);

public sealed class IbanRedactor : Redactor
{
    public override int GetRedactedLength(ReadOnlySpan<char> input) => Math.Min(4, input.Length) + 3;

    public override int Redact(ReadOnlySpan<char> source, Span<char> destination)
    {
        int visible = Math.Min(4, source.Length);
        source[..visible].CopyTo(destination);
        "***".CopyTo(destination[visible..]);
        return visible + 3;
    }
}
