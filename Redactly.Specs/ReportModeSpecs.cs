using System.Collections;
using Microsoft.Extensions.Logging;

// The specs verify ordinary log statements
#pragma warning disable CA1848, CA1873, CA2254, CA1812

namespace Redactly.Specs;

public class ReportModeSpecs
{
    private const string Secret = "secret-value";

    private static LogCapture CaptureReport(Action<LogRedactionOptions>? configure = null) =>
        new(builder => builder.RedactLogStatements(x =>
        {
            x.RedactPersonalData().ReportOnly();
            configure?.Invoke(x);
        }));

    public class Logs
    {
        [Fact]
        public void A_log_statement_is_not_changed()
        {
            // Arrange
            using var plain = new LogCapture(_ => { });
            using LogCapture log = CaptureReport();

            // Act
            foreach (LogCapture capture in new[] { plain, log })
            {
                using (capture.Logger.BeginScope("For {UserName}", Secret))
                {
                    capture.Logger.LogInformation("{Email} {Customer}", Secret, new Customer(12, Secret));
                    GeneratedLogMethods.MarkedAndByName(capture.Logger, Secret, Secret);
                }
            }

            // Assert
            log.AllOutput.Should().Be(plain.AllOutput).And.Contain(Secret);
        }

        [Fact]
        public void Redaction_that_was_already_enabled_keeps_working()
        {
            // Arrange
            using var log = new LogCapture(builder => builder
                .EnableRedaction()
                .RedactLogStatements(x => x.RedactPersonalData().ReportOnly()));

            // Act
            GeneratedLogMethods.MarkedParameter(log.Logger, "NL99IBAN1234567890");

            // Assert
            log.Message.Should().Be("Marked NL99***");
            log.Report.Should().BeEmpty();
        }

        [Fact]
        public void The_mode_can_be_chosen_in_a_later_call()
        {
            // Arrange
            using var log = new LogCapture(builder => builder
                .RedactLogStatements(x => x.RedactPersonalData())
                .RedactLogStatements(x => x.ReportOnly()));

            // Act
            log.Logger.LogInformation("{Email}", Secret);

            // Assert
            log.Message.Should().Be(Secret);
            log.Report.Should().ContainSingle();
        }

        [Fact]
        public void A_sequence_that_can_be_read_once_is_not_read()
        {
            // Arrange
            using LogCapture log = CaptureReport();
            int reads = 0;
            IEnumerable<Customer> query = Enumerable.Range(0, 1).Select(id =>
            {
                reads++;
                return new Customer(id, Secret);
            });

            // Act
            log.Logger.LogInformation("{Result}", new Result(query));

            // Assert
            reads.Should().Be(0);
        }

        [Fact]
        public void A_failure_in_the_report_does_not_break_the_application()
        {
            // Arrange
            using LogCapture log = CaptureReport();

            // Act
            log.Logger.LogInformation("{Broken}", new Broken(new FailingCollection()));

            // Assert
            log.Messages.Should().ContainSingle();
            log.Report.Should().ContainSingle().Which.Should()
                .Contain("could not inspect").And.Contain("InvalidOperationException").And.NotContain(Secret);
        }
    }

    public class FailingStates
    {
        [Fact]
        public void A_state_that_cannot_be_read_does_not_break_the_application()
        {
            // Arrange
            using LogCapture log = CaptureReport();

            // Act
            Action act = () => log.Logger.Log(LogLevel.Information, new EventId(1), new FailingState(), null, (_, _) => "text");

            // Assert
            act.Should().NotThrow();
            log.Report.Should().ContainSingle().Which.Should().Contain("could not inspect");
        }

        /// <summary>
        /// Can only be read once. The log provider of the specs reads it before the report does.
        /// </summary>
        private sealed class FailingState : IReadOnlyCollection<KeyValuePair<string, object?>>
        {
            private bool isRead;

            public int Count => 0;

            public IEnumerator<KeyValuePair<string, object?>> GetEnumerator()
            {
                if (isRead)
                {
                    throw new InvalidOperationException(Secret);
                }

                isRead = true;
                return Enumerable.Empty<KeyValuePair<string, object?>>().GetEnumerator();
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            public override string ToString() => "failing";
        }
    }

    public class Findings
    {
        [Fact]
        public void Keys_and_values_after_a_name_are_found()
        {
            // Arrange
            using LogCapture log = CaptureReport();

            // Act
            log.Logger.LogInformation("{Counts} {Pair}",
                new Dictionary<Customer, int> { [new Customer(12, Secret)] = 1 }, ("Email", Secret));

            // Assert
            GetPaths(log).Should().Equal("Counts[].Key.Email", "Pair.Item2");
        }

