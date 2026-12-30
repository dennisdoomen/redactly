using System.Collections;
using System.Collections.ObjectModel;
using Microsoft.Extensions.Logging;

// The specs verify ordinary log statements
#pragma warning disable CA1848, CA1873, CA2254, CA1727, MA0002, CA2000

namespace Redactly.Specs;

public class LogRedactionSpecs
{
    private const string Iban = "NL99IBAN1234567890";

    public class ByPlaceholderName
    {
        [Fact]
        public void A_value_with_a_registered_name_is_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("Invalid {Iban}", Iban);

            // Assert
            log.Message.Should().Be("Invalid NL99***");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void The_name_ignores_casing_and_operators()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{iban} {@IBAN} {$Iban}", Iban, Iban, Iban);

            // Assert
            log.Message.Should().Be("NL99*** NL99*** NL99***");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void All_items_of_a_list_are_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Iban}", new List<string> { Iban, Iban });

            // Assert
            log.Message.Should().Be("NL99***, NL99***");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void A_dictionary_key_counts_as_a_name()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Data}", new Dictionary<string, string> { ["iban"] = Iban, ["other"] = "abc" });

            // Assert
            log.Message.Should().Be("{ iban = NL99***, other = abc }");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void A_key_of_a_dictionary_without_the_non_generic_interface_counts_as_a_name()
        {
            // Arrange
            using var log = new LogCapture();
            var dictionary = new ReadOnlyLookup(new Dictionary<string, string> { ["iban"] = Iban, ["other"] = "abc" });

            // Act
            log.Logger.LogInformation("{Data}", dictionary);

            // Assert
            log.Message.Should().Be("iban = NL99***, other = abc");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void An_unmarked_property_with_a_registered_name_is_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Payment}", new { Iban, Amount = 25 });

            // Assert
            log.Message.Should().Contain("{ Iban = NL99***, Amount = 25 }");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void The_names_of_all_marked_properties_in_an_assembly_can_be_registered()
        {
            // Arrange
            using var log = new LogCapture(builder => builder
                .RedactLogStatements(x => x.RedactPlaceholdersFrom(typeof(Payment).Assembly)));

            // Act
            log.Logger.LogInformation("{Account} {Plain}", Iban, "abc");

            // Assert
            log.Message.Should().Be("NL99*** abc");
        }

        [Fact]
        public void A_registered_name_wins_from_the_names_in_an_assembly()
        {
            // Arrange
            using var log = new LogCapture(builder => builder.RedactLogStatements(x => x
                .RedactPlaceholder("Account", Sensitive.Personal)
                .RedactPlaceholdersFrom(typeof(Payment).Assembly)));

            // Act
            log.Logger.LogInformation("[{Account}]", Iban);

            // Assert
            log.Message.Should().Be("[]");
        }

        [Fact]
        public void An_empty_name_is_not_allowed()
        {
            // Arrange
            var options = new LogRedactionOptions();

            // Act
            Action act = () => options.RedactPlaceholder(" ", Sensitive.Iban);

            // Assert
            act.Should().Throw<ArgumentException>().WithParameterName("name");
        }
    }

    public class ByAttribute
    {
        [Fact]
        public void A_marked_property_is_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Payment} {Count:000}", new Payment(Iban, "abc"), 7);

            // Assert
            log.Message.Should().Be("Payment { Account = NL99***, Plain = abc } 007");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void An_attribute_on_a_record_parameter_is_recognized()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Record}", new MarkedParameter(Iban));

            // Assert
            log.Message.Should().Be("MarkedParameter { Number = NL99*** }");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void A_value_without_a_registered_redactor_is_removed()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Person}", new Person("Jansen"));

            // Assert
            log.Message.Should().Be("Person { Name =  }");
            log.AllOutput.Should().NotContain("Jansen");
        }

        public static TheoryData<object, string> Containers()
        {
            var payment = new Payment(Iban, "abc");
            const string redacted = "Payment { Account = NL99***, Plain = abc }";

            return new TheoryData<object, string>
            {
                { new Order(payment), $"Order {{ Payment = {redacted} }}" },
                { new List<Payment> { payment, payment }, $"{redacted}, {redacted}" },
                { new[] { payment }, redacted },
                { new Batch([payment], new() { ["a"] = payment }), $"Batch {{ Items = [{redacted}], Map = {{ a = {redacted} }} }}" },
                { new Accounts([Iban, Iban]), "Accounts { Numbers = [NL99***, NL99***] }" },
                { (1, payment), $"(1, {redacted})" },
                { new BaseHolder(new Derived(Iban)), "BaseHolder { Value = Derived { Number = NL99*** } }" },
                { new ObjectHolder(payment), $"ObjectHolder {{ Value = {redacted} }}" },
            };
        }

        [Theory]
        [MemberData(nameof(Containers), DisableDiscoveryEnumeration = true)]
        public void Marked_properties_inside_other_objects_are_redacted(object container, string expected)
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Container}", container);

            // Assert
            log.Message.Should().Be(expected);
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void Circular_references_are_shown_as_text()
        {
            // Arrange
            using var log = new LogCapture();
            var node = new Node { Number = Iban };
            node.Next = node;

            // Act
            log.Logger.LogInformation("{Node}", node);

            // Assert
            log.Message.Should().Be("Node { Number = NL99***, Next = [circular] }");
        }

        [Fact]
        public void Deeply_nested_objects_are_cut_off()
        {
            // Arrange
            using var log = new LogCapture();
            var node = new Node { Number = Iban };
            for (int level = 0; level < 10; level++)
            {
                node = new Node { Number = Iban, Next = node };
            }

            // Act
            log.Logger.LogInformation("{Node}", node);

            // Assert
            log.Message.Should().Contain("Next = [max depth]");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void Long_lists_are_cut_off()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Iban}", Enumerable.Repeat(Iban, 150).ToList());

            // Assert
            log.Message.Split(", ").Should().HaveCount(100);
        }

        [Fact]
        public void A_property_that_throws_does_not_break_the_log_statement()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Value}", new ThrowingProperty());

            // Assert
            log.Message.Should().Be("ThrowingProperty { Number = [error] }");
        }

        [Fact]
        public void An_object_without_sensitive_data_is_logged_unchanged()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Custom} {Uri}", new CustomText(), new Uri("http://localhost/path"));

            // Assert
            log.Message.Should().Be("custom! http://localhost/path");
        }
    }

    public class ByMarkingTheValue
    {
        [Fact]
        public void A_marked_value_is_redacted_under_any_name()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("Invalid {Value}", Iban.AsSensitive(Sensitive.Iban));

            // Assert
            log.Message.Should().Be("Invalid NL99***");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void A_marked_value_never_shows_its_content_without_redactly()
        {
            // Arrange
            using var log = new LogCapture(configure: _ => { });

            // Act
            log.Logger.LogInformation("Invalid {Value}", Iban.AsSensitive(Sensitive.Iban));

            // Assert
            log.Message.Should().Be("Invalid ***");
            log.AllOutput.Should().NotContain(Iban);
        }
    }

    public class MessageFormatting
    {
        [Fact]
        public void Escaped_braces_and_null_values_look_the_same_as_without_redaction()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{{a}} {Iban} {Other}", Iban, null);

            // Assert
            log.Message.Should().Be("{a} NL99*** (null)");
        }

        [Fact]
        public void Alignment_is_applied_to_the_redacted_value()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("[{Iban,9}]", Iban);

            // Assert
            log.Message.Should().Be("[  NL99***]");
        }

        [Fact]
        public void A_disabled_level_is_not_logged()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogDebug("{Iban}", Iban);

            // Assert
            log.Messages.Should().BeEmpty();
        }
    }

    public class Scopes
    {
        [Fact]
        public void A_scope_with_a_message_template_is_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            using (log.Logger.BeginScope("Processing {Iban}", Iban))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.Scopes.Should().ContainSingle().Which.Should().StartWith("Processing NL99***");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void A_scope_with_a_dictionary_is_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            using (log.Logger.BeginScope(new Dictionary<string, object?> { ["Iban"] = Iban }))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.Scopes.Should().ContainSingle().Which.Should().Be("Iban: NL99*** <Iban=NL99***>");
        }

        [Fact]
        public void A_scope_with_an_object_is_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            using (log.Logger.BeginScope(new Payment(Iban, "abc")))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.Scopes.Should().ContainSingle().Which.Should().Be("Payment { Account = NL99***, Plain = abc }");
        }
    }

    public class GeneratedMethods
    {
        [Fact]
        public void Values_are_matched_by_name_when_the_parameters_have_another_order()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            GeneratedLogMethods.OtherParameterOrder(log.Logger, "abc", Iban);

            // Assert
            log.Message.Should().Be("First NL99*** then abc");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void A_marked_parameter_is_redacted_without_calling_EnableRedaction()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            GeneratedLogMethods.MarkedParameter(log.Logger, Iban);

            // Assert
            log.Message.Should().Be("Marked NL99***");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void A_method_can_combine_a_marked_parameter_and_a_registered_name()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            GeneratedLogMethods.MarkedAndByName(log.Logger, Iban, Iban);

            // Assert
            log.Message.Should().Be("Mixed NL99*** NL99***");
            log.AllOutput.Should().NotContain(Iban);
        }

        [Fact]
        public void A_defined_message_is_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            GeneratedLogMethods.Defined(log.Logger, Iban, null);

            // Assert
            log.Message.Should().Be("Defined NL99***");
            log.AllOutput.Should().NotContain(Iban);
        }
    }

    public class Registration
    {
        [Fact]
        public void It_can_follow_other_logging_registrations()
        {
            // Arrange
            using var log = new LogCapture(builder => builder
                .EnableRedaction()
                .RedactLogStatements(x => x.RedactPlaceholder("Iban", Sensitive.Iban)));

            // Act
            log.Logger.LogInformation("{Iban}", Iban);

            // Assert
            log.Message.Should().Be("NL99***");
        }

        [Fact]
        public void A_later_registration_that_replaces_the_factory_causes_an_exception()
        {
            // Arrange
            using var log = new LogCapture(builder => builder
                .RedactLogStatements()
                .EnableRedaction());

            // Act
            Func<ILogger> act = () => log.Logger;

            // Assert
            act.Should().Throw<InvalidOperationException>().WithMessage("*after all other logging registrations*");
        }
    }

    /// <summary>
    /// These specs document the cases that the read-me lists as not redacted.
    /// </summary>
    public class KnownLimitations
    {
        [Fact]
        public void Unmarked_text_under_an_unknown_name_is_not_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Value}", Iban);

            // Assert
            log.Message.Should().Be(Iban);
        }

        [Fact]
        public void An_interpolated_string_is_not_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation($"Invalid {Iban}");

            // Assert
            log.Message.Should().Be($"Invalid {Iban}");
        }

        [Fact]
        public void The_message_of_an_exception_is_not_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogError(new InvalidOperationException(Iban), "Failed");

            // Assert
            log.AllOutput.Should().Contain(Iban);
        }

        [Fact]
        public void A_marked_object_is_not_redacted_when_it_is_declared_as_a_type_from_another_assembly()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Holder}", new DisposableHolder(new MarkedDisposable(Iban)));

            // Assert
            log.Message.Should().Contain(Iban);
        }
    }

    private sealed record Payment([property: IbanData] string Account, string Plain);

    private sealed record MarkedParameter([IbanData] string Number);

    private sealed record Person([property: PersonalData] string Name);

    private sealed record Order(Payment Payment);

    private sealed record Batch(List<Payment> Items, Dictionary<string, Payment> Map);

    private sealed record Accounts([property: IbanData] Collection<string> Numbers);

    private record Base;

    private sealed record Derived([property: IbanData] string Number) : Base;

    private sealed record BaseHolder(Base Value);

    private sealed record ObjectHolder(object Value);

    private sealed record DisposableHolder(IDisposable Value);

    private sealed record MarkedDisposable([property: IbanData] string Number) : IDisposable
    {
        public void Dispose()
        {
            // Nothing to dispose
        }
    }

    private sealed class Node
    {
        [IbanData]
        public string? Number { get; set; }

        public Node? Next { get; set; }
    }

    private sealed class ThrowingProperty
    {
        [IbanData]
        public string Number => throw new InvalidOperationException();
    }

    private sealed class CustomText
    {
        public string Value => "abc";

        public override string ToString() => "custom!";
    }

    private sealed class ReadOnlyLookup(Dictionary<string, string> items) : IReadOnlyCollection<KeyValuePair<string, string>>
    {
        public int Count => items.Count;

        public IEnumerator<KeyValuePair<string, string>> GetEnumerator() => items.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
