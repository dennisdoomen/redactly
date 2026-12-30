using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Determines which types, properties and names contain sensitive data.
/// </summary>
internal sealed class SensitiveTypeInspector(LogRedactionOptions options)
{
    private const int MaxCachedNames = 4096;

    private readonly ConcurrentDictionary<Type, SensitiveType> types = new();
    private readonly ConcurrentDictionary<string, DataClassification?> classifiedNames = new(StringComparer.Ordinal);
    private readonly FrozenDictionary<string, DataClassification> registeredNames = GetRegisteredNames(options);

    private readonly PersonalDataNames? personalDataNames = options.UsePersonalDataNames
        ? new PersonalDataNames(options.ExcludedCategories)
        : null;

    private bool HasNames => registeredNames.Count > 0 || personalDataNames is not null;

    public DataClassification? ClassifyName(string name)
    {
        if (!HasNames || name.Length == 0)
        {
            return null;
        }

        string key = name[0] is '@' or '$' ? name[1..] : name;
        if (registeredNames.TryGetValue(key, out DataClassification registered))
        {
            return registered;
        }

        return personalDataNames is null ? null : ClassifyPersonalDataName(personalDataNames, key);
    }

    public SensitiveType Inspect(Type type) =>
        types.TryGetValue(type, out SensitiveType? result) ? result : types.GetOrAdd(type, Build);

    public static bool IsKeyValuePair(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>);

