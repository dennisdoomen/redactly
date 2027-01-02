using Microsoft.Extensions.Logging;
using Redactly.Redaction;

namespace Redactly.Reporting;

/// <summary>
/// Passes everything on unchanged, and reports what <see cref="RedactingLogger"/> would redact.
/// </summary>
internal sealed class ReportingLogger(ILogger inner, string category, RedactionReporter reporter) : ILogger
{
    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        inner.Log(logLevel, eventId, state, exception, formatter);

        if (!inner.IsEnabled(logLevel))
        {
            return;
        }

        if (state is LoggerMessageState generatedState)
        {
            // The parameters with an attribute are already hidden by Microsoft's generated code
            reporter.Report(category, generatedState.TagArray[..generatedState.TagsCount]);
        }
        else
        {
            reporter.ReportState(category, state);
        }
    }

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        reporter.ReportState(category, state);

        return inner.BeginScope(state);
    }
}
