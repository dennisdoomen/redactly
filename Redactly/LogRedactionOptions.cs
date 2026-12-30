using System.Reflection;
using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Defines which placeholder names contain sensitive data.
/// </summary>
public sealed class LogRedactionOptions
{
    internal Dictionary<string, DataClassification> Names { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Redacts every value that is logged under the given name.
    /// </summary>
    /// <param name="name">The name of the placeholder. It is not case-sensitive.</param>
    /// <param name="classification">The type of sensitive data, which determines the redactor.</param>
    public LogRedactionOptions RedactPlaceholder(string name, DataClassification classification)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Names[name] = classification;
        return this;
    }

    /// <summary>
    /// Uses the names of all marked properties in the assembly as placeholder names.
    /// </summary>
    /// <remarks>
    /// Names that are already registered keep their classification.
    /// </remarks>
    public LogRedactionOptions RedactPlaceholdersFrom(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        IEnumerable<PropertyInfo> properties = assembly.GetTypes()
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance));

        foreach (PropertyInfo property in properties)
        {
            if (SensitiveTypeInspector.Classify(property) is { } classification)
            {
                Names.TryAdd(property.Name, classification);
            }
        }

        return this;
    }
}
