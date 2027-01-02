using System.Reflection;
using Microsoft.Extensions.Compliance.Classification;

namespace Redactly.Inspection;

/// <summary>
/// A readable property or field, with its classification if it is sensitive.
/// </summary>
internal sealed record SensitiveMember(MemberInfo Member, DataClassification? Classification)
{
    /// <summary>
    /// Gets the name of the property or field.
    /// </summary>
    public string Name => Member.Name;

    /// <summary>
    /// Gets the declared type of the property or field.
    /// </summary>
    public Type Type => Member is PropertyInfo property ? property.PropertyType : ((FieldInfo)Member).FieldType;

    /// <summary>
    /// Returns <c>false</c> if the property throws an exception, or if it has a type that reflection can't read, such as
    /// <see cref="ReadOnlySpan{T}"/>.
    /// </summary>
    public bool TryGetValue(object owner, out object? value)
    {
#pragma warning disable CA1031 // A property must never break the application while it is logged
        try
        {
            value = Member is PropertyInfo property ? property.GetValue(owner) : ((FieldInfo)Member).GetValue(owner);
            return true;
        }
        catch (Exception)
        {
            value = null;
            return false;
        }
#pragma warning restore CA1031
    }
}
