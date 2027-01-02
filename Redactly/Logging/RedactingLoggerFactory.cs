using Microsoft.Extensions.Logging;
using Redactly.Redaction;
using Redactly.Reporting;

namespace Redactly.Logging;

/// <summary>
/// Wraps every logger of another factory in a <see cref="RedactingLogger"/>, or in a <see cref="ReportingLogger"/> when
/// Redactly only reports.
/// </summary>
internal sealed class RedactingLoggerFactory(ILoggerFactory inner, Func<ILogger, string, ILogger> wrap) : ILoggerFactory
{
    /// <summary>
    /// Gets a value indicating whether the other factory must be disposed together with this one.
    /// </summary>
    public required bool OwnsInner { get; init; }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => wrap(inner.CreateLogger(categoryName), categoryName);

    /// <inheritdoc />
    public void AddProvider(ILoggerProvider provider) => inner.AddProvider(provider);

    /// <inheritdoc />
    public void Dispose()
    {
        if (OwnsInner)
        {
            inner.Dispose();
        }
    }
}
