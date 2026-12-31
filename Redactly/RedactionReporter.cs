using System.Collections.Concurrent;
using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.Logging;

namespace Redactly;

/// <summary>
/// Logs a warning for every value that would be redacted. The same value in the same log statement is reported once.
/// </summary>
internal sealed class RedactionReporter(ILogger output, SensitiveValueFinder finder)
{
    /// <summary>
    /// The log category of the report.
    /// </summary>
    public const string CategoryName = "Redactly";

    private const string NoTemplate = "(no message template)";
    private const int MaxFindings = 1000;

    private static readonly Action<ILogger, string, DataClassification, string, string, Exception?> LogFinding =
        LoggerMessage.Define<string, DataClassification, string, string>(LogLevel.Warning, new EventId(1, "WouldRedact"),
            "Redactly would redact {ValuePath} as {DataType} in {SourceCategory}: {SourceStatement}");

    private static readonly Action<ILogger, string, string, string, Exception?> LogFailure =
        LoggerMessage.Define<string, string, string>(LogLevel.Warning, new EventId(2, "CannotInspect"),
            "Redactly could not inspect a log statement in {SourceCategory} because of {ExceptionType}: {SourceStatement}");

    private static readonly Action<ILogger, int, Exception?> LogLimit =
        LoggerMessage.Define<int>(LogLevel.Warning, new EventId(3, "ReportLimit"),
            "Redactly stopped reporting after {MaxFindings} findings");

    private readonly ConcurrentDictionary<(string Category, string Statement, string Path), bool> reported = new();
    private int count;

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

    public void Report(string category, IReadOnlyCollection<KeyValuePair<string, object?>> pairs)
    {
        Report(category, () => FindTemplate(pairs) ?? NoTemplate, () => pairs
            .Where(pair => pair.Key != MessageTemplate.OriginalFormatKey)
            .SelectMany(pair => finder.Find(pair.Key, pair.Value)));
    }

    private static string? FindTemplate(IEnumerable<KeyValuePair<string, object?>> pairs) =>
        pairs.LastOrDefault(pair => pair.Key == MessageTemplate.OriginalFormatKey).Value as string;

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
