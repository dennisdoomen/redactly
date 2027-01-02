using System.Collections;
using System.Collections.ObjectModel;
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

    public class ValuesInAScope
    {
        [Fact]
        public void A_value_that_is_added_behind_a_read_only_dictionary_is_redacted()
        {
            // Arrange
            using var log = new LogCapture();
            var source = new Dictionary<string, object?> { ["Name"] = "orders" };

            // Act
            using (log.Logger.BeginScope(new ReadOnlyDictionary<string, object?>(source)))
            {
                source["Iban"] = Iban;
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.Scopes.Should().Equal("Name: orders, Iban: NL99*** <Name=orders; Iban=NL99***>");
        }
    }

    public class ValuesThatChangeWhileTheyAreChecked
    {
        [Fact]
        public void A_property_that_fails_only_once_does_not_show_the_sensitive_value()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Value}", new FailsOnce());

            // Assert
            log.Message.Should().Be("FailsOnce { Latest = [error] }");
        }

        [Fact]
        public void A_custom_text_is_not_shown_after_a_property_has_failed()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Value}", new FailsTwiceWithCustomText());

            // Assert
            log.Message.Should().Be(typeof(FailsTwiceWithCustomText).ToString());
        }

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

    private record Payment
    {
        [IbanData]
        public string? Account { get; set; }

        public decimal Amount { get; set; } = 25;
    }

    private sealed record FailsOnce
    {
        private int reads;

        public Payment Latest => reads++ == 0
            ? throw new InvalidOperationException()
            : new Payment { Account = ChangingValueSpecs.Iban };
    }

    private sealed class FailsTwiceWithCustomText
    {
        public Payment Latest => throw new InvalidOperationException();

        public override string ToString() => ChangingValueSpecs.Iban;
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
