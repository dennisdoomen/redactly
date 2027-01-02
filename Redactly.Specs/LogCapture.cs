using System.Collections;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static System.FormattableString;

namespace Redactly.Specs;

/// <summary>
/// A logging pipeline that keeps everything that reaches the log provider: messages, structured values and scopes.
/// </summary>
internal sealed class LogCapture : IDisposable
{
    private readonly ServiceProvider services;
    private readonly CapturingProvider provider = new();

    public LogCapture(Action<ILoggingBuilder>? configure = null, Action<IRedactionBuilder>? configureRedaction = null)
    {
        configure ??= builder => builder.RedactLogStatements(x => x.RedactName("Iban", Sensitive.Iban));

        services = new ServiceCollection()
            .AddRedaction(configureRedaction ?? (x => x.SetRedactor<IbanRedactor>(Sensitive.Iban)))
            .AddLogging(builder =>
            {
                builder.AddProvider(provider);
                configure(builder);
            })
            .BuildServiceProvider();
    }

    public ILogger Logger => services.GetRequiredService<ILogger<LogCapture>>();

    public string Message => provider.Messages.Should().ContainSingle().Subject;

    public IReadOnlyList<string> Messages => provider.Messages;

    /// <summary>
    /// Gets the messages of the report mode.
    /// </summary>
    public IReadOnlyList<string> Report => provider.Report;

    public IReadOnlyList<string> Scopes => provider.Scopes;

    /// <summary>
    /// Gets the scopes as the objects that reached the provider.
    /// </summary>
    public IReadOnlyList<object?> ScopeStates => provider.ScopeStates;

    /// <summary>
    /// Gets everything that reached the provider, including the structured values.
    /// </summary>
    public string AllOutput => string.Join(Environment.NewLine, provider.Output);

    public void Dispose()
    {
        services.Dispose();
        provider.Dispose();
    }

    private sealed class CapturingProvider : ILoggerProvider, ILogger, ISupportExternalScope
    {
        private IExternalScopeProvider? scopeProvider;

        public List<string> Messages { get; } = [];

        public List<string> Scopes { get; } = [];

        public List<object?> ScopeStates { get; } = [];

        public List<string> Output { get; } = [];

        public List<string> Report { get; } = [];

        public ILogger CreateLogger(string categoryName) => categoryName == "Redactly" ? new ReportLogger(Report) : this;

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => this.scopeProvider = scopeProvider;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => scopeProvider?.Push(state);

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            scopeProvider?.ForEachScope((scope, _) =>
            {
                ScopeStates.Add(scope);
                Scopes.Add(Describe(scope));
                Output.Add(Describe(scope));
            }, state: 0);

            string message = formatter(state, exception);
            Messages.Add(message);
            Output.Add($"{message} {Describe(state)} {exception?.Message}");
        }

        public void Dispose()
        {
            // Nothing to dispose
        }

        private sealed class ReportLogger(List<string> report) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) => report.Add(formatter(state, exception));
        }

        /// <summary>
        /// Uses the invariant culture, like the JSON console provider.
        /// </summary>
        private static string Describe(object? state)
        {
            string text = Invariant($"{state}");

            return state is IEnumerable<KeyValuePair<string, object?>> pairs
                ? $"{text} <{string.Join("; ", pairs.Select(pair => $"{pair.Key}={DescribeValue(pair.Value)}"))}>"
                : text;
        }

        private static string DescribeValue(object? value) => value is IEnumerable items and not string
            ? string.Join(",", items.Cast<object?>().Select(item => Invariant($"{item}")))
            : Invariant($"{value}");
    }
}
