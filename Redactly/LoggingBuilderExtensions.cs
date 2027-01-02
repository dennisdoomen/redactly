using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Redactly.Inspection;
using Redactly.Logging;
using Redactly.Redaction;
using Redactly.Reporting;

namespace Redactly;

/// <summary>
/// Adds Redactly to the logging configuration.
/// </summary>
public static class LoggingBuilderExtensions
{
    /// <summary>
    /// Redacts sensitive data in ordinary log statements and scopes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Call this after all other logging registrations, because it wraps the <see cref="ILoggerFactory"/> that is
    /// registered at that moment. You can call it more than once. All calls share the same options.
    /// </para>
    /// <para>
    /// By default, it redacts what you marked with an attribute or with <see cref="ClassifiedValueExtensions.AsSensitive"/>.
    /// Use <see cref="LogRedactionOptions.RedactPersonalData"/> to also redact common personal data by name.
    /// </para>
    /// </remarks>
    public static ILoggingBuilder RedactLogStatements(this ILoggingBuilder builder,
        Action<LogRedactionOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);

        LogRedactionOptions options = GetOrAddOptions(builder.Services);
        configure?.Invoke(options);

        WrapLoggerFactory(builder, options);

        return builder;
    }

    /// <summary>
    /// Returns the options of an earlier call, so that all calls change the same options.
    /// </summary>
    private static LogRedactionOptions GetOrAddOptions(IServiceCollection services)
    {
        object? existing = services
            .LastOrDefault(service => service.ServiceType == typeof(LogRedactionOptions))?
            .ImplementationInstance;

        if (existing is LogRedactionOptions options)
        {
            return options;
        }

        options = new LogRedactionOptions();
        services.AddSingleton(options);
        return options;
    }

    /// <summary>
    /// Replaces the registered logger factory by one that wraps it. Does nothing if that has already happened.
    /// </summary>
    private static void WrapLoggerFactory(ILoggingBuilder builder, LogRedactionOptions options)
    {
        // The last registration is the one that is used, so another method can have replaced ours
        ServiceDescriptor? active = builder.Services.LastOrDefault(service => service.ServiceType == typeof(ILoggerFactory));
        if (active is not null && active == options.FactoryRegistration)
        {
            return;
        }

        // Without a redactor for a classification, this removes the value
        builder.Services.AddRedaction();

        // Redactly wraps the existing factory below. EnableRedaction() doesn't wrap it, but replaces it with Microsoft's own
        // factory. So don't call that when the existing factory is from another library, because its log would stay empty.
        bool isCustomFactory = active is not null && !IsMicrosoftFactory(active);
        if (!isCustomFactory)
        {
            builder.EnableRedaction();
        }

        ServiceDescriptor original = builder.Services.Last(service => service.ServiceType == typeof(ILoggerFactory));
        builder.Services.Remove(original);

        // The options are complete when the factory is created. EnableRedaction() also changes what [LoggerMessage] methods log,
        // so the report mode uses the factory from before that call.
        options.FactoryRegistration = ServiceDescriptor.Singleton<ILoggerFactory>(provider => options.IsReportOnly
            ? CreateReportingFactory(active ?? original, provider, options)
            : CreateRedactingFactory(original, provider, options, redactMarkedParameters: isCustomFactory));

        builder.Services.Add(options.FactoryRegistration);
        builder.Services.Replace(ServiceDescriptor.Singleton(typeof(ILogger<>), typeof(CheckedLogger<>)));
    }

    /// <summary>
    /// Finds out whether the factory is the default one, or the one that <c>EnableRedaction</c> registers.
    /// </summary>
    private static bool IsMicrosoftFactory(ServiceDescriptor factory) =>
        factory.ImplementationType?.Assembly is { } assembly
        && (assembly == typeof(LoggerFactory).Assembly || assembly == typeof(LoggingRedactionExtensions).Assembly);

    /// <summary>
    /// Creates the factory that redacts everything before it reaches the loggers of the original factory.
    /// </summary>
    private static RedactingLoggerFactory CreateRedactingFactory(ServiceDescriptor original, IServiceProvider provider,
        LogRedactionOptions options, bool redactMarkedParameters)
    {
        var redactor = new ValueRedactor(provider.GetRequiredService<IRedactorProvider>(), options);

        return new RedactingLoggerFactory(
            CreateOriginalFactory(original, provider),
            (logger, _) => new RedactingLogger(logger, redactor) { RedactsMarkedParameters = redactMarkedParameters })
        {
            OwnsInner = OwnsFactory(original)
        };
    }

    /// <summary>
    /// Creates the factory for the report mode. The report is written to a logger of the original factory.
    /// </summary>
    private static RedactingLoggerFactory CreateReportingFactory(ServiceDescriptor original, IServiceProvider provider,
        LogRedactionOptions options)
    {
        ILoggerFactory factory = CreateOriginalFactory(original, provider);
        var finder = new SensitiveValueFinder(new SensitiveTypeInspector(options));
        var reporter = new RedactionReporter(factory.CreateLogger(RedactionReporter.CategoryName), finder);

        return new RedactingLoggerFactory(factory, (logger, category) => new ReportingLogger(logger, category, reporter))
        {
            OwnsInner = OwnsFactory(original)
        };
    }

    /// <summary>
    /// Creates the wrapped factory in the way it was registered: as an instance, a method or a type.
    /// </summary>
    private static ILoggerFactory CreateOriginalFactory(ServiceDescriptor descriptor, IServiceProvider provider)
    {
        object factory = descriptor.ImplementationInstance
            ?? descriptor.ImplementationFactory?.Invoke(provider)
            ?? ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!);

        return (ILoggerFactory)factory;
    }

    /// <summary>
    /// Like the service container itself, Redactly doesn't dispose an instance that the application created.
    /// </summary>
    private static bool OwnsFactory(ServiceDescriptor descriptor) => descriptor.ImplementationInstance is null;
}
