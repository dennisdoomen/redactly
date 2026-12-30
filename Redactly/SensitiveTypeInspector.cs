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
    private readonly FrozenDictionary<string, DataClassification> names =
        options.Names.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private readonly ConcurrentDictionary<Type, SensitiveType> types = new();

    /// <summary>
    /// Finds the classification of a property.
    /// </summary>
    /// <remarks>
    /// The attribute of a positional record ends up on the constructor parameter, unless it uses the <c>property:</c> target.
    /// </remarks>
    public static DataClassification? Classify(PropertyInfo property)
    {
        DataClassificationAttribute? attribute = property.GetCustomAttribute<DataClassificationAttribute>(inherit: true);

        attribute ??= property.DeclaringType!.GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .FirstOrDefault(parameter => parameter.Name == property.Name && parameter.ParameterType == property.PropertyType)?
            .GetCustomAttribute<DataClassificationAttribute>(inherit: true);

        return attribute?.Classification;
    }

    public DataClassification? ClassifyName(string name)
    {
        if (names.Count == 0 || name.Length == 0)
        {
            return null;
        }

        string key = name[0] is '@' or '$' ? name[1..] : name;
        return names.TryGetValue(key, out DataClassification classification) ? classification : null;
    }

    public SensitiveType Inspect(Type type) =>
        types.TryGetValue(type, out SensitiveType? result) ? result : types.GetOrAdd(type, Build);

    public static bool IsKeyValuePair(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>);

    private static DataClassification? ClassifyType(Type type) =>
        type.GetCustomAttribute<DataClassificationAttribute>(inherit: true)?.Classification;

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
            .Select(property => new SensitiveProperty(property, Classify(property) ?? ClassifyName(property.Name)))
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
            return names.Count > 0 || type.GetGenericArguments().Any(argument => MayContainSensitiveData(argument, visited));
        }

        if (typeof(IDictionary).IsAssignableFrom(type) && names.Count > 0)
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

    private static bool IsLeaf(Type type) => type.IsPrimitive
        || type.IsEnum
        || type == typeof(string)
        || typeof(Delegate).IsAssignableFrom(type)
        || typeof(Exception).IsAssignableFrom(type)
        || (!IsContainer(type) && IsFrameworkNamespace(type.Namespace));

    private static bool IsFrameworkNamespace(string? name) => name is "System" or "Microsoft"
        || name?.StartsWith("System.", StringComparison.Ordinal) == true
        || name?.StartsWith("Microsoft.", StringComparison.Ordinal) == true;
}
