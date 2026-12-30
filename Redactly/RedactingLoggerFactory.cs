using Microsoft.Extensions.Logging;

namespace Redactly;

/// <summary>
/// Wraps every logger of another factory in a <see cref="RedactingLogger"/>, or in a <see cref="ReportingLogger"/> when
/// Redactly only reports.
/// </summary>
internal sealed class RedactingLoggerFactory(ILoggerFactory inner, Func<ILogger, string, ILogger> wrap) : ILoggerFactory
{
    public ILogger CreateLogger(string categoryName) => wrap(inner.CreateLogger(categoryName), categoryName);

    public void AddProvider(ILoggerProvider provider) => inner.AddProvider(provider);

    public void Dispose() => inner.Dispose();
}
