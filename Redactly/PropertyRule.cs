using System.Reflection;
using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// Classifies a property of a type, and of all types that derive from it or implement it.
/// </summary>
internal sealed record PropertyRule(Type Type, string PropertyName, DataClassification Classification)
{
    public bool AppliesTo(Type type) => Type.IsAssignableFrom(type);

    public bool AppliesTo(PropertyInfo property) => property.Name == PropertyName && AppliesTo(property.ReflectedType!);
}
