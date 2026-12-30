using Microsoft.Extensions.Logging;

namespace Redactly;

/// <summary>
/// Wraps every logger of another factory in a <see cref="RedactingLogger"/>.
/// </summary>
internal sealed class RedactingLoggerFactory(ILoggerFactory inner, ValueRedactor redactor) : ILoggerFactory
{
    public ILogger CreateLogger(string categoryName) => new RedactingLogger(inner.CreateLogger(categoryName), redactor);

    public void AddProvider(ILoggerProvider provider) => inner.AddProvider(provider);

    public void Dispose() => inner.Dispose();
}
