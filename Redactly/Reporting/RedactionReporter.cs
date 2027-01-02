using System.Collections.Concurrent;
using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.Logging;
using Redactly.Logging;

namespace Redactly.Reporting;

/// <summary>
/// Logs a warning for every value that would be redacted. The same value in the same log statement is reported once.
/// </summary>
internal sealed class RedactionReporter(ILogger output, SensitiveValueFinder finder)
{
    /// <summary>
    /// The log category of the report.
    /// </summary>
    public const string CategoryName = "Redactly";

    /// <summary>
    /// Replaces the message template of a log statement or scope that has none.
    /// </summary>
    private const string NoTemplate = "(no message template)";

    /// <summary>
    /// The number of findings after which the report stops.
    /// </summary>
    private const int MaxFindings = 1000;

    /// <summary>
    /// Reports a value that would be redacted, without showing the value itself.
    /// </summary>
    private static readonly Action<ILogger, string, DataClassification, string, string, Exception?> LogFinding =
        LoggerMessage.Define<string, DataClassification, string, string>(LogLevel.Warning, new EventId(1, "WouldRedact"),
            "Redactly would redact {ValuePath} as {DataType} in {SourceCategory}: {SourceStatement}");

    /// <summary>
    /// Reports a log statement with values that can't be read.
    /// </summary>
    private static readonly Action<ILogger, string, string, string, Exception?> LogFailure =
        LoggerMessage.Define<string, string, string>(LogLevel.Warning, new EventId(2, "CannotInspect"),
            "Redactly could not inspect a log statement in {SourceCategory} because of {ExceptionType}: {SourceStatement}");

    /// <summary>
    /// Reports that there are too many findings, so that the end of the report isn't mistaken for a clean result.
    /// </summary>
    private static readonly Action<ILogger, int, Exception?> LogLimit =
        LoggerMessage.Define<int>(LogLevel.Warning, new EventId(3, "ReportLimit"),
            "Redactly stopped reporting after {MaxFindings} findings");

    /// <summary>
    /// The findings that were already reported.
    /// </summary>
    private readonly ConcurrentDictionary<(string Category, string Statement, string Path), bool> reported = new();

    /// <summary>
    /// The number of unique findings, including the first one that exceeds the limit.
    /// </summary>
    private int count;

    /// <summary>
    /// Reports the sensitive values in the state of a log entry or scope.
    /// </summary>
    public void ReportState(string category, object? state)
    {
        if (state is IReadOnlyCollection<KeyValuePair<string, object?>> pairs)
        {
            Report(category, pairs);
        }
        else if (state is not null and not string)
        {
            Report(category, () => state.GetType().Name, () => finder.Find(state));
        }
        else
        {
            // A text can't be inspected
        }
    }

    /// <summary>
    /// Reports the sensitive values in a list of names and values.
    /// </summary>
    public void Report(string category, IReadOnlyCollection<KeyValuePair<string, object?>> pairs)
    {
        Report(category, () => FindTemplate(pairs) ?? NoTemplate, () => pairs
            .Where(pair => pair.Key != MessageTemplate.OriginalFormatKey)
            .SelectMany(pair => finder.Find(pair.Key, pair.Value)));
    }

    /// <summary>
    /// Returns the message template, or <c>null</c> if the log statement or scope has none.
    /// </summary>
    private static string? FindTemplate(IEnumerable<KeyValuePair<string, object?>> pairs) =>
        pairs.LastOrDefault(pair => pair.Key == MessageTemplate.OriginalFormatKey).Value as string;

    /// <summary>
    /// Reports the values that are found. A failure while finding them is reported too, instead of thrown.
    /// </summary>
    private void Report(string category, Func<string> getStatement, Func<IEnumerable<SensitiveValue>> find)
    {
        string statement = NoTemplate;

#pragma warning disable CA1031 // The report must never break the application
        try
        {
            statement = getStatement();
            foreach (SensitiveValue value in find())
            {
                if (IsNew(category, statement, value.Path))
                {
                    LogFinding(output, value.Path, value.Classification, category, statement, null);
                }
            }
        }
        catch (Exception exception)
        {
            // The message of the exception is left out, because it can contain sensitive data
            if (IsNew(category, statement, ""))
            {
                LogFailure(output, category, exception.GetType().Name, statement, null);
            }
        }
#pragma warning restore CA1031
    }

    /// <summary>
    /// Limits the number of findings, because message templates and dictionary keys can be built at runtime.
    /// </summary>
    private bool IsNew(string category, string statement, string path)
    {
        if (Volatile.Read(ref count) > MaxFindings || !reported.TryAdd((category, statement, path), true))
        {
            return false;
        }

        int current = Interlocked.Increment(ref count);
        if (current == MaxFindings + 1)
        {
            LogLimit(output, MaxFindings, null);
        }

        return current <= MaxFindings;
    }
}
