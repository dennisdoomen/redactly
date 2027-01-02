using System.Net;
using System.Reflection;
using Microsoft.Extensions.Compliance.Classification;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// The specs verify ordinary log statements
#pragma warning disable CA1848, CA1873, CA2254, CA1812

namespace Redactly.Specs;

public class PersonalDataSpecs
{
    private const string Secret = "secret-value";

    private static LogCapture CapturePersonalData(Action<LogRedactionOptions>? configure = null) => new(
        builder => builder.RedactLogStatements(x =>
        {
            x.RedactPersonalData();
            configure?.Invoke(x);
        }),
        redaction => redaction.SetFallbackRedactor<MarkingRedactor>());

    public class BuiltInNames
    {
        [Fact]
        public void One_line_is_enough_to_remove_personal_data()
        {
            // Arrange
            var services = new ServiceCollection();
            services.AddLogging(builder => builder.RedactLogStatements(x => x.RedactPersonalData()));
            using ServiceProvider provider = services.BuildServiceProvider();
            using var output = new StringWriter();
            using var loggerProvider = new WriterProvider(output);
            provider.GetRequiredService<ILoggerFactory>().AddProvider(loggerProvider);

            // Act
            provider.GetRequiredService<ILogger<BuiltInNames>>().LogInformation("Sent to [{Email}]", Secret);

            // Assert
            output.ToString().Should().Be("Sent to []");
        }

        [Theory]
        [InlineData("Email")]
        [InlineData("email_address")]
        [InlineData("CUSTOMER_EMAIL")]
        [InlineData("customerEmail")]
        [InlineData("Customer.E-mail")]
        [InlineData("Emails")]
        [InlineData("EMAILS")]
        [InlineData("Email1")]
        [InlineData("phone_2")]
        [InlineData("@Email")]
        [InlineData("IBAN")]
        [InlineData("DebtorIBAN")]
        [InlineData("IBANNumber")]
        [InlineData("ClientIPAddress")]
        [InlineData("RemoteIp")]
        [InlineData("DateOfBirth")]
        [InlineData("LastName")]
        [InlineData("Diagnosis")]
        [InlineData("geboortedatum")]
        [InlineData("Burgerservicenummer")]
        [InlineData("Postleitzahl")]
        [InlineData("prénom")]
        public void A_name_that_ends_with_personal_data_is_redacted(string name)
        {
            // Arrange
            using LogCapture log = CapturePersonalData();

            // Act
            log.Logger.LogInformation("{" + name + "}", Secret);

            // Assert
            log.Message.Should().Be("[redacted]");
            log.AllOutput.Should().NotContain(Secret);
        }

        [Theory]
        [InlineData("Name")]
        [InlineData("ProductName")]
        [InlineData("Address")]
        [InlineData("BaseAddress")]
        [InlineData("UserId")]
        [InlineData("EmailCount")]
        [InlineData("EmailConfirmed")]
        [InlineData("HasEmail")]
        [InlineData("is_phone")]
        [InlineData("Recipe")]
        [InlineData("Ship")]
        public void A_name_with_another_meaning_is_logged_unchanged(string name)
        {
            // Arrange
            using LogCapture log = CapturePersonalData();

            // Act
            log.Logger.LogInformation("{" + name + "}", Secret);

            // Assert
            log.Message.Should().Be(Secret);
        }

        [Fact]
        public void Properties_and_dictionary_keys_are_recognized_too()
        {
            // Arrange
            using LogCapture log = CapturePersonalData();

            // Act
            log.Logger.LogInformation("{Customer} {Headers}",
                new Customer(12, Secret, new DateTime(1980, 1, 2)),
                new Dictionary<string, string>(StringComparer.Ordinal) { ["client-ip"] = Secret, ["host"] = "abc" });

            // Assert
            log.Message.Should().Be(
                "Customer { Id = 12, Email = [redacted], BirthDate = [redacted] } { client-ip = [redacted], host = abc }");
        }

        [Fact]
        public void A_property_that_an_interface_inherits_from_another_interface_is_recognized()
        {
            // Arrange
            using LogCapture log = CapturePersonalData();

            // Act
            log.Logger.LogInformation("{Message}", new ContactMessage(new Contact<int>(12, Secret)));

            // Assert
            log.AllOutput.Should().Contain("Email = [redacted]").And.NotContain(Secret);
        }

