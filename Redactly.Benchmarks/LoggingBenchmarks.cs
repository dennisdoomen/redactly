using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// The benchmarks measure ordinary log statements
#pragma warning disable CA1848, CA1873

// The service provider creates the redactor
#pragma warning disable CA1812

namespace Redactly.Benchmarks;

/// <summary>
/// Compares ordinary log statements with and without Redactly, using a log provider that only formats the message.
/// </summary>
[MemoryDiagnoser]
public class LoggingBenchmarks
{
    private const string Iban = "NL99IBAN1234567890";

    private readonly Payment payment = new(Iban, "abc");
    private readonly Order order = new(new Payment(Iban, "abc"));
    private readonly Product product = new("abc", "def");
    private ServiceProvider services = null!;
    private ILogger logger = null!;

    [Params(false, true)]
    public bool Redacted { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var classification = new DataClassification("Benchmarks", "Iban");

        services = new ServiceCollection()
            .AddRedaction(x => x.SetRedactor<IbanRedactor>(classification))
            .AddLogging(builder =>
            {
                builder.SetMinimumLevel(LogLevel.Information).AddProvider(new FormattingProvider());
                if (Redacted)
                {
                    builder.RedactLogStatements(x => x.RedactPlaceholder("Iban", classification));
                }
            })
            .BuildServiceProvider();

        logger = services.GetRequiredService<ILogger<LoggingBenchmarks>>();
    }

    [GlobalCleanup]
    public void Cleanup() => services.Dispose();

    [Benchmark]
    public void DisabledLevel() => logger.LogDebug("x {First} {Second}", "abc", "def");

    [Benchmark]
    public void NoValues() => logger.LogInformation("hello");

    [Benchmark]
    public void TwoOrdinaryStrings() => logger.LogInformation("x {First} {Second}", "abc", "def");

    [Benchmark]
    public void UnmarkedObject() => logger.LogInformation("x {Product}", product);

    [Benchmark]
    public void StringRedactedByName() => logger.LogInformation("x {Iban} {Second}", Iban, "def");

    [Benchmark]
    public void MarkedObject() => logger.LogInformation("x {Payment}", payment);

    [Benchmark]
    public void NestedMarkedObject() => logger.LogInformation("x {Order}", order);

    private sealed record Payment([property: IbanData] string Iban, string Description);

    private sealed record Order(Payment Payment);

    private sealed record Product(string Name, string Description);

    private sealed class IbanDataAttribute() : DataClassificationAttribute(new DataClassification("Benchmarks", "Iban"));

    private sealed class IbanRedactor : Redactor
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

    private sealed class FormattingProvider : ILoggerProvider, ILogger
    {
        private int totalLength;

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => totalLength += formatter(state, exception).Length;

        public void Dispose()
        {
            // Nothing to dispose
        }
    }
}
