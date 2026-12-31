using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// The specs verify ordinary log statements
#pragma warning disable CA1848, CA1873, CA2254, CA1812

namespace Redactly.Specs;

public class LoggerFactorySpecs
{
    private const string Iban = "NL99IBAN1234567890";

    [Fact]
    public void A_factory_of_another_logging_library_stays_in_use()
    {
        // Arrange
        using var factory = new CustomFactory();
        using ServiceProvider services = CreateServices(x => x.AddSingleton<ILoggerFactory>(_ => factory));

        // Act
        services.GetRequiredService<ILogger<LoggerFactorySpecs>>().LogInformation("Invalid {Iban}", Iban);

        // Assert
        factory.Messages.Should().Equal("Invalid NL99***");
    }

    [Fact]
    public void A_marked_parameter_is_also_redacted_for_a_factory_of_another_logging_library()
    {
        // Arrange
        using var factory = new CustomFactory();
        using ServiceProvider services = CreateServices(x => x.AddSingleton<ILoggerFactory>(factory));

        // Act
        GeneratedLogMethods.MarkedAndByName(services.GetRequiredService<ILogger<LoggerFactorySpecs>>(), Iban, Iban);

        // Assert
        factory.Messages.Should().Equal("Mixed NL99*** NL99***");
        factory.Values.Should().Contain("Number=NL99***").And.Contain("Iban=NL99***").And.NotContain(Iban);
    }

    [Fact]
    public void A_failing_redactor_for_a_marked_parameter_does_not_break_the_application()
    {
        // Arrange
        using var factory = new CustomFactory();
        using ServiceProvider services = CreateServices(x => x
            .AddSingleton<ILoggerFactory>(factory)
            .AddRedaction(redaction => redaction.SetRedactor<ValueRedactionSpecs.FailingRedactor>(Sensitive.Iban)));

        // Act
        GeneratedLogMethods.MarkedParameter(services.GetRequiredService<ILogger<LoggerFactorySpecs>>(), Iban);

        // Assert
        factory.Messages.Should().Equal("Marked [error]");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_factory_that_the_application_created_is_not_disposed(bool reportOnly)
    {
        // Arrange
        using var factory = new CustomFactory();
        ServiceProvider services = CreateServices(x => x.AddSingleton<ILoggerFactory>(factory), reportOnly);
        services.GetRequiredService<ILoggerFactory>();

        // Act
        services.Dispose();

        // Assert
        factory.IsDisposed.Should().BeFalse();
    }

    [Fact]
    public void A_factory_that_the_container_created_is_disposed()
    {
        // Arrange
        using var factory = new CustomFactory();
        ServiceProvider services = CreateServices(x => x.AddSingleton<ILoggerFactory>(_ => factory));
        services.GetRequiredService<ILoggerFactory>();

        // Act
        services.Dispose();

        // Assert
        factory.IsDisposed.Should().BeTrue();
    }

    private static ServiceProvider CreateServices(Action<IServiceCollection> registerFactory, bool reportOnly = false)
    {
        var services = new ServiceCollection();
        services.AddRedaction(x => x.SetRedactor<IbanRedactor>(Sensitive.Iban));
        services.AddLogging(builder =>
        {
            registerFactory(builder.Services);
            builder.RedactLogStatements(x =>
            {
                x.RedactName("Iban", Sensitive.Iban);
                if (reportOnly)
                {
                    x.ReportOnly();
                }
            });
        });

        return services.BuildServiceProvider();
    }

    private sealed class CustomFactory : ILoggerFactory, ILogger
    {
        public List<string> Messages { get; } = [];

        public string Values { get; private set; } = "";

        public bool IsDisposed { get; private set; }

        public ILogger CreateLogger(string categoryName) => this;

        public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
            Values = string.Join(';', ((IEnumerable<KeyValuePair<string, object?>>)state!).Select(pair => $"{pair.Key}={pair.Value}"));
        }

        public void Dispose() => IsDisposed = true;
    }
}
