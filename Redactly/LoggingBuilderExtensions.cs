using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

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
    /// Call this after all other logging registrations, because it wraps the <see cref="ILoggerFactory"/> that is
    /// registered at that moment.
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
    /// Redacts values with a name that usually contains personal data, such as <c>Email</c>, <c>CustomerIban</c> or
    /// <c>geboortedatum</c>, in ordinary log statements and scopes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// You can combine this with <see cref="RedactLogStatements"/>. Call it after all other logging registrations.
    /// </para>
    /// <para>
    /// The value is removed completely, unless you register a redactor for its category with <c>AddRedaction</c>. See
    /// <see cref="PersonalData"/> and <see cref="SpecialPersonalData"/> for the categories.
    /// </para>
    /// </remarks>
    public static ILoggingBuilder RedactPersonalData(this ILoggingBuilder builder,
        Action<LogRedactionOptions>? configure = null)
    {
        return builder.RedactLogStatements(options =>
        {
            options.UsePersonalDataNames = true;
            configure?.Invoke(options);
        });
    }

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
        builder.EnableRedaction();

        ServiceDescriptor original = builder.Services.Last(service => service.ServiceType == typeof(ILoggerFactory));
        builder.Services.Remove(original);

        // The options are complete when the factory is created. EnableRedaction() also changes what [LoggerMessage] methods log,
        // so the report mode uses the factory from before that call.
        options.FactoryRegistration = ServiceDescriptor.Singleton<ILoggerFactory>(provider => options.IsReportOnly
            ? CreateReportingFactory(CreateOriginalFactory(active ?? original, provider), options)
            : CreateRedactingFactory(CreateOriginalFactory(original, provider), provider, options));

        builder.Services.Add(options.FactoryRegistration);
        builder.Services.Replace(ServiceDescriptor.Singleton(typeof(ILogger<>), typeof(CheckedLogger<>)));
    }

    private static RedactingLoggerFactory CreateRedactingFactory(ILoggerFactory original, IServiceProvider provider,
        LogRedactionOptions options)
    {
        var redactor = new ValueRedactor(provider.GetRequiredService<IRedactorProvider>(), options);

        return new RedactingLoggerFactory(original, (logger, _) => new RedactingLogger(logger, redactor));
    }

    private static RedactingLoggerFactory CreateReportingFactory(ILoggerFactory original, LogRedactionOptions options)
    {
        var finder = new SensitiveValueFinder(new SensitiveTypeInspector(options));
        var reporter = new RedactionReporter(original.CreateLogger(RedactionReporter.CategoryName), finder);

        return new RedactingLoggerFactory(original, (logger, category) => new ReportingLogger(logger, category, reporter));
    }

    private static ILoggerFactory CreateOriginalFactory(ServiceDescriptor descriptor, IServiceProvider provider)
    {
        object factory = descriptor.ImplementationInstance
            ?? descriptor.ImplementationFactory?.Invoke(provider)
            ?? ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!);

        return (ILoggerFactory)factory;
    }
}