        [Fact]
        public void A_finding_tells_where_the_value_is_logged_but_not_the_value()
        {
            // Arrange
            using LogCapture log = CaptureReport();

            // Act
            log.Logger.LogInformation("Sent to {Email}", Secret);

            // Assert
            log.Report.Should().Equal(
                "Redactly would redact Email as Redactly.PersonalData:Email in Redactly.Specs.LogCapture: Sent to {Email}");
        }

        [Fact]
        public void A_value_is_reported_once_per_log_statement()
        {
            // Arrange
            using LogCapture log = CaptureReport();

            // Act
            log.Logger.LogInformation("First {Email}", Secret);
            log.Logger.LogInformation("First {Email}", "another");
            log.Logger.LogInformation("Second {Email}", Secret);

            // Assert
            log.Report.Should().HaveCount(2);
        }

        [Fact]
        public void Values_inside_objects_and_collections_are_found()
        {
            // Arrange
            using LogCapture log = CaptureReport();
            var customer = new Customer(12, Secret);

            // Act
            log.Logger.LogInformation("{@Customer} {List} {Set} {Tuple} {Headers} {ByKey} {Pair}",
                customer,
                new[] { customer, customer },
                new HashSet<Customer> { customer },
                (1, customer),
                new Dictionary<string, string>(StringComparer.Ordinal) { ["client-ip"] = Secret, ["host"] = "abc" },
                new Dictionary<string, Customer>(StringComparer.Ordinal) { [Secret] = customer },
                KeyValuePair.Create("Phone", Secret));

            // Assert
            GetPaths(log).Should().Equal(
                "Customer.Email", "List[].Email", "Set[].Email", "Tuple.Item2.Email", "Headers[client-ip]", "ByKey[].Email",
                "Pair[Phone]");

            string.Join("", log.Report).Should().NotContain(Secret);
        }

        [Fact]
        public void Values_in_scopes_and_generated_log_methods_are_found()
        {
            // Arrange
            using LogCapture log = CaptureReport();

            // Act
            using (log.Logger.BeginScope(new Dictionary<string, object>(StringComparer.Ordinal) { ["UserName"] = Secret }))
            using (log.Logger.BeginScope(new Customer(12, Secret)))
            {
                GeneratedLogMethods.OtherParameterOrder(log.Logger, "abc", Secret);
            }

            // Assert
            GetPaths(log).Should().Equal("UserName", "Customer.Email", "Iban");
        }

        [Fact]
        public void Attributes_and_marked_values_are_found_too()
        {
            // Arrange
            using LogCapture log = CaptureReport();

            // Act
            log.Logger.LogInformation("{Account} {Value}", new Account(Secret), Secret.AsSensitive(Sensitive.Iban));

            // Assert
            GetPaths(log).Should().Equal("Account.Number", "Value");
        }

        [Fact]
        public void Values_that_would_not_be_redacted_are_not_reported()
        {
            // Arrange
            using LogCapture log = CaptureReport(x => x.ExceptBuiltInNames(PersonalData.IpAddress));

            // Act
            log.Logger.LogInformation("{IpAddress} {Email} {Id}", "127.0.0.1", null, 12);
            log.Logger.LogDebug("{Email}", Secret);

            // Assert
            log.Report.Should().BeEmpty();
        }

        [Fact]
        public void Circular_references_and_failing_properties_are_ignored()
        {
            // Arrange
            using LogCapture log = CaptureReport();
            var node = new Node { Email = Secret };
            node.Next = node;

            // Act
            log.Logger.LogInformation("{Node}", node);

            // Assert
            GetPaths(log).Should().Equal("Node.Email");
        }

        [Fact]
        public void The_report_stops_after_the_maximum()
        {
            // Arrange
            using LogCapture log = CaptureReport();

            // Act
            for (int index = 0; index < 1010; index++)
            {
                log.Logger.LogInformation(index + " {Email}", Secret);
            }

            // Assert
            log.Messages.Should().HaveCount(1010);
            log.Report.Should().HaveCount(1001);
            log.Report[^1].Should().Be("Redactly stopped reporting after 1000 findings");
        }

        private static IEnumerable<string> GetPaths(LogCapture log) =>
            log.Report.Select(message => message.Split(' ')[3]);
    }

    private sealed record Customer(int Id, string Email);

    private sealed record Account([IbanData] string Number);

    private sealed record Result(IEnumerable<Customer> Customers);

    private sealed record Broken(FailingCollection Items);

    private sealed class Node
    {
        public string? Email { get; set; }

        public string Phone => throw new NotSupportedException(Secret);

        public Node? Next { get; set; }
    }

    private sealed class FailingCollection : IReadOnlyCollection<Customer>
    {
        public int Count => 1;

        public IEnumerator<Customer> GetEnumerator() => throw new InvalidOperationException(Secret);

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
