using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.Extensions.Compliance.Classification;
using Reflectify;

namespace Redactly;

/// <summary>
/// Determines which types, properties and names contain sensitive data.
/// </summary>
internal sealed class SensitiveTypeInspector(LogRedactionOptions options)
{
    private const int MaxCachedNames = 4096;

    private static readonly ConcurrentDictionary<Assembly, Type[]> AssemblyTypes = new();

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

        // A parameter with [LogProperties] adds its own name to the name of each property, such as "order.Remark"
        int lastDot = key.LastIndexOf('.');
        if (lastDot >= 0 && registeredNames.TryGetValue(key[(lastDot + 1)..], out registered))
        {
            return registered;
        }

        return personalDataNames is null ? null : ClassifyPersonalDataName(personalDataNames, key);
    }

    public SensitiveType Inspect(Type type) =>
        types.TryGetValue(type, out SensitiveType? result) ? result : types.GetOrAdd(type, Build);

    /// <summary>
    /// A tuple of a name and a value is a common way to log one value in a scope. Returns an empty text for other tuples.
    /// </summary>
    public static string GetNameInTuple(ITuple tuple) => tuple is { Length: 2 } && tuple[0] is string name ? name : "";

    private static FrozenDictionary<string, DataClassification> GetRegisteredNames(LogRedactionOptions options)
    {
        var names = new Dictionary<string, DataClassification>(options.Names, StringComparer.OrdinalIgnoreCase);

        foreach (Type type in options.Assemblies.SelectMany(GetLoadableTypes))
        {
            foreach (MemberInfo member in GetNamedMembers(type))
            {
                if (ClassifyMember(member, type, options) is { } classification)
                {
                    names.TryAdd(member.Name, classification);
                }
            }
        }

        return names.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<MemberInfo> GetNamedMembers(Type type) =>
    [
        .. type.GetProperties(BindingFlags.Public | BindingFlags.Instance),
        .. type.GetFields(BindingFlags.Public | BindingFlags.Instance)
    ];

    /// <summary>
    /// Leaves out the types that depend on an assembly that is not available.
    /// </summary>
    private static Type[] GetLoadableTypes(Assembly assembly) => AssemblyTypes.GetOrAdd(assembly, static key =>
    {
        try
        {
            return key.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.OfType<Type>().ToArray();
        }
    });

    /// <summary>
    /// Finds the classification of a property or field, based on the rules and attributes.
    /// </summary>
    /// <remarks>
    /// The attribute of a positional record ends up on the constructor parameter, unless it uses the <c>property:</c> target.
    /// </remarks>
    private static DataClassification? ClassifyMember(MemberInfo member, Type owner, LogRedactionOptions options)
    {
        // The last rule wins, so that a rule can be replaced
        if (options.PropertyRules.FindLast(rule => rule.AppliesTo(owner, member)) is { } matchingRule)
        {
            return matchingRule.Classification;
        }

        return ClassifyAttributes(member.GetCustomAttributes<Attribute>(inherit: true), options)
            ?? ClassifyAttributes(GetParameterAttributes(member), options)
            ?? ClassifyAttributes(GetInterfaceAttributes(member, owner), options);
    }

    /// <summary>
    /// Ignores the casing, because the parameters of an ordinary constructor start with a lowercase letter.
    /// </summary>
    private static IEnumerable<Attribute> GetParameterAttributes(MemberInfo member) =>
        member.DeclaringType!.GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .Where(parameter => string.Equals(parameter.Name, member.Name, StringComparison.OrdinalIgnoreCase)
                && parameter.ParameterType == GetMemberType(member))
            .SelectMany(parameter => parameter.GetCustomAttributes<Attribute>(inherit: true));

    private static Type GetMemberType(MemberInfo member) => new SensitiveMember(member, Classification: null).Type;

    private static IEnumerable<Attribute> GetInterfaceAttributes(MemberInfo member, Type owner) => member is PropertyInfo
        ? owner.GetInterfaces()
            .SelectMany(type => type.GetProperties())
            .Where(property => property.Name == member.Name)
            .SelectMany(property => property.GetCustomAttributes<Attribute>(inherit: true))
        : [];

    private static DataClassification? ClassifyAttributes(IEnumerable<Attribute> attributes, LogRedactionOptions options)
    {
        Attribute[] candidates = attributes.ToArray();
        if (candidates.OfType<DataClassificationAttribute>().FirstOrDefault() is { } attribute)
        {
            return attribute.Classification;
        }

        // The last mapping wins, so that a mapping can be replaced
        foreach ((Type attributeType, DataClassification classification) in Enumerable.Reverse(options.MappedAttributes))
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

    private SensitiveType Build(Type type)
    {
        Type[] sequences = GetSequences(type).ToArray();
        bool isSequence = typeof(IEnumerable).IsAssignableFrom(type);

        return new SensitiveType
        {
            Classification = ClassifyType(type),
            Members = GetMembers(type),
            MayContainSensitiveData = MayContainSensitiveData(type),
            PrintsMembers = PrintsMembers(type),
            HasItems = isSequence && !IsSingleValue(type, sequences),
            IsLazy = isSequence && !HasFixedSize(type) && !ContainsItself(type, sequences),
            PairSequence = sequences.Length > 1 ? Array.Find(sequences, x => x.GetGenericArguments()[0].IsKeyValuePair()) : null
        };
    }

    private SensitiveMember[] GetMembers(Type type)
    {
        if (IsLeaf(type) || IsContainer(type))
        {
            return [];
        }

        // Unlike Type.GetProperties(), this includes the properties that an interface inherits from another interface
        return type.GetProperties(MemberKind.Public)
            .Where(property => property.CanRead)
            .Concat<MemberInfo>(type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            .Select(member => new SensitiveMember(member, ClassifyMember(member, type, options) ?? ClassifyName(member.Name)))
            .ToArray();
    }

    /// <summary>
    /// Finds out whether the compiler generated the text of a record or anonymous type. A text that was written by hand can
    /// leave out properties on purpose.
    /// </summary>
    private static bool PrintsMembers(Type type)
    {
        if (type.IsDefined(typeof(CompilerGeneratedAttribute)))
        {
            return true;
        }

        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        for (Type? current = type; current is not null && current != typeof(object) && current != typeof(ValueType);
            current = current.BaseType)
        {
            if (!IsGenerated(current.GetMethod("PrintMembers", flags, [typeof(StringBuilder)])))
            {
                return false;
            }
        }

        return IsGenerated(type.GetMethod(nameof(ToString), Type.EmptyTypes));
    }

    /// <summary>
    /// Ignores the attribute of an overridden method, because a hand-written method can override a generated one.
    /// </summary>
    private static bool IsGenerated(MethodInfo? method) => method?.HasAttribute<CompilerGeneratedAttribute>() == true;

    private static IEnumerable<Type> GetSequences(Type type) => type.GetInterfaces().Append(type)
        .Where(x => x.IsGenericType && x.GetGenericTypeDefinition() == typeof(IEnumerable<>));

    private static bool IsSingleValue(Type type, Type[] sequences) => ContainsItself(type, sequences)
        || typeof(IEnumerable<char>).IsAssignableFrom(type)
        || typeof(IEnumerable<byte>).IsAssignableFrom(type);

    /// <summary>
    /// Recognizes the nodes of a document, such as the ones of Newtonsoft.Json. Even a single text is a collection there.
    /// </summary>
    private static bool ContainsItself(Type type, Type[] sequences) =>
        Array.Exists(sequences, sequence => IsNodeType(sequence.GetGenericArguments()[0], type));

    private static bool IsNodeType(Type itemType, Type type) => itemType != typeof(object) && itemType.IsAssignableFrom(type);

    private static bool HasFixedSize(Type type) => typeof(ICollection).IsAssignableFrom(type)
        || type.GetInterfaces().Any(x => x.IsGenericType
            && (x.GetGenericTypeDefinition() == typeof(ICollection<>)
                || x.GetGenericTypeDefinition() == typeof(IReadOnlyCollection<>)));

    /// <summary>
    /// Decides per type, based on the declared types. Because of that, objects without sensitive data are never inspected
    /// while logging, and keep their own <see cref="object.ToString"/>.
    /// </summary>
    /// <remarks>
    /// This uses a list of types instead of recursion, because a long chain of types would cause a stack overflow.
    /// </remarks>
    private bool MayContainSensitiveData(Type type)
    {
        var pending = new Stack<Type>();
        var visited = new HashSet<Type>();

        // The subtypes don't matter here, because this is the actual type of a value and not a declared type
        if (IsSensitive(type, pending))
        {
            return true;
        }

        while (pending.TryPop(out Type? declaredType))
        {
            Type next = declaredType.NullableOrActualType();
            if (visited.Add(next))
            {
                if (IsSensitive(next, pending))
                {
                    return true;
                }

                AddSubtypes(next, pending);
            }
        }

        return false;
    }

    /// <summary>
    /// Returns <c>false</c> if it depends on the types that are added to <paramref name="pending"/>.
    /// </summary>
    private bool IsSensitive(Type type, Stack<Type> pending)
    {
        if (type == typeof(object) || type == typeof(ClassifiedValue) || ClassifyType(type) is not null)
        {
            return true;
        }

        if (IsContainer(type))
        {
            return IsSensitiveContainer(type, pending);
        }

        foreach (SensitiveMember member in GetMembers(type))
        {
            if (member.Classification is not null)
            {
                return true;
            }

            pending.Push(member.Type);
        }

        return false;
    }

    private bool IsSensitiveContainer(Type type, Stack<Type> pending)
    {
        Type[] itemTypes = GetItemTypes(type);

        // The key, or the first item of a tuple, can be a registered name
        bool hasNames = type.IsKeyValuePair()
            || typeof(IDictionary).IsAssignableFrom(type)
            || (typeof(ITuple).IsAssignableFrom(type) && itemTypes.Length == 2 && itemTypes[0] == typeof(string));

        if ((hasNames && HasNames) || itemTypes.Length == 0)
        {
            return true;
        }

        foreach (Type itemType in itemTypes)
        {
            pending.Push(itemType);
        }

        return false;
    }

    /// <summary>
    /// Returns no types if the items can be anything.
    /// </summary>
    private static Type[] GetItemTypes(Type type)
    {
        if (type.IsArray)
        {
            return [type.GetElementType()!];
        }

        return typeof(ITuple).IsAssignableFrom(type) || type.IsKeyValuePair()
            ? type.GetGenericArguments()
            : GetSequences(type).Select(sequence => sequence.GetGenericArguments()[0]).ToArray();
    }

    private void AddSubtypes(Type type, Stack<Type> pending)
    {
        // The base type of the nodes of a document is a collection, but the subtypes determine whether it has names
        bool canHaveSubtypes = !type.IsSealed && !IsLeaf(type)
            && (!IsContainer(type) || ContainsItself(type, GetSequences(type).ToArray()));

        if (canHaveSubtypes)
        {
            foreach (Type subtype in GetLoadableTypes(type.Assembly))
            {
                if (subtype != type && type.IsAssignableFrom(subtype) && !subtype.ContainsGenericParameters)
                {
                    pending.Push(subtype);
                }
            }
        }
    }

    private static bool IsContainer(Type type) => type != typeof(string)
        && (typeof(IEnumerable).IsAssignableFrom(type) || typeof(ITuple).IsAssignableFrom(type) || type.IsKeyValuePair());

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
