using Microsoft.Extensions.Logging;

namespace Redactly.Logging;

/// <summary>
/// Throws when a later registration, such as <c>EnableRedaction</c> or <c>EnableEnrichment</c>, has replaced the
/// <see cref="RedactingLoggerFactory"/>. Without this check, sensitive data would be logged without any warning.
/// </summary>
internal sealed class CheckedLogger<T>(ILoggerFactory factory) : Logger<T>(factory as RedactingLoggerFactory
    ?? throw new InvalidOperationException("Call RedactLogStatements() after all other logging registrations."));
