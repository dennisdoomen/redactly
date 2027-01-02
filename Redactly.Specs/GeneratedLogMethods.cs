using Microsoft.Extensions.Logging;

namespace Redactly.Specs;

internal static partial class GeneratedLogMethods
{
    public static readonly Action<ILogger, string, Exception?> Defined =
        LoggerMessage.Define<string>(LogLevel.Information, new EventId(1), "Defined {Iban}");

    [LoggerMessage(LogLevel.Information, "First {Iban} then {Plain}")]
    public static partial void OtherParameterOrder(ILogger logger, string plain, string iban);

    [LoggerMessage(LogLevel.Information, "Marked {Number}")]
    public static partial void MarkedParameter(ILogger logger, [IbanData] string number);

    [LoggerMessage(LogLevel.Information, "Mixed {Number} {Iban}")]
    public static partial void MarkedAndByName(ILogger logger, [IbanData] string number, string iban);

#pragma warning disable LOGGEN036 // The specs use this for values of any type
    [LoggerMessage(LogLevel.Information, "Any {Value}")]
    public static partial void AnyValue(ILogger logger, object value);

    [LoggerMessage(LogLevel.Information, "Price {Value:short}")]
    public static partial void ValueWithFormat(ILogger logger, IFormattable value);
#pragma warning restore LOGGEN036
}
