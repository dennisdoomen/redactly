namespace Redactly.Redaction;

/// <summary>
/// The text of a value, together with the text in the format that the message template asks for, such as <c>{Price:N2}</c>.
/// </summary>
/// <remarks>
/// Both texts are already checked. The original value is not used any more, because the application can still change it.
/// </remarks>
internal sealed class FormattedText(string text, string formatted) : IFormattable
{
    /// <summary>
    /// Returns the text without a format.
    /// </summary>
    public override string ToString() => text;

    /// <inheritdoc />
    public string ToString(string? format, IFormatProvider? formatProvider) => string.IsNullOrEmpty(format) ? text : formatted;
}
