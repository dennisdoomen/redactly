using System.Collections;
using Microsoft.Extensions.Logging;

// The specs verify ordinary log statements
#pragma warning disable CA1848, CA1873, CA2254, CA1727, CA1812, CA1819, MA0002

namespace Redactly.Specs;

/// <summary>
/// Values that did not contain sensitive data when they were logged, but that do when a log provider reads them.
/// </summary>
public class ChangingValueSpecs
{
    private const string Iban = "NL99IBAN1234567890";

    public class ValuesThatChangeWhileTheyAreChecked
    {
        [Fact]
        public void A_state_that_changes_while_it_is_read_is_still_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.Log(LogLevel.Information, new EventId(1), new ChangingState(), null, (_, _) => "text");

            // Assert
            log.AllOutput.Should().Contain("NL99***").And.NotContain(Iban);
        }
    }

    /// <summary>
    /// Behaves like a list that another thread changes directly after an item was read for the first time.
    /// </summary>
    private sealed class ChangingState : IReadOnlyList<KeyValuePair<string, object?>>
    {
        private readonly bool[] wasRead = new bool[3];

        public int Count => wasRead.Length;

        public KeyValuePair<string, object?> this[int index]
        {
            get
            {
                object? value = index == 1 || wasRead[index] == (index == 0) ? Iban : null;
                wasRead[index] = true;
                return KeyValuePair.Create("Iban", value);
            }
        }

        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() =>
            Enumerable.Range(0, Count).Select(index => this[index]).GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
