using System.Reflection;
using Microsoft.Extensions.Compliance.Classification;

namespace Redactly;

/// <summary>
/// A readable property, with its classification if it is sensitive.
/// </summary>
internal sealed record SensitiveProperty(PropertyInfo Property, DataClassification? Classification);
