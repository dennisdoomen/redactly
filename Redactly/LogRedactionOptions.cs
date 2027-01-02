using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.DependencyInjection;
using Redactly.Inspection;

namespace Redactly;

/// <summary>
/// Defines which values are sensitive.
/// </summary>
/// <remarks>
/// A property uses the first match of: a rule from <see cref="RedactProperty{T}"/>, an attribute, a name you registered, and a built-in
/// name for personal data.
/// </remarks>
public sealed class LogRedactionOptions
{
    /// <summary>
    /// Gets the names that were registered with <see cref="RedactName"/>.
    /// </summary>
    internal Dictionary<string, DataClassification> Names { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the assemblies of which the names of marked properties are used.
    /// </summary>
    internal List<Assembly> Assemblies { get; } = [];

    /// <summary>
    /// Gets the rules from <see cref="RedactProperty{T}"/>, in the order in which they were added.
    /// </summary>
    internal List<PropertyRule> PropertyRules { get; } = [];

    /// <summary>
    /// Gets the attributes from <see cref="MapAttribute{TAttribute}"/>, in the order in which they were added.
    /// </summary>
    internal List<KeyValuePair<Type, DataClassification>> MappedAttributes { get; } = [];

    /// <summary>
    /// Gets the categories for which the built-in names are turned off.
    /// </summary>
    internal HashSet<DataClassification> ExcludedCategories { get; } = [];

    /// <summary>
    /// Gets a value indicating whether the built-in names for personal data are used.
    /// </summary>
    internal bool UsePersonalDataNames { get; private set; }

    /// <summary>
    /// Gets a value indicating whether sensitive values are only reported.
    /// </summary>
    internal bool IsReportOnly { get; private set; }

    /// <summary>
    /// Gets or sets the registration that wraps the logger factory, to prevent that it is wrapped twice.
    /// </summary>
    internal ServiceDescriptor? FactoryRegistration { get; set; }

    /// <summary>
    /// Redacts values with a name that usually contains personal data, such as <c>Email</c>, <c>CustomerIban</c> or
    /// <c>geboortedatum</c>.
    /// </summary>
    /// <remarks>
    /// The value is removed completely, unless you register a redactor for its category with <c>AddRedaction</c>. See
    /// <see cref="PersonalData"/> and <see cref="SpecialPersonalData"/> for the categories.
    /// </remarks>
    public LogRedactionOptions RedactPersonalData()
    {
        UsePersonalDataNames = true;
        return this;
    }

    /// <summary>
    /// Redacts every value that is logged under the given name.
    /// </summary>
    /// <param name="name">The name of a placeholder, property or dictionary key. It is not case-sensitive.</param>
    /// <param name="classification">The type of sensitive data, which determines the redactor.</param>
    public LogRedactionOptions RedactName(string name, DataClassification classification)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // The message template operators are not part of the name
        string nameWithoutOperator = name.TrimStart('@', '$');
        ArgumentException.ThrowIfNullOrWhiteSpace(nameWithoutOperator, nameof(name));

        Names[nameWithoutOperator] = classification;
        return this;
    }

    /// <summary>
    /// Redacts every value that is logged under the name of a marked property in the assembly.
    /// </summary>
    /// <remarks>
    /// This includes the properties that are marked with <see cref="RedactProperty{T}"/> and
    /// <see cref="MapAttribute{TAttribute}"/>. Names that are registered with <see cref="RedactName"/> keep their classification.
    /// </remarks>
    public LogRedactionOptions RedactNamesOfMarkedProperties(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        Assemblies.Add(assembly);
        return this;
    }

    /// <summary>
    /// Marks a property as sensitive without an attribute, for example because you can't change the type.
    /// </summary>
    /// <remarks>
    /// The rule also applies to types that derive from <typeparamref name="T"/> or implement it.
    /// </remarks>
    /// <param name="property">The property to redact, such as <c>customer => customer.Email</c>.</param>
    /// <param name="classification">The type of sensitive data, which determines the redactor.</param>
    /// <exception cref="ArgumentException">
    /// The expression is not a property of <typeparamref name="T"/>, or <typeparamref name="T"/> is a collection.
    /// </exception>
    public LogRedactionOptions RedactProperty<T>(Expression<Func<T, object?>> property, DataClassification classification)
    {
        ArgumentNullException.ThrowIfNull(property);

        if (typeof(IEnumerable).IsAssignableFrom(typeof(T)) || typeof(ITuple).IsAssignableFrom(typeof(T)))
        {
            throw new ArgumentException($"{typeof(T)} is a collection. Use its items instead.", nameof(property));
        }

        PropertyRules.Add(new PropertyRule(typeof(T), GetPropertyName(property), classification));
        return this;
    }

    /// <summary>
    /// Treats an attribute that you already use as a mark for sensitive data.
    /// </summary>
    /// <remarks>
    /// This also applies to attributes that derive from <typeparamref name="TAttribute"/>. If more than one mapping applies, the
    /// last one wins.
    /// </remarks>
    /// <param name="classification">The type of sensitive data, which determines the redactor.</param>
    public LogRedactionOptions MapAttribute<TAttribute>(DataClassification classification)
        where TAttribute : Attribute
    {
        MappedAttributes.Add(new KeyValuePair<Type, DataClassification>(typeof(TAttribute), classification));
        return this;
    }

    /// <summary>
    /// Turns off the built-in names for a category, such as <see cref="PersonalData.IpAddress"/>.
    /// </summary>
    /// <remarks>
    /// This only has an effect together with <see cref="RedactPersonalData"/>. It does not affect attributes,
    /// rules or names that you registered yourself.
    /// </remarks>
    public LogRedactionOptions ExceptBuiltInNames(DataClassification category)
    {
        ExcludedCategories.Add(category);
        return this;
    }

    /// <summary>
    /// Logs a warning for every value that would be redacted, but does not redact anything.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Sensitive data stays in the log.</b> Use this to see the effect on an existing application, and remove it afterwards.
    /// </para>
    /// <para>
    /// The warnings use the log category <c>Redactly</c> and don't contain the value. The same value in the same log statement
    /// is reported once. Log statements that are disabled or not executed are not reported.
    /// </para>
    /// </remarks>
    public LogRedactionOptions ReportOnly()
    {
        IsReportOnly = true;
        return this;
    }

    /// <summary>
    /// Returns the name of the property in an expression such as <c>x => x.Email</c>.
    /// </summary>
    private static string GetPropertyName(LambdaExpression expression)
    {
        // Value types are converted to an object
        Expression body = expression.Body is UnaryExpression { NodeType: ExpressionType.Convert } conversion
            ? conversion.Operand
            : expression.Body;

        return body is MemberExpression { Member: PropertyInfo property, Expression: ParameterExpression }
            ? property.Name
            : throw new ArgumentException($"{expression} is not a property of {expression.Parameters[0].Type}.", nameof(expression));
    }
}