        [Fact]
        public void A_scope_is_redacted()
        {
            // Arrange
            using LogCapture log = CapturePersonalData();

            // Act
            using (log.Logger.BeginScope("For {UserName}", Secret))
            {
                log.Logger.LogInformation("Done");
            }

            // Assert
            log.Scopes.Should().ContainSingle().Which.Should().StartWith("For [redacted]");
            log.AllOutput.Should().NotContain(Secret);
        }

        [Fact]
        public void A_category_can_have_its_own_redactor()
        {
            // Arrange
            using var log = new LogCapture(
                builder => builder.RedactLogStatements(x => x.RedactPersonalData()),
                redaction => redaction.SetRedactor<IbanRedactor>(PersonalData.BankAccount));

            // Act
            log.Logger.LogInformation("{Iban} [{Email}]", "NL99IBAN1234567890", Secret);

            // Assert
            log.Message.Should().Be("NL99*** []");
        }

        [Fact]
        public void A_category_can_be_turned_off()
        {
            // Arrange
            using LogCapture log = CapturePersonalData(x => x.ExceptBuiltInNames(PersonalData.IpAddress));

            // Act
            log.Logger.LogInformation("{IpAddress} {Email}", IPAddress.Loopback, Secret);

            // Assert
            log.Message.Should().Be("127.0.0.1 [redacted]");
        }

        [Fact]
        public void They_are_not_used_without_asking_for_it()
        {
            // Arrange
            using var log = new LogCapture(builder => builder.RedactLogStatements());

            // Act
            log.Logger.LogInformation("{Email}", Secret);

            // Assert
            log.Message.Should().Be(Secret);
        }
    }

    public class Rules
    {
        [Fact]
        public void A_property_can_be_marked_without_an_attribute()
        {
            // Arrange
            using LogCapture log = CapturePersonalData(x => x.RedactProperty<Order>(order => order.Remark, PersonalData.Name));

            // Act
            log.Logger.LogInformation("{Order}", new Order(12, Secret));

            // Assert
            log.Message.Should().Be("Order { Number = 12, Remark = [redacted] }");
            log.AllOutput.Should().NotContain(Secret);
        }

        [Fact]
        public void A_property_with_a_value_type_can_be_marked()
        {
            // Arrange
            using LogCapture log = CapturePersonalData(x => x.RedactProperty<Order>(order => order.Number, PersonalData.OnlineId));

            // Act
            log.Logger.LogInformation("{Order}", new Order(12, "abc"));

            // Assert
            log.Message.Should().Be("Order { Number = [redacted], Remark = abc }");
        }

        [Fact]
        public void A_rule_for_an_interface_applies_to_its_implementations()
        {
            // Arrange
            using LogCapture log = CapturePersonalData(x => x.RedactProperty<IHasRemark>(value => value.Remark, PersonalData.Name));

            // Act
            log.Logger.LogInformation("{Order}", new Order(12, Secret));

            // Assert
            log.Message.Should().Be("Order { Number = 12, Remark = [redacted] }");
        }

        [Fact]
        public void A_property_of_a_framework_type_can_be_marked()
        {
            // Arrange
            using LogCapture log = CapturePersonalData(x => x
                .RedactProperty<NetworkCredential>(credential => credential.Domain, PersonalData.OnlineId));

            // Act
            log.Logger.LogInformation("{@Credential}", new NetworkCredential("user", "password", Secret));

            // Assert
            log.Message.Should().Contain("Domain = [redacted]");
            log.AllOutput.Should().NotContain(Secret);
        }

        [Fact]
        public void A_rule_wins_from_an_attribute()
        {
            // Arrange
            using var log = new LogCapture(
                builder => builder.RedactLogStatements(x => x.RedactProperty<Marked>(value => value.Code, Sensitive.Iban)));

            // Act
            log.Logger.LogInformation("{Marked}", new Marked("NL99IBAN1234567890"));

            // Assert
            log.Message.Should().Be("Marked { Code = NL99*** }");
        }

        [Fact]
        public void The_last_rule_for_a_property_wins()
        {
            // Arrange
            using var log = new LogCapture(builder => builder.RedactLogStatements(x => x
                .RedactProperty<Marked>(value => value.Code, PersonalData.Name)
                .RedactProperty<Marked>(value => value.Code, Sensitive.Iban)));

            // Act
            log.Logger.LogInformation("{Marked}", new Marked("NL99IBAN1234567890"));

            // Assert
            log.Message.Should().Be("Marked { Code = NL99*** }");
        }

