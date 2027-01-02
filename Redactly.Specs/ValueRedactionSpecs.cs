using System.Collections;
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Emit;
using Microsoft.Extensions.Logging;

// The specs verify ordinary log statements
#pragma warning disable CA1848, CA1873, CA2254, CA1727, CA1812, CA1051, CA1819, SA1401, MA0002, S1104

namespace Redactly.Specs;

public class ValueRedactionSpecs
{
    private const string Iban = "NL99IBAN1234567890";

    public class ObjectsThatHideTheirProperties
    {
        [Fact]
        public void A_class_does_not_show_properties_that_were_never_logged_before()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{User}", new User { Iban = Iban, Password = "hidden" });

            // Assert
            log.Message.Should().Be(typeof(User).ToString());
        }

        [Fact]
        public void A_custom_text_is_not_shown_because_it_can_contain_the_sensitive_value()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Record}", new RecordWithCustomText(Iban, "hidden"));

            // Assert
            log.Message.Should().Be(typeof(RecordWithCustomText).ToString());
        }

        [Fact]
        public void A_record_that_chooses_what_it_prints_does_not_show_the_other_properties()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Record}", new RecordWithCustomMembers(Iban, "hidden"));

            // Assert
            log.Message.Should().Be(typeof(RecordWithCustomMembers).ToString());
        }

        [Fact]
        public void A_custom_text_of_a_derived_record_does_not_show_the_other_properties()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Record}", new DerivedRecordWithCustomText(Iban, "hidden"));

            // Assert
            log.Message.Should().Be(typeof(DerivedRecordWithCustomText).ToString());
        }

        [Fact]
        public void A_derived_record_that_chooses_what_it_prints_does_not_show_the_other_properties()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Record}", new DerivedRecordWithCustomMembers(Iban, "hidden"));

            // Assert
            log.Message.Should().Be(typeof(DerivedRecordWithCustomMembers).ToString());
        }

        [Fact]
        public void The_destructuring_operator_shows_all_properties()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{@User}", new User { Iban = Iban, Password = "visible", Tags = ["a", "b"] });

            // Assert
            log.Message.Should().Be("User { Iban = NL99***, Password = visible, Tags = [a, b] }");
        }

        [Fact]
        public void A_query_inside_an_object_is_not_executed()
        {
            // Arrange
            using var log = new LogCapture();
            int reads = 0;
            IEnumerable<Payment> query = Enumerable.Range(0, 1).Select(_ =>
            {
                reads++;
                return new Payment(Iban);
            });

            // Act
            log.Logger.LogInformation("{Holder}", new QueryHolder(query));

            // Assert
            reads.Should().Be(0);
            log.AllOutput.Should().NotContain(Iban);
        }
    }

    public class Queries
    {
        [Fact]
        public void A_query_that_is_logged_directly_is_read_once_and_redacted()
        {
            // Arrange
            using var log = new LogCapture();
            int reads = 0;
            IEnumerable<Payment> query = Enumerable.Range(0, 1).Select(_ =>
            {
                reads++;
                return new Payment(Iban);
            });

            // Act
            log.Logger.LogInformation("{Payments}", query);

            // Assert
            reads.Should().Be(1);
            log.Message.Should().Be("Payment { Account = NL99*** }");
        }
    }

    public class DataWithoutSensitiveValues
    {
        [Fact]
        public void An_object_keeps_its_own_text_when_only_a_subtype_is_sensitive()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Animal} {Dog}", new Animal(), new Dog { Iban = Iban });

            // Assert
            log.Message.Should().Be($"animal! {typeof(Dog)}");
        }

        [Fact]
        public void An_object_keeps_its_own_text_when_the_sensitive_property_is_empty()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Dog}", new Dog());

            // Assert
            log.Message.Should().Be("animal!");
        }

        [Fact]
        public void A_dictionary_as_the_state_of_a_log_entry_keeps_its_message()
        {
            // Arrange
            using var log = new LogCapture();
            var state = new Dictionary<string, object?> { ["Name"] = "orders" };

            // Act
            log.Logger.Log(LogLevel.Information, new EventId(1), state, null, (_, _) => "custom message");

            // Assert
            log.Message.Should().Be("custom message");
        }

        [Fact]
        public void A_scope_with_texts_keeps_its_own_text_values_and_size()
        {
            // Arrange
            using var log = new LogCapture();
            var state = new Dictionary<string, string> { ["Name"] = "orders" };

            // Act
            using (log.Logger.BeginScope(state))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.Scopes.Should().Equal($"{state}");

            IReadOnlyCollection<KeyValuePair<string, string>> scope = log.ScopeStates.Should().ContainSingle()
                .Which.Should().BeAssignableTo<IReadOnlyCollection<KeyValuePair<string, string>>>().Subject;

            scope.Count.Should().Be(1);
            scope.Should().Equal(state);
        }

        [Fact]
        public void A_text_or_object_as_the_state_keeps_its_own_text()
        {
            // Arrange
            using var log = new LogCapture();
            var holder = new Holder("abc");

            // Act
            using (log.Logger.BeginScope<object>("text"))
            using (log.Logger.BeginScope(holder))
            {
                log.Logger.Log(LogLevel.Information, new EventId(1), "text", null, (state, _) => $"{state}!");
            }

            // Assert
            log.ScopeStates.Should().Equal("text", "Holder { Value = abc }");
            log.Message.Should().Be("text!");
        }

        [Fact]
        public void A_changeable_scope_keeps_its_own_text_and_size()
        {
            // Arrange
            using var log = new LogCapture();
            var state = new Dictionary<string, object?> { ["Name"] = "orders", ["Number"] = 12 };

            // Act
            using (log.Logger.BeginScope(state))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.ScopeStates.Should().ContainSingle().Which.Should()
                .BeAssignableTo<IReadOnlyCollection<KeyValuePair<string, object?>>>().Which.Count.Should().Be(2);

            log.Scopes.Should().Equal($"{state} <Name=orders; Number=12>");
        }
    }

    public class ScopesWithNames
    {
        [Fact]
        public void The_value_of_a_dictionary_with_texts_is_redacted_and_stays_structured()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            using (log.Logger.BeginScope(new Dictionary<string, string> { ["Iban"] = Iban, ["Name"] = "orders" }))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.Scopes.Should().Equal("Iban: NL99***, Name: orders <Iban=NL99***; Name=orders>");
        }

        [Fact]
        public void A_tuple_with_a_name_and_a_value_is_redacted_and_stays_a_tuple()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            using (log.Logger.BeginScope(("Iban", (object?)Iban)))
            using (log.Logger.BeginScope(("Iban", Iban)))
            using (log.Logger.BeginScope(("Name", (object?)"orders")))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.ScopeStates.Should().Equal(("Iban", (object?)"NL99***"), "(Iban, NL99***)", ("Name", (object?)"orders"));
        }

        [Fact]
        public void A_value_that_is_added_after_the_scope_started_is_redacted()
        {
            // Arrange
            using var log = new LogCapture();
            var state = new Dictionary<string, object?> { ["Name"] = "orders" };

            // Act
            using (log.Logger.BeginScope(state))
            {
                state["Iban"] = Iban;
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.Scopes.Should().Equal("Name: orders, Iban: NL99*** <Name=orders; Iban=NL99***>");
        }
    }

    public class ItemsAndKeys
    {
        [Fact]
        public void The_keys_of_a_marked_dictionary_are_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Iban}", new Dictionary<string, int> { [Iban] = 12 });

            // Assert
            log.Message.Should().Be("{ NL99*** = 12*** }");
        }

        [Fact]
        public void A_key_with_a_marked_property_is_redacted()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Counts}", new Dictionary<Payment, int> { [new Payment(Iban)] = 12 });

            // Assert
            log.Message.Should().Be("{ Payment { Account = NL99*** } = 12 }");
            log.AllOutput.Should().NotContain(Iban);
        }

        public static TheoryData<object, string> SingleValues() => new()
        {
            { Iban.ToCharArray(), "NL99***" },
            { Iban.ToList(), "NL99***" },
            { new byte[] { 0x12, 0x34, 0x56 }, "1234***" },
            { new DocumentNode(Iban), "NL99***" },
        };

        [Theory]
        [MemberData(nameof(SingleValues), DisableDiscoveryEnumeration = true)]
        public void Characters_bytes_and_document_nodes_are_redacted_as_one_value(object value, string expected)
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Iban}", value);

            // Assert
            log.Message.Should().Be(expected);
        }

        [Fact]
        public void The_names_in_a_document_are_recognized()
        {
            // Arrange
            using var log = new LogCapture();
            var document = new Document { ["Iban"] = new DocumentNode(Iban), ["Name"] = new DocumentNode("orders") };

            // Act
            log.Logger.LogInformation("{Body}", document);

            // Assert
            log.Message.Should().Be("Iban = NL99***, Name = orders");
        }

        [Fact]
        public void The_names_in_a_list_of_documents_are_recognized()
        {
            // Arrange
            using var log = new LogCapture();
            var documents = new List<DocumentNode> { new Document { ["Iban"] = new DocumentNode(Iban) } };

            // Act
            log.Logger.LogInformation("{Body}", documents);

            // Assert
            log.Message.Should().Be("[Iban = NL99***]");
        }

        [Fact]
        public void A_name_after_the_maximum_number_of_items_is_not_logged()
        {
            // Arrange
            using var log = new LogCapture();
            Dictionary<string, string> values = Enumerable.Range(0, 100).ToDictionary(index => $"Key{index}", _ => "abc");
            values["Iban"] = Iban;

            // Act
            log.Logger.LogInformation("{Values}", values);

            // Assert
            log.AllOutput.Should().Contain("Key99").And.NotContain(Iban);
        }
    }

    public class Failures
    {
        public static TheoryData<object> FailingValues() =>
        [
            new Holder(new FailingCollection()),
            new Holder(default(ImmutableArray<Payment>)),
            new SpanHolder(),
        ];

        [Theory]
        [MemberData(nameof(FailingValues), DisableDiscoveryEnumeration = true)]
        public void A_value_that_cannot_be_read_does_not_break_the_application(object value)
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{@Value}", value);

            // Assert
            log.Message.Should().Contain("[error]");
        }

        [Fact]
        public void A_state_that_cannot_be_read_does_not_break_the_application()
        {
            // Arrange
            using var log = new LogCapture();
            IEnumerable<KeyValuePair<string, object?>> state = Enumerable.Range(0, 1)
                .Select(KeyValuePair<string, object?> (_) => throw new InvalidOperationException());

            // Act
            log.Logger.Log(LogLevel.Information, new EventId(1), state, null, (_, _) => "text");

            // Assert
            log.Message.Should().Be("[error]");
        }

        [Fact]
        public void An_assembly_with_a_type_that_cannot_be_loaded_does_not_break_the_application()
        {
            // Arrange
            using var log = new LogCapture(builder => builder
                .RedactLogStatements(x => x.RedactNamesOfMarkedProperties(new IncompleteAssembly())));

            // Act
            log.Logger.LogInformation("{Account}", Iban);

            // Assert
            log.Message.Should().Be("NL99***");
        }

        [Fact]
        public void A_failing_property_without_a_mark_is_shown_as_an_error()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{@Value}", new PartlyFailing { Iban = Iban });

            // Assert
            log.Message.Should().Be("PartlyFailing { Iban = NL99***, Other = [error] }");
        }

        [Fact]
        public void A_failing_redactor_does_not_break_the_application()
        {
            // Arrange
            using var log = new LogCapture(configureRedaction: x => x.SetRedactor<FailingRedactor>(Sensitive.Iban));

            // Act
            log.Logger.LogInformation("{Iban}", Iban);

            // Assert
            log.Message.Should().Be("[error]");
        }

        [Fact]
        public void Objects_that_all_refer_to_each_other_do_not_lead_to_a_huge_message()
        {
            // Arrange
            using var log = new LogCapture();
            var nodes = Enumerable.Range(0, 20).Select(_ => new GraphNode { Iban = Iban }).ToList();
            nodes.ForEach(node => node.Others.AddRange(nodes));

            // Act
            log.Logger.LogInformation("{@Node}", nodes[0]);

            // Assert
            log.Message.Should().Contain("[max size]");
            log.Message.Length.Should().BeLessThan(500_000);
        }

        [Fact]
        public void A_long_chain_of_types_does_not_crash_the_application()
        {
            // Arrange
            using var log = new LogCapture();
            object value = CreateChainOfTypes(length: 3000);

            // Act
            log.Logger.LogInformation("{Value}", value);

            // Assert
            log.Messages.Should().ContainSingle();
        }

        /// <summary>
        /// Creates an instance of a class with a field of a second class, which has a field of a third class, and so on.
        /// </summary>
        private static object CreateChainOfTypes(int length)
        {
            ModuleBuilder module = AssemblyBuilder
                .DefineDynamicAssembly(new AssemblyName("Chain"), AssemblyBuilderAccess.Run)
                .DefineDynamicModule("Chain");

            Type next = typeof(int);
            for (int index = 0; index < length; index++)
            {
                TypeBuilder type = module.DefineType($"Type{index}", TypeAttributes.Public | TypeAttributes.Sealed);
                type.DefineField("Next", next, FieldAttributes.Public);
                next = type.CreateType();
            }

            return Activator.CreateInstance(next)!;
        }
    }

    public class Marks
    {
        [Fact]
        public void A_public_field_can_be_marked()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{@Value}", new FieldHolder { Number = Iban });

            // Assert
            log.Message.Should().Be("FieldHolder { Number = NL99*** }");
        }

        [Fact]
        public void An_attribute_on_the_property_of_an_interface_applies_to_its_implementations()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{Value}", new Account(Iban));

            // Assert
            log.Message.Should().Be("Account { Number = NL99*** }");
        }

        [Fact]
        public void An_attribute_on_an_ordinary_constructor_parameter_applies_to_the_property()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{@Value}", new Invoice(Iban));

            // Assert
            log.Message.Should().Be("Invoice { Number = NL99*** }");
        }

        [Fact]
        public void A_rule_applies_to_an_inherited_property()
        {
            // Arrange
            using var log = new LogCapture(
                builder => builder.RedactLogStatements(x => x.RedactProperty<Child>(child => child.Code, Sensitive.Iban)));

            // Act
            log.Logger.LogInformation("{Child} {Parent}", new Child(Iban), new Parent("abc"));

            // Assert
            log.Message.Should().Be("Child { Code = NL99*** } Parent { Code = abc }");
        }

        [Fact]
        public void A_registered_name_can_start_with_an_operator()
        {
            // Arrange
            using var log = new LogCapture(builder => builder.RedactLogStatements(x => x.RedactName("@Code", Sensitive.Iban)));

            // Act
            log.Logger.LogInformation("{Code}", Iban);

            // Assert
            log.Message.Should().Be("NL99***");
        }

        [Fact]
        public void A_registered_name_is_recognized_after_the_name_of_a_parameter()
        {
            // Arrange
            using var log = new LogCapture();

            // Act
            log.Logger.LogInformation("{payment.Iban}", Iban);

            // Assert
            log.Message.Should().Be("NL99***");
        }
    }

    private sealed class User
    {
        public string? Iban { get; set; }

        public string? Password { get; set; }

        public string[] Tags { get; set; } = [];

        public override string ToString() => "user!";
    }

    private sealed record RecordWithCustomText(string Iban, string Password)
    {
        public override string ToString() => $"{Iban}";
    }

    private sealed record RecordWithCustomMembers(string Iban, string Password)
    {
        private bool PrintMembers(System.Text.StringBuilder builder) => builder.Append(Iban).Length > 0;
    }

    private record BaseRecord(string Iban);

    private sealed record DerivedRecordWithCustomText(string Iban, string Password) : BaseRecord(Iban)
    {
        public override string ToString() => $"{Iban}";
    }

    private sealed record DerivedRecordWithCustomMembers(string Iban, string Password) : BaseRecord(Iban)
    {
        protected override bool PrintMembers(System.Text.StringBuilder builder) => builder.Append(Iban).Length > 0;
    }

    private sealed record Payment([property: IbanData] string Account);

    private sealed record QueryHolder(IEnumerable<Payment> Payments);

    private sealed record Holder(object Value);

    private class Animal
    {
        public override string ToString() => "animal!";
    }

    private sealed class Dog : Animal
    {
        public string? Iban { get; set; }
    }

    private sealed class SpanHolder
    {
        [IbanData]
        public ReadOnlySpan<char> Number => Iban;
    }

    private sealed class PartlyFailing
    {
        public string? Iban { get; set; }

        public string Other => throw new InvalidOperationException();
    }

    /// <summary>
    /// Behaves like an assembly that depends on another assembly that is not available.
    /// </summary>
    private sealed class IncompleteAssembly : Assembly
    {
        public override Type[] GetTypes() =>
            throw new ReflectionTypeLoadException([typeof(Payment), null], [new FileNotFoundException()]);
    }

    private sealed class GraphNode
    {
        public string? Iban { get; set; }

        public List<GraphNode> Others { get; } = [];
    }

    private sealed class FieldHolder
    {
        [IbanData]
        public string? Number;
    }

    private interface IAccount
    {
        [IbanData]
        string Number { get; }
    }

    private sealed record Account(string Number) : IAccount;

    private sealed class Invoice([IbanData] string number)
    {
        public string Number { get; } = number;
    }

    private record Parent(string Code);

    private sealed record Child(string Code) : Parent(Code);

    internal sealed class FailingRedactor : Microsoft.Extensions.Compliance.Redaction.Redactor
    {
        public override int GetRedactedLength(ReadOnlySpan<char> input) => throw new InvalidOperationException();

        public override int Redact(ReadOnlySpan<char> source, Span<char> destination) => throw new InvalidOperationException();
    }

    private sealed class FailingCollection : IReadOnlyCollection<Payment>
    {
        public int Count => 1;

        public IEnumerator<Payment> GetEnumerator() => throw new InvalidOperationException();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>
    /// Has the same structure as the types of Newtonsoft.Json, where each value is a sequence of its own type.
    /// </summary>
    private class DocumentNode(string? text) : IEnumerable<DocumentNode>
    {
        public virtual IEnumerator<DocumentNode> GetEnumerator() => Enumerable.Empty<DocumentNode>().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public override string? ToString() => text;
    }

    private sealed class Document() : DocumentNode(null), IEnumerable<KeyValuePair<string, DocumentNode>>
    {
        private readonly Dictionary<string, DocumentNode> nodes = [];

        public DocumentNode this[string name]
        {
            set => nodes[name] = value;
        }

        public override IEnumerator<DocumentNode> GetEnumerator() => nodes.Values.GetEnumerator();

        IEnumerator<KeyValuePair<string, DocumentNode>> IEnumerable<KeyValuePair<string, DocumentNode>>.GetEnumerator() =>
            nodes.GetEnumerator();
    }
}