    private static FrozenDictionary<string, DataClassification> GetRegisteredNames(LogRedactionOptions options)
    {
        var names = new Dictionary<string, DataClassification>(options.Names, StringComparer.OrdinalIgnoreCase);

        IEnumerable<PropertyInfo> properties = options.Assemblies
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance));

        foreach (PropertyInfo property in properties)
        {
            if (ClassifyProperty(property, options) is { } classification)
            {
                names.TryAdd(property.Name, classification);
            }
        }

        return names.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Finds the classification of a property, based on the rules and attributes.
    /// </summary>
    /// <remarks>
    /// The attribute of a positional record ends up on the constructor parameter, unless it uses the <c>property:</c> target.
    /// </remarks>
    private static DataClassification? ClassifyProperty(PropertyInfo property, LogRedactionOptions options)
    {
        // The last rule wins, so that a rule can be replaced
        if (options.PropertyRules.FindLast(rule => rule.AppliesTo(property)) is { } matchingRule)
        {
            return matchingRule.Classification;
        }

        return ClassifyAttributes(property.GetCustomAttributes<Attribute>(inherit: true), options)
            ?? ClassifyAttributes(GetParameterAttributes(property), options);
    }

    private static IEnumerable<Attribute> GetParameterAttributes(PropertyInfo property) =>
        property.DeclaringType!.GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .FirstOrDefault(parameter => parameter.Name == property.Name && parameter.ParameterType == property.PropertyType)?
            .GetCustomAttributes<Attribute>(inherit: true) ?? [];

    private static DataClassification? ClassifyAttributes(IEnumerable<Attribute> attributes, LogRedactionOptions options)
    {
        Attribute[] candidates = attributes.ToArray();
        if (candidates.OfType<DataClassificationAttribute>().FirstOrDefault() is { } attribute)
        {
            return attribute.Classification;
        }

        foreach ((Type attributeType, DataClassification classification) in options.MappedAttributes)
        {
            if (candidates.Any(attributeType.IsInstanceOfType))
            {
                return classification;
            }
        }

        return null;
    }

    /// <summary>
    /// Remembers the result, because splitting a name into words is too slow for every log statement. The number of names is
    /// limited, because the keys of a dictionary are names too.
    /// </summary>
    private DataClassification? ClassifyPersonalDataName(PersonalDataNames knownNames, string name)
    {
        if (!classifiedNames.TryGetValue(name, out DataClassification? classification))
        {
            classification = knownNames.Classify(name);
            if (classifiedNames.Count < MaxCachedNames)
            {
                classifiedNames.TryAdd(name, classification);
            }
        }

        return classification;
    }

    private DataClassification? ClassifyType(Type type) =>
        ClassifyAttributes(type.GetCustomAttributes<Attribute>(inherit: true), options);

    private SensitiveType Build(Type type) => new()
    {
        Classification = ClassifyType(type),
        Properties = GetProperties(type),
        MayContainSensitiveData = MayContainSensitiveData(type, [])
    };

    private SensitiveProperty[] GetProperties(Type type)
    {
        if (IsLeaf(type) || IsContainer(type))
        {
            return [];
        }

        return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead && property.GetIndexParameters().Length == 0)
            .Select(property => new SensitiveProperty(property, ClassifyProperty(property, options) ?? ClassifyName(property.Name)))
            .ToArray();
    }

    /// <summary>
    /// Decides per type, based on the declared types. Because of that, objects without sensitive data are never inspected
    /// while logging, and keep their own <see cref="object.ToString"/>.
    /// </summary>
    private bool MayContainSensitiveData(Type declaredType, HashSet<Type> visited)
    {
        Type type = Nullable.GetUnderlyingType(declaredType) ?? declaredType;
        if (type == typeof(object) || type == typeof(ClassifiedValue))
        {
            return true;
        }

        if (!visited.Add(type))
        {
            return false;
        }

        if (ClassifyType(type) is not null)
        {
            return true;
        }

        if (IsContainer(type))
        {
            return MayContainSensitiveItems(type, visited);
        }

        return !IsLeaf(type) && (HasSensitiveProperties(type, visited) || HasSensitiveSubtypes(type, visited));
    }

    private bool MayContainSensitiveItems(Type type, HashSet<Type> visited)
    {
        if (type.IsArray)
        {
            return MayContainSensitiveData(type.GetElementType()!, visited);
        }

        if (typeof(ITuple).IsAssignableFrom(type))
        {
            return type.GetGenericArguments().Any(argument => MayContainSensitiveData(argument, visited));
        }

        if (IsKeyValuePair(type))
        {
            // The key can be a registered name
            return HasNames || type.GetGenericArguments().Any(argument => MayContainSensitiveData(argument, visited));
        }

        if (typeof(IDictionary).IsAssignableFrom(type) && HasNames)
        {
            return true;
        }

        Type? enumerable = type.GetInterfaces().Append(type)
            .FirstOrDefault(x => x.IsGenericType && x.GetGenericTypeDefinition() == typeof(IEnumerable<>));

        return enumerable is null || MayContainSensitiveData(enumerable.GetGenericArguments()[0], visited);
    }

    private bool HasSensitiveProperties(Type type, HashSet<Type> visited) =>
        GetProperties(type).Any(property => property.Classification is not null
            || MayContainSensitiveData(property.Property.PropertyType, visited));

    private bool HasSensitiveSubtypes(Type type, HashSet<Type> visited) =>
        !type.IsSealed && type.Assembly.GetTypes().Any(subtype => subtype != type
            && type.IsAssignableFrom(subtype)
            && !subtype.ContainsGenericParameters
            && MayContainSensitiveData(subtype, visited));

    private static bool IsContainer(Type type) => type != typeof(string)
        && (typeof(IEnumerable).IsAssignableFrom(type) || typeof(ITuple).IsAssignableFrom(type) || IsKeyValuePair(type));

    private bool IsLeaf(Type type) => type.IsPrimitive
        || type.IsEnum
        || type == typeof(string)
        || typeof(Delegate).IsAssignableFrom(type)
        || typeof(Exception).IsAssignableFrom(type)
        || (!IsContainer(type) && IsFrameworkNamespace(type.Namespace) && !options.PropertyRules.Exists(rule => rule.AppliesTo(type)));

    private static bool IsFrameworkNamespace(string? name) => name is "System" or "Microsoft"
        || name?.StartsWith("System.", StringComparison.Ordinal) == true
        || name?.StartsWith("Microsoft.", StringComparison.Ordinal) == true;
}
