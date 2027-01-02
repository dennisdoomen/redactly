---
name: redactly
description: >
  Helps write code that keeps sensitive data out of Microsoft.Extensions.Logging output with Redactly. Use this skill
  when code logs personal or financial data, marks properties with a DataClassificationAttribute, or calls
  RedactLogStatements, RedactPersonalData, RedactName, RedactNamesOfMarkedProperties or AsSensitive.
---

# Redactly

Redactly applies the attributes and redactors of `Microsoft.Extensions.Compliance.Redaction` to ordinary log statements such as `LogInformation`. It also covers scopes, `LoggerMessage.Define` and `[LoggerMessage]`.

## Setup

```csharp
builder.Services.AddRedaction(x => x.SetRedactor<IbanRedactor>(Sensitive.Iban));

// Keep this after all other logging registrations
builder.Logging.RedactLogStatements(x => x.RedactNamesOfMarkedProperties(typeof(Payment).Assembly));
```

## Common tasks

Mark a property with a ready-made attribute. There is one for each category in `PersonalData` and `SpecialPersonalData`:

```csharp
public record Patient([BankAccountData] string Account, [HealthData] string Remark);
```

Or use your own subclass of `DataClassificationAttribute`:

```csharp
public record Payment([IbanData] string Iban, decimal Amount);

logger.LogInformation("Received {Payment}", payment);
```

Redact every value that is logged under a name:

```csharp
builder.Logging.RedactLogStatements(x => x.RedactName("AccountNumber", Sensitive.Iban));
```

Mark a value when the placeholder name doesn't say what it is:

```csharp
logger.LogInformation("Invalid value {Value}", value.AsSensitive(Sensitive.Iban));
```

Redact common personal data by name, without attributes:

```csharp
builder.Logging.RedactLogStatements(x => x.RedactPersonalData().ExceptBuiltInNames(PersonalData.IpAddress));
```

See what would be redacted in an existing application, without changing its logs:

```csharp
builder.Logging.RedactLogStatements(x => x.RedactPersonalData().ReportOnly());
```

Mark a property of a type that you can't change, or use an attribute that already exists:

```csharp
builder.Logging.RedactLogStatements(x => x
    .RedactProperty<Customer>(c => c.Remark, PersonalData.Name)
    .MapAttribute<MyPrivateAttribute>(PersonalData.Name));
```

## Pitfalls

* Without the option `RedactPersonalData`, the built-in names are not used.
* `RedactPersonalData` does not redact generic names such as `Name`, `Address` and `UserId`. Register them if needed.
* `ReportOnly` does not redact anything. Remove it after you have checked the warnings in the log category `Redactly`.
* Call `RedactLogStatements` last. Methods such as `EnableRedaction()` replace the logger factory.
* Don't use interpolated strings in log statements. Redactly can't redact them.
* A string under an unknown placeholder name is logged in full. Register the name or use `AsSensitive`.
* Don't put sensitive data in exception messages. They are not redacted.
* A marked object is not found when its property is declared as a type from another assembly, such as `IDisposable`, or when it is a generic type behind an interface.
* A class with sensitive data is logged as its type name. Use `{@Payment}` to show its properties. Records always show them.
* An object that can contain sensitive data always reaches the log provider as text, even if there is nothing to redact. Log a property separately if you need it as a structured value.
* Without a registered redactor for a classification, the value is removed completely.
