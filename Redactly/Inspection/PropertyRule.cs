using System.Reflection;
using Microsoft.Extensions.Compliance.Classification;

namespace Redactly.Inspection;

/// <summary>
/// Classifies a property of a type, and of all types that derive from it or implement it.
/// </summary>
internal sealed record PropertyRule(Type Type, string PropertyName, DataClassification Classification)
{
    /// <summary>
    /// Returns <c>true</c> for the type of this rule, and for the types that derive from it or implement it.
    /// </summary>
    public bool AppliesTo(Type type) => Type.IsAssignableFrom(type);

    /// <summary>
    /// The owner is the inspected type, because an inherited property only knows the type that declares it.
    /// </summary>
    public bool AppliesTo(Type owner, MemberInfo member) =>
        member is PropertyInfo && member.Name == PropertyName && AppliesTo(owner);
}