        [Fact]
        public void The_property_of_a_nested_object_is_not_allowed()
        {
            // Arrange
            var options = new LogRedactionOptions();

            // Act
            Action act = () => options.RedactProperty<Order>(order => order.Remark.Length, PersonalData.Name);

            // Assert
            act.Should().Throw<ArgumentException>().WithMessage("*order.Remark.Length*must directly select a property*");
        }

        [Fact]
        public void A_collection_is_not_allowed()
        {
            // Arrange
            var options = new LogRedactionOptions();

            // Act
            Action act = () => options.RedactProperty<List<string>>(list => list.Count, PersonalData.Name);

            // Assert
            act.Should().Throw<ArgumentException>().WithMessage("*is a collection*");
        }
    }

    public class ExistingAttributes
    {
        [Fact]
        public void An_attribute_that_is_already_in_use_can_be_mapped()
        {
            // Arrange
            using LogCapture log = CapturePersonalData(x => x.MapAttribute<PrivateAttribute>(PersonalData.Name));

            // Act
            log.Logger.LogInformation("{@Property} {Parameter} {Type}",
                new PrivateProperty { Value = Secret }, new PrivateParameter(Secret), new PrivateType(Secret));

            // Assert
            log.Message.Should().Be(
                "PrivateProperty { Value = [redacted] } PrivateParameter { Value = [redacted] } [redacted]");
            log.AllOutput.Should().NotContain(Secret);
        }

        [Fact]
        public void The_last_mapping_of_an_attribute_wins()
        {
            // Arrange
            using var log = new LogCapture(builder => builder
                .RedactLogStatements(x => x.MapAttribute<PrivateAttribute>(PersonalData.Name))
                .RedactLogStatements(x => x.MapAttribute<PrivateAttribute>(Sensitive.Iban)));

            // Act
            log.Logger.LogInformation("{Parameter}", new PrivateParameter("NL99IBAN1234567890"));

            // Assert
            log.Message.Should().Be("PrivateParameter { Value = NL99*** }");
        }

        [Fact]
        public void An_attribute_of_Microsoft_wins_from_a_mapped_attribute()
        {
            // Arrange
            using var log = new LogCapture(
                builder => builder.RedactLogStatements(x => x.MapAttribute<PrivateAttribute>(PersonalData.Name)));

            // Act
            log.Logger.LogInformation("{Value}", new BothAttributes("NL99IBAN1234567890"));

            // Assert
            log.Message.Should().Be("BothAttributes { Number = NL99*** }");
        }

        [Fact]
        public void Mapped_attributes_and_rules_count_as_marks_when_the_names_in_an_assembly_are_registered()
        {
            // Arrange
            using LogCapture log = CapturePersonalData(x => x
                .RedactNamesOfMarkedProperties(typeof(PersonalDataSpecs).Assembly)
                .MapAttribute<PrivateAttribute>(PersonalData.Name)
                .RedactProperty<Order>(order => order.Remark, PersonalData.Name));

            // Act
            log.Logger.LogInformation("{Value} {Remark} {Id}", Secret, Secret, 12);

            // Assert
            log.Message.Should().Be("[redacted] [redacted] 12");
        }

        [Fact]
        public void Two_attributes_on_one_property_do_not_break_the_log_statement()
        {
            // Arrange
            using LogCapture log = CapturePersonalData();

            // Act
            log.Logger.LogInformation("{Value}", new TwoClassifications(Secret));

            // Assert
            log.Message.Should().Be("TwoClassifications { Number = [redacted] }");
        }
    }

    public class ReadyMadeAttributes
    {
        [Fact]
        public void A_property_can_be_marked_without_defining_an_attribute()
        {
            // Arrange
            using var log = new LogCapture(
                builder => builder.RedactLogStatements(),
                redaction => redaction
                    .SetRedactor<IbanRedactor>(PersonalData.BankAccount)
                    .SetFallbackRedactor<MarkingRedactor>());

            // Act
            log.Logger.LogInformation("{Patient}", new Patient("NL99IBAN1234567890", Secret, 12));

            // Assert
            log.Message.Should().Be("Patient { Account = NL99***, Remark = [redacted], Number = 12 }");
            log.AllOutput.Should().NotContain(Secret);
        }

