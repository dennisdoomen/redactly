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

        var options = new LogRedactionOptions();
        configure?.Invoke(options);

        builder.EnableRedaction();

        ServiceDescriptor original = builder.Services.Last(service => service.ServiceType == typeof(ILoggerFactory));
        builder.Services.Remove(original);

        builder.Services.AddSingleton<ILoggerFactory>(provider => new RedactingLoggerFactory(
            CreateOriginalFactory(original, provider),
            new ValueRedactor(provider.GetRequiredService<IRedactorProvider>(), options)));

        builder.Services.Replace(ServiceDescriptor.Singleton(typeof(ILogger<>), typeof(CheckedLogger<>)));

        return builder;
    }

    private static ILoggerFactory CreateOriginalFactory(ServiceDescriptor descriptor, IServiceProvider provider)
    {
        object factory = descriptor.ImplementationInstance
            ?? descriptor.ImplementationFactory?.Invoke(provider)
            ?? ActivatorUtilities.CreateInstance(provider, descriptor.ImplementationType!);

        return (ILoggerFactory)factory;
    }
}
