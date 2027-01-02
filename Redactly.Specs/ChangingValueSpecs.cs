using System.Collections;
using System.Collections.ObjectModel;
using Microsoft.Extensions.DependencyInjection;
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
        public void An_object_that_is_filled_during_the_scope_does_not_show_the_sensitive_value()
        {
            // Arrange
            using var log = new LogCapture();
            var payment = new Payment();

            // Act
            using (log.Logger.BeginScope("Processing {Payment}", payment))
            {
                payment.Account = Iban;
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.Scopes.Should().ContainSingle().Which.Should().StartWith("Processing Payment { Account = , Amount = 25 }");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void An_object_as_the_scope_itself_does_not_show_the_sensitive_value()
        {
            // Arrange
            using var log = new LogCapture();
            var payment = new Payment();

            // Act
            using (log.Logger.BeginScope(payment))
            {
                payment.Account = Iban;
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.Scopes.Should().Equal("Payment { Account = , Amount = 25 }");
        }

        [Fact]
        public void A_value_that_is_added_to_a_dictionary_with_texts_is_redacted()
        {
            // Arrange
            using var log = new LogCapture();
            var state = new Dictionary<string, string> { ["Name"] = "orders" };

            // Act
            using (log.Logger.BeginScope(state))
            {
                state["Iban"] = Iban;
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.ScopeStates.Should().ContainSingle()
                .Which.Should().BeAssignableTo<IReadOnlyCollection<KeyValuePair<string, string?>>>()
                .Which.Should().Equal(KeyValuePair.Create("Name", (string?)"orders"), KeyValuePair.Create("Iban", (string?)"NL99***"));
        }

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

    public class ValuesThatChangeBetweenTwoProviders
    {
        public static TheoryData<object, Action<object>> Values() => new()
        {
            { new Payment(), value => ((Payment)value).Account = Iban },
            { new CustomText(), value => ((CustomText)value).Iban = Iban },
            { new List<Payment>(), value => ((List<Payment>)value).Add(new Payment { Account = Iban }) },
            { new List<object> { new Payment() }, value => ((Payment)((List<object>)value)[0]).Account = Iban },
            { new Dictionary<string, object>(), value => ((Dictionary<string, object>)value)["Iban"] = Iban },
            { new Hashtable(), value => ((Hashtable)value)["Iban"] = Iban },
            { (new Payment(), 12), value => (((Payment, int))value).Item1.Account = Iban },
            { new { Payment = new Payment() }, value => GetPayment(value).Account = Iban },
            { KeyValuePair.Create("key", new Payment()), value => ((KeyValuePair<string, Payment>)value).Value.Account = Iban },
        };

        [Theory]
        [MemberData(nameof(Values), DisableDiscoveryEnumeration = true)]
        public void The_second_provider_does_not_receive_the_sensitive_value(object value, Action<object> change)
        {
            // Arrange
            using var first = new Provider(() => change(value));
            using var second = new Provider();
            using ServiceProvider services = CreateServices(first, second);

            // Act
            services.GetRequiredService<ILogger<Provider>>().LogInformation("{Value}", value);

            // Assert
            second.Output.Should().ContainSingle().Which.Should().NotContain(Iban);
        }

        [Fact]
        public void A_state_with_its_own_message_does_not_show_the_sensitive_value()
        {
            // Arrange
            var state = new Dictionary<string, object?> { ["Name"] = "orders" };
            using var first = new Provider(() => state["Iban"] = Iban);
            using var second = new Provider();
            using ServiceProvider services = CreateServices(first, second);

            // Act
            services.GetRequiredService<ILogger<Provider>>().Log(LogLevel.Information, new EventId(1), state, null,
                (pairs, _) => string.Join(" and ", pairs.Values));

            // Assert
            second.Output.Should().Equal("orders <Name=orders>");
        }

        private static Payment GetPayment(object anonymous) =>
            (Payment)anonymous.GetType().GetProperty("Payment")!.GetValue(anonymous)!;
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
        public void A_custom_text_is_not_shown_when_the_value_became_sensitive_in_the_meantime()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Value}", new FilledByItsText());

            // Assert
            log.Message.Should().Be(typeof(FilledByItsText).ToString());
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

    public class TextOfValuesWithoutSensitiveData
    {
        public static TheoryData<object> Values() =>
        [
            new Payment(),
            new Payment { Amount = 12.5m },
            new DerivedPayment { Note = "abc" },
            new PaymentWithOverride { Remark = "abc" },
            new RecordWithField { Value = 1 },
            new RecordWithHiddenProperty { Amount = 1 },
            new RecordWithPrivateGetter { Secret = "abc" },
            new RecordWithIndexer { Value = 1 },
            new Wrapper<object?>(null),
            new Wrapper<object?>(12.5),
            new Wrapper<object?>(new List<object> { 1, "a" }),
            new Wrapper<object?>(new Payment()),
            new CustomText(),
            new { Value = (object)12.5, Payment = new Payment() },
            new List<object?> { 1, "a", null, 2.5, new Payment(), new List<object> { 1 }, new CustomText() },
            new object?[] { 1, null, KeyValuePair.Create("a", (object)1) },
            new Dictionary<string, object?> { ["a"] = 1, ["b"] = null, ["c"] = new Payment() },
            new Hashtable { ["a"] = 1 },
            new ArrayList { 1, new Payment() },
            new NamedList { 1, 2 },
            (1, new Payment(), (object?)null),
            Tuple.Create("a", (object)2.5),
            KeyValuePair.Create("a", (object)2.5),
            new ClassWithoutText { Value = 1 },
            new ClassWithEmptyText { Value = 1 },
            new Price(),
            new Wrapper<object?>(new Price()),
            new List<object> { new Price() },
            new Dictionary<string, object> { ["a"] = new Price() },
            (new Price(), 1),
        ];

        [Theory]
        [MemberData(nameof(Values), DisableDiscoveryEnumeration = true)]
        public void The_text_is_the_same_as_without_redaction(object value)
        {
            // Arrange
            using var log = new LogCapture();
            using var plain = new LogCapture(_ => { });

            // Act
            foreach (LogCapture capture in new[] { log, plain })
            {
                using (capture.Logger.BeginScope(value))
                using (capture.Logger.BeginScope("For {Value}", value))
                {
                    capture.Logger.LogInformation("{Value}", value);
                    GeneratedLogMethods.AnyValue(capture.Logger, value);
                }
            }

            // Assert
            log.Messages.Should().Equal(plain.Messages);
            log.Scopes.Should().Equal(plain.Scopes);
        }

        [Fact]
        public void The_format_in_the_message_template_is_still_used()
        {
            // Arrange
            using var log = new LogCapture();
            using var plain = new LogCapture(_ => { });

            // Act
            foreach (LogCapture capture in new[] { log, plain })
            {
                using (capture.Logger.BeginScope("For {Price:short}", new Price()))
                {
                    capture.Logger.LogInformation("{Price:long} or {Price,12:short} or {Price}", new Price(), new Price(), new Price());
                    GeneratedLogMethods.ValueWithFormat(capture.Logger, new Price());
                }
            }

            // Assert
            plain.Messages[0].Should().Be("1.5 as long or 1.5 as short or 1.5 as ");
            log.Messages.Should().Equal(plain.Messages);
            log.Scopes.Should().Equal(plain.Scopes);
        }

        [Fact]
        public void The_format_is_still_used_next_to_a_redacted_value()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Price:short} from {Iban}", new Price(), Iban);

            // Assert
            log.Message.Should().Be("1.5 as short from NL99***");
        }

        [Fact]
        public void A_provider_can_read_the_value_without_the_format()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            using (log.Logger.BeginScope("For {Price:short}", new Price()))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.ScopeStates.Should().ContainSingle()
                .Which.Should().BeAssignableTo<IReadOnlyList<KeyValuePair<string, object?>>>()
                .Which[0].Value!.ToString().Should().Be("1.5 as ");
        }

        [Fact]
        public void A_format_that_shows_a_new_sensitive_value_is_not_used()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Price:iban}", new Price());

            // Assert
            log.Message.Should().EndWith("Price");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void The_message_of_a_custom_formatter_is_kept_for_an_object()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.Log(LogLevel.Information, new EventId(1), new Payment(), null, (payment, _) => $"paid {payment.Amount}");

            // Assert
            log.Message.Should().Be("paid 25");
        }

        [Fact]
        public void A_provider_can_read_the_values_as_plain_collections()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            using (log.Logger.BeginScope(new Dictionary<string, object?> { ["Name"] = "orders" }))
            using (log.Logger.BeginScope(new Dictionary<string, string?> { ["Name"] = null }))
            using (log.Logger.BeginScope("For {Value}", new List<object> { 1, "a" }))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.ScopeStates.SelectMany(ReadPlain).Should().Equal(
                KeyValuePair.Create("Name", (object?)"orders"),
                KeyValuePair.Create("Name", (string?)null),
                1, "a",
                KeyValuePair.Create("{OriginalFormat}", (object?)"For {Value}"));
        }

        /// <summary>
        /// Reads a collection in the same way as a provider that doesn't know its type, including the collections inside it.
        /// </summary>
        private static IEnumerable<object?> ReadPlain(object? collection)
        {
            foreach (object? item in (IEnumerable)collection!)
            {
                if (item is KeyValuePair<string, object?> { Value: IEnumerable nested and not string })
                {
                    foreach (object? nestedItem in nested)
                    {
                        yield return nestedItem;
                    }
                }
                else
                {
                    yield return item;
                }
            }
        }
    }

    public class ScopesWithTheirOwnText
    {
        [Fact]
        public void A_scope_without_sensitive_data_keeps_its_own_text()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            using (log.Logger.BeginScope(new CustomScope(new Payment())))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.Scopes.Should().Equal("custom scope <Value=Payment { Account = , Amount = 25 }>");
        }

        [Fact]
        public void A_scope_with_sensitive_data_does_not_show_its_own_text()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            using (log.Logger.BeginScope(new CustomScope(new Payment { Account = Iban })))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.Scopes.Should().ContainSingle().Which.Should().StartWith("Value: Payment { Account = NL99***, Amount = 25 }");
        }

        [Fact]
        public void A_text_that_makes_the_scope_sensitive_is_not_shown()
        {
            // Arrange
            using var log = new LogCapture();
            var payment = new Payment();

            // Act
            using (log.Logger.BeginScope(new CustomScope(payment, () => payment.Account = Iban)))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.AllOutput.Should().Contain("NL99***").And.NotContain(Iban);
        }

        [Fact]
        public void A_text_that_fails_does_not_break_the_application()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            using (log.Logger.BeginScope(new CustomScope(new Payment(), () => throw new InvalidOperationException())))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.Scopes.Should().Equal("[error]");
        }
    }

    private static ServiceProvider CreateServices(params Provider[] providers) => new ServiceCollection()
        .AddLogging(builder =>
        {
            foreach (Provider provider in providers)
            {
                builder.AddProvider(provider);
            }

            builder.RedactLogStatements(x => x.RedactName("Iban", Sensitive.Iban));
        })
        .BuildServiceProvider();

    private record Payment
    {
        [IbanData]
        public string? Account { get; set; }

        public decimal Amount { get; set; } = 25;
    }

    private sealed record DerivedPayment : Payment
    {
        public string? Note { get; set; }
    }

    private record PaymentWithRemark
    {
        public virtual string? Remark { get; set; }

        [IbanData]
        public string? Account { get; set; }
    }

    private sealed record PaymentWithOverride : PaymentWithRemark
    {
        public decimal Amount { get; set; } = 25;

        public override string? Remark { get; set; }

        public string this[int index] => $"{index}";
    }

    private sealed record Wrapper<T>(T Value);

    private sealed class CustomText
    {
        public string? Iban { get; set; }

        public override string ToString() => $"custom {Iban}";
    }

    private sealed class ClassWithoutText
    {
        public object? Value { get; set; }
    }

    private sealed class ClassWithEmptyText
    {
        public object? Value { get; set; }

        public override string? ToString() => null;
    }

    private sealed record RecordWithField
    {
        public object? Value;

        public string? Iban { get; set; }
    }

    private sealed record RecordWithHiddenProperty : Payment
    {
        public new int Amount { get; set; }
    }

    private sealed record RecordWithPrivateGetter
    {
        public object? Secret { private get; set; }

        public object? Value { get; set; }
    }

    private sealed record RecordWithIndexer
    {
        public object? Value { get; set; }

        public object this[int index] => index;
    }

    private sealed class Price : IFormattable
    {
        public string? Iban { get; private set; }

        public override string ToString() => ToString(format: null, formatProvider: null);

        public string ToString(string? format, IFormatProvider? formatProvider) => format == "iban"
            ? Iban = ChangingValueSpecs.Iban
            : string.Format(formatProvider, "{0} as {1}", 1.5, format);
    }

    private sealed class NamedList : List<object>
    {
        public override string ToString() => "named list";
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

    private sealed class FilledByItsText
    {
        public string? Iban { get; private set; }

        public override string ToString() => Iban = ChangingValueSpecs.Iban;
    }

    private sealed class CustomScope(Payment payment, Action? beforeText = null) : IReadOnlyList<KeyValuePair<string, object?>>
    {
        public int Count => 1;

        public KeyValuePair<string, object?> this[int index] => KeyValuePair.Create("Value", (object?)payment);

        public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
        {
            yield return this[0];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public override string ToString()
        {
            beforeText?.Invoke();
            return "custom scope";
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

    private sealed class Provider(Action? afterLogging = null) : ILoggerProvider, ILogger
    {
        public List<string> Output { get; } = [];

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            afterLogging?.Invoke();
            var pairs = (IEnumerable<KeyValuePair<string, object?>>)state!;
            string values = string.Join("; ", pairs.Where(pair => pair.Key != "{OriginalFormat}").Select(pair => $"{pair.Key}={pair.Value}"));
            Output.Add($"{formatter(state, exception)} <{values}>");
        }

        public void Dispose()
        {
            // Nothing to dispose
        }
    }
}
