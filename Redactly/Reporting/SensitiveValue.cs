using Microsoft.Extensions.Compliance.Classification;

namespace Redactly.Reporting;

/// <summary>
/// The location of a sensitive value in a log statement, such as <c>Customer.Email</c>. It never contains the value.
/// </summary>
internal readonly record struct SensitiveValue(string Path, DataClassification Classification);