        [Theory]
        [InlineData(typeof(PersonalData))]
        [InlineData(typeof(SpecialPersonalData))]
        public void Every_category_has_an_attribute(Type categories)
        {
            // Arrange
            PropertyInfo[] properties = categories.GetProperties();

            // Act
            DataClassification[] actual = properties
                .Select(property => categories.Assembly.GetType($"Redactly.{property.Name}DataAttribute", throwOnError: true)!)
                .Select(type => ((DataClassificationAttribute)Activator.CreateInstance(type)!).Classification)
                .ToArray();

            // Assert
            actual.Should().NotBeEmpty().And.Equal(properties.Select(property => (DataClassification)property.GetValue(null)!));
        }
    }

    public class Combinations
    {
        [Fact]
        public void A_registered_name_wins_from_a_built_in_name()
        {
            // Arrange
            using var log = new LogCapture(
                builder => builder.RedactLogStatements(x => x.RedactPersonalData().RedactName("AccountIban", Sensitive.Iban)));

            // Act
            log.Logger.LogInformation("{AccountIban} [{Iban}]", "NL99IBAN1234567890", "NL99IBAN1234567890");

            // Assert
            log.Message.Should().Be("NL99*** []");
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void The_options_of_two_calls_are_combined(bool personalDataFirst)
        {
            // Arrange
            using var log = new LogCapture(builder =>
            {
                if (personalDataFirst)
                {
                    builder.RedactLogStatements(x => x.RedactPersonalData());
                }

                builder.RedactLogStatements(x => x.RedactName("Code", Sensitive.Iban));

                if (!personalDataFirst)
                {
                    builder.RedactLogStatements(x => x.RedactPersonalData());
                }
            });

            // Act
            log.Logger.LogInformation("{Code} [{Email}]", "NL99IBAN1234567890", Secret);

            // Assert
            log.Message.Should().Be("NL99*** []");
        }

        [Fact]
        public void A_second_call_repairs_a_replaced_logger_factory()
        {
            // Arrange
            using var log = new LogCapture(builder => builder
                .RedactLogStatements(x => x.RedactPersonalData())
                .EnableRedaction()
                .RedactLogStatements(x => x.RedactPersonalData()));

            // Act
            log.Logger.LogInformation("[{Email}]", Secret);

            // Assert
            log.Message.Should().Be("[]");
        }
    }

    private interface IHasRemark
    {
        string Remark { get; }
    }

    private interface IHasEmail
    {
        string Email { get; }
    }

    private interface IContact : IHasEmail
    {
        int Id { get; }
    }

    private sealed record ContactMessage(IContact Sender);

    /// <summary>
    /// Is generic, because Redactly can't find such a class based on the interface. The same applies to a class in another
    /// assembly.
    /// </summary>
    private sealed record Contact<T>(T Key, string Email) : IContact
    {
        public int Id => 1;
    }

    private sealed record Customer(int Id, string Email, DateTime BirthDate);

    private sealed record Order(int Number, string Remark) : IHasRemark;

    private sealed record Patient([BankAccountData] string Account, [HealthData] string Remark, int Number);

    private sealed record Marked([property: PersonalData] string Code);

    private sealed record PrivateParameter([Private] string Value);

    private sealed record BothAttributes([property: Private] [property: IbanData] string Number);

    private sealed record TwoClassifications([property: PersonalData] [property: IbanData] string Number);

    [Private]
    private sealed record PrivateType(string Text);

    private sealed class PrivateProperty
    {
        [Private]
        public string? Value { get; set; }
    }

    [AttributeUsage(AttributeTargets.All)]
    private sealed class PrivateAttribute : Attribute;

    private sealed class MarkingRedactor : Redactor
    {
        private const string Text = "[redacted]";

        public override int GetRedactedLength(ReadOnlySpan<char> input) => Text.Length;

        public override int Redact(ReadOnlySpan<char> source, Span<char> destination)
        {
            Text.CopyTo(destination);
            return Text.Length;
        }
    }

    private sealed class WriterProvider(TextWriter writer) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => writer.Write(formatter(state, exception));

        public void Dispose()
        {
            // Nothing to dispose
        }
    }
}
