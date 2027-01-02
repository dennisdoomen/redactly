<h1 align="center">
  <br>
  <img src="./Logo.svg" width="128" height="128" alt=""/>
  <br>
  Redactly
  <br>
</h1>

<h4 align="center">Microsoft's log redaction, for the log statements you already have.</h4>

<div align="center">

[![](https://img.shields.io/github/actions/workflow/status/dennisdoomen/redactly/build.yml?branch=main)](https://github.com/dennisdoomen/redactly/actions?query=branch%3amain)
[![open issues](https://img.shields.io/github/issues/dennisdoomen/redactly)](https://github.com/dennisdoomen/redactly/issues)
![Static Badge](https://img.shields.io/badge/8.0%2B-dummy?label=dotnet&color=%235027d5)
[![PRs Welcome](https://img.shields.io/badge/PRs-welcome-brightgreen.svg?style=flat-square)](https://makeapullrequest.com)

</div>

> **Status: prototype.** This README describes the intended design of the first version. There is no NuGet package yet, and the API can still change.

## Why

.NET has good building blocks to keep sensitive data out of your logs. With `Microsoft.Extensions.Compliance.Redaction`, you mark sensitive properties with an attribute and choose how each type of data is redacted.

However, that only works for log methods generated with `[LoggerMessage]`. An ordinary log statement still writes the full value:

```csharp
logger.LogInformation("Invalid IBAN {Iban}", payment.Iban);   // Invalid IBAN NL91ABNA0417164300
```

Redactly applies the same attributes and redactors to ordinary log statements, and you don't have to rewrite your log statements:

```text
Invalid IBAN NL91***
```

## What is Microsoft's and what is Redactly's?

Microsoft's packages define **what** is sensitive and **how** it is hidden. Redactly makes sure that this also happens in ordinary log statements.

| Part | From | Purpose |
|---|---|---|
| `DataClassification` | Microsoft | A type of sensitive data, such as a bank account |
| `DataClassificationAttribute` | Microsoft | The base class for attributes that mark a property |
| `Redactor` | Microsoft | The base class for code that hides a value |
| `AddRedaction()` | Microsoft | Chooses a redactor for each type of data |
| `RedactLogStatements()` | **Redactly** | Hides sensitive data in all log statements. This is the only setup method |
| `PersonalData`, `SpecialPersonalData` | **Redactly** | Ready-made types of sensitive data |
| `[EmailData]`, `[HealthData]`, ... | **Redactly** | Ready-made attributes for these types |
| `AsSensitive()` | **Redactly** | Marks a single value in a log statement |

You only install Redactly. It brings in Microsoft's packages.

## Getting started

Redactly has one setup method: `RedactLogStatements`. Call it after all other logging registrations. You don't have to change your log statements.

### Without options: only what you marked

```csharp
builder.Logging.RedactLogStatements();
```

Redactly now hides the values that you marked as sensitive, and nothing else. You can mark a property with an attribute, or mark a single value with `AsSensitive`:

```csharp
public record Patient([HealthData] string Diagnosis, string Email);

logger.LogInformation("Received {Patient}", patient);
// Received Patient { Diagnosis = , Email = jan@example.com }

logger.LogInformation("Unknown value [{Value}]", value.AsSensitive(PersonalData.BankAccount));
// Unknown value []
```

`Email` is still in the log, because it is not marked. **So if your code has no marks yet, this call alone hides nothing.**

### With `RedactPersonalData`: also common personal data

```csharp
builder.Logging.RedactLogStatements(x => x.RedactPersonalData());
```

Redactly now also hides values with a name that usually contains personal data, such as `Email`. You don't need any marks for this, so it is a good start for an existing application:

```csharp
logger.LogInformation("Received {Patient}", patient);
// Received Patient { Diagnosis = , Email =  }

logger.LogInformation("Sent to [{Email}]", patient.Email);
// Sent to []
```

### The difference

| What you log | No options | With `RedactPersonalData` |
|---|---|---|
| An object with a marked property | Hidden | Hidden |
| A value with `AsSensitive` | Hidden | Hidden |
| An object with an unmarked property called `Email` | **Visible** | Hidden |
| A single value, such as `{Email}` | **Visible** | Hidden |

There are more options, for example to [add your own names](#change-or-extend-it) or to [try Redactly without changing your logs](#try-it-without-changing-your-logs).

### Calling `RedactLogStatements` more than once

This is allowed. All calls share the same options, so each call adds to the earlier ones. That is useful when each part of your application registers its own rules:

```csharp
// In the shared setup
builder.Logging.RedactLogStatements(x => x.RedactPersonalData());

// In the module for orders
builder.Logging.RedactLogStatements(x => x.RedactName("ContractCode", PersonalData.Name));
```

The result is the same as one call with both options. Each value is redacted only once.

- **An option stays on.** A later call without options does not turn anything off.
- **The last call wins** if two calls use `RedactName` for the same name, `RedactProperty` for the same property, or `MapAttribute` for the same attribute.
- **`ReportOnly` applies to everything.** If one call uses it, nothing is redacted, also not for the other calls.
- **The last call must come after all other logging registrations.** If something like `EnableRedaction()` comes after your first call, call `RedactLogStatements()` again at the end.

## Choose how a value is hidden

In the examples above, the hidden values are empty. That is the default. If you want to see something else, such as the first characters of an IBAN, you need a *redactor*. This is a small class that receives the original value and writes the text for the log.

Redactors are part of Microsoft's packages. You need two steps.

**1. Write a redactor.** This one keeps the first four characters:

```csharp
public sealed class IbanRedactor : Redactor
{
    // The length of the text that Redact writes
    public override int GetRedactedLength(ReadOnlySpan<char> input) => Math.Min(4, input.Length) + 3;

    public override int Redact(ReadOnlySpan<char> source, Span<char> destination)
    {
        int visible = Math.Min(4, source.Length);
        source[..visible].CopyTo(destination);
        "***".CopyTo(destination[visible..]);
        return visible + 3;
    }
}
```

**2. Choose the type of data that it is for**, using Microsoft's `AddRedaction`:

```csharp
builder.Services.AddRedaction(x => x.SetRedactor<IbanRedactor>(PersonalData.BankAccount));

builder.Logging.RedactLogStatements(x => x.RedactPersonalData());
```

Bank accounts now use your redactor. All other types of data are still removed completely:

```csharp
logger.LogInformation("Invalid IBAN {Iban} for [{Email}]", iban, email);
// Invalid IBAN NL91*** for []
```

This is what happens for `{Iban}`:

1. Redactly recognizes the name `Iban`. Its type of data is `PersonalData.BankAccount`.
2. Redactly asks Microsoft's package for the redactor of that type. This is your `IbanRedactor`.
3. The redactor turns `NL91ABNA0417164300` into `NL91***`, and only that text reaches the log.

It works the same for a property with `[BankAccountData]`, because that attribute has the same type of data.

To use one redactor for all other types, add `SetFallbackRedactor<MyRedactor>()` inside `AddRedaction`.

## Personal data by name

These sections are about the option `RedactPersonalData`.

### Which names are recognized

Redactly looks at the last words of a name, and ignores casing and separators. So `Email`, `customer_email` and `CustomerEmail` are redacted, but `EmailCount` and `HasEmail` are not. A number at the end, such as in `Email2`, is ignored. This applies to placeholders, properties and dictionary keys. The built-in names are in English, Dutch, German and French.

| Category | Examples of names |
|---|---|
| `PersonalData.Name` | `FirstName`, `Achternaam` |
| `PersonalData.Email` | `Email`, `EmailAddress` |
| `PersonalData.PhoneNumber` | `Phone`, `Telefoonnummer` |
| `PersonalData.Address` | `Street`, `Postleitzahl` |
| `PersonalData.BirthDate` | `DateOfBirth`, `Geboortedatum` |
| `PersonalData.NationalId` | `PassportNumber`, `Bsn` |
| `PersonalData.BankAccount` | `Iban`, `Kontonummer` |
| `PersonalData.PaymentCard` | `CardNumber`, `Cvc` |
| `PersonalData.IpAddress` | `IpAddress`, `ClientIp` |
| `PersonalData.OnlineId` | `UserName`, `CookieId` |
| `PersonalData.Location` | `Latitude`, `Longitude` |
| `SpecialPersonalData` | `Diagnosis`, `Religion`, `Ethnicity` |

`SpecialPersonalData` contains the special categories in article 9 of the GDPR, such as health and religion.

**Generic names are not redacted.** `Name`, `Address`, `Location` and `UserId` often have another meaning. Register them yourself if they contain personal data in your application.

### Change or extend it

```csharp
builder.Logging.RedactLogStatements(x => x
    .RedactPersonalData()                                         // use the built-in names
    .ExceptBuiltInNames(PersonalData.IpAddress)                   // turn off the built-in names of a category
    .RedactName("Debtor", PersonalData.Name)                      // add a name
    .RedactProperty<Customer>(c => c.Remark, PersonalData.Name)   // mark a property without an attribute
    .MapAttribute<MyPrivateAttribute>(PersonalData.Name));        // use an attribute that you already have
```

You can use each option on its own, except `ExceptBuiltInNames`, which needs `RedactPersonalData`. If more than one applies to a property, Redactly uses the first match in this order: `RedactProperty`, an attribute, a name you registered, a built-in name.

> [!IMPORTANT]
> The GDPR has no fixed list of personal data. Any information about an identifiable person counts. These names are a good start, but they don't make your application compliant.

### Try it without changing your logs

Add `ReportOnly()` to see what Redactly would redact in an existing application:

```csharp
builder.Logging.RedactLogStatements(x => x.RedactPersonalData().ReportOnly());
```

Your logs stay the same. For each value that would be redacted, Redactly adds one warning in the log category `Redactly`:

```text
Redactly would redact CustomerEmail as Redactly.PersonalData:Email in MyApp.OrderService: Sent to [{CustomerEmail}]
```

Use the warnings to find names that need `ExceptBuiltInNames`, `RedactProperty` or `RedactName`. Then remove `ReportOnly()`.

- **Nothing is redacted in this mode.** Sensitive data stays in your logs. Only the warnings leave the value out.
- **A warning appears when a log statement is executed.** Log statements that are disabled, or that never ran, are missing from the report.
- **Each value is reported once per log statement**, until the application restarts. The report stops after 1,000 findings.
- **The items of a LINQ query are not checked**, because reading them could change what your application does. Lists, arrays and dictionaries are checked.

## Mark your own sensitive data

Use attributes when a name is not clear enough, or when the data is specific to your company.

### Use a ready-made attribute

Redactly has an attribute for each category. Its name is the name of the category, followed by `Data`:

```csharp
public record Patient([BankAccountData] string Account, [HealthData] string Remark, int Number);

builder.Logging.RedactLogStatements();
```

```csharp
logger.LogInformation("Received {Patient}", patient);   // Received Patient { Account = , Remark = , Number = 12 }
```

Without options, `RedactLogStatements` only redacts what you marked yourself. Add the option `RedactPersonalData` if you also want the built-in names.

### Define your own attribute

**1. Define a type of data and an attribute**, based on Microsoft's classes:

```csharp
public static class Sensitive
{
    public static DataClassification Contract => new("MyCompany", nameof(Contract));
}

public sealed class ContractDataAttribute() : DataClassificationAttribute(Sensitive.Contract);
```

**2. Mark the property** with your attribute:

```csharp
public record Order([ContractData] string Code, decimal Amount);
```

**3. Turn on Redactly:**

```csharp
builder.Logging.RedactLogStatements();
```

**4. Log as you always do:**

```csharp
logger.LogInformation("Received {Order}", order);   // Received Order { Code = , Amount = 25 }
```

`Code` is empty because no redactor is registered for `Sensitive.Contract`. You can register one with `AddRedaction`, as shown above.

## How sensitive values are found

### By attribute

When you log an object, Redactly looks for marked properties. It also looks inside nested objects, lists, dictionaries and tuples. An object without sensitive data keeps its own text.

You can put the attribute on a property, a public field, a constructor parameter with the same name, or the property of an interface.

Redactly doesn't show properties that you would not see without it. A record already shows all its properties, but a class only shows its name. If you want to see the properties of a class, use the `@` operator:

```csharp
public class Payment
{
    [BankAccountData]
    public string Account { get; init; }

    public decimal Amount { get; init; }
}

logger.LogInformation("Received {Payment}", payment);    // Received MyApp.Payment
logger.LogInformation("Received {@Payment}", payment);   // Received Payment { Account = , Amount = 25 }
```

If a class or record writes its own text in `ToString()`, that text can contain the sensitive value. So when such an object contains sensitive data, only its type name is logged.

### By name

When you log a single property, Redactly only receives its value. A `string` doesn't know which property it came from, so Redactly can't see the attribute:

```csharp
public record Contract([ContractData] string ContractCode);

logger.LogInformation("Unknown code {ContractCode}", contract.ContractCode);   // not redacted by default
```

Redactly can use the name between the braces instead. You can register names in two ways:

```csharp
builder.Logging.RedactLogStatements(x => x
    // Finds all marked properties in the assembly, and redacts every value with one of their names
    .RedactNamesOfMarkedProperties(typeof(Contract).Assembly)
    // Redacts every value with this name
    .RedactName("AccountNumber", PersonalData.BankAccount));
```

Names are not case-sensitive. They also apply to dictionary keys, and to properties without an attribute.

**Be careful with generic names.** If you mark a property called `Name`, `RedactNamesOfMarkedProperties` redacts every `{Name}` placeholder, including the name of a product.

### By marking the value

Use this when the name doesn't say what the value is:

```csharp
logger.LogInformation("Invalid value {Value}", value.AsSensitive(PersonalData.BankAccount));
```

A marked value is safe by default. Without Redactly, it is logged as `***`.

## What is not redacted

Redactly reduces the risk of leaking sensitive data, but it doesn't remove that risk. **These cases still write the full value to your logs:**

| Case | Example | What you can do |
|---|---|---|
| Unmarked text with an unknown name | `LogInformation("{Value}", iban)` | Register the name, or use `AsSensitive` |
| Interpolated strings | `LogInformation($"IBAN {iban}")` | Use a message template, and set analyzer rule CA2254 to `error` |
| Exception messages | `throw new Exception($"Invalid {iban}")` | Keep sensitive data out of exception messages |
| Objects behind a type from another assembly | `record Holder(IDisposable Value)`, where `Value` has a marked property | Declare the property as your own type or as `object` |
| Generic types behind an interface | `record Holder(IMessage Value)`, where `Value` is a `Message<T>` with a marked property | Mark the property on the interface, or declare the property as `object` |
| Types from .NET itself | `LogInformation("{To}", new MailAddress(email))` | Log it under a known name, use `RedactProperty`, or use `AsSensitive` |
| Lists in a `[LoggerMessage]` method | `Received(ILogger logger, List<Customer> customers)` | Use `LogInformation`, or mark the parameter |
| Text that contains sensitive data | `LogInformation("{Body}", json)` | Don't log it, or use `AsSensitive` |
| A sensitive value that another thread adds and removes again, in the short time that an object with its own `ToString()` is logged | `LogInformation("{Session}", sharedSession)` | Log a copy, or use `AsSensitive` |

Redactly only handles what goes through `ILogger`. Traces, metrics and tools that collect data in other ways are not covered.

## Supported ways of logging

| Way of logging | Redacted by |
|---|---|
| `LogInformation`, `LogError` and similar methods | Redactly |
| `BeginScope` | Redactly |
| `LoggerMessage.Define` | Redactly |
| `[LoggerMessage]` with marked parameters | Microsoft; Redactly switches this on for you |
| `[LoggerMessage]` with a known placeholder name | Redactly |

Redaction happens before the log entry reaches a provider, so it applies to every provider registered through `Microsoft.Extensions.Logging`.

## Good to know

- **The order of registration matters.** Methods such as `EnableRedaction()` replace the logger factory. If you call one after `RedactLogStatements()`, you get an exception when an `ILogger<T>` is created. Code that only uses `ILoggerFactory` does not have this check yet.
- **A redacted object is logged as text**, not as separate structured fields.
- **An object that can contain sensitive data is also logged as text**, even if there is nothing to redact at that moment. Redactly logs the text that the object has when you log it. So if your application fills in an email address later, for example during a scope, it doesn't reach the log. The log provider doesn't receive the object itself, so it can't read its separate properties.
- **Large objects are cut off.** Redactly stops after 8 levels, after 100 items in a list, and after 5,000 values in total. Circular references are shown as `[circular]`.
- **Properties are read while logging.** This only happens for objects that can contain sensitive data. A LINQ query inside an object is not executed, unless you use the `@` operator. If an object writes its own text in `ToString()`, its properties are read twice.
- **Redactly doesn't break your application.** If a property, a list or a redactor throws an exception, it is shown as `[error]`.
- **Other logging libraries keep working.** If a library such as Serilog replaces the logger factory, Redactly wraps that factory. Register it before you call `RedactLogStatements()`.
- **The package adds a skill for AI coding agents to your repository.** During the build, it copies `SKILL.md` and a `.gitignore` to `.agents/skills/Redactly`. Set `<RedactlySkill>false</RedactlySkill>` in your project or `Directory.Build.props` to turn this off.
- **It uses reflection**, so trimming and Native AOT are not supported. In that case, use `[LoggerMessage]` with Microsoft's redaction.

## Performance

These are first results of the prototype, which has not been optimized. They include the cost of Microsoft's `EnableRedaction()`.

| Log call | Plain logging | With Redactly |
|---|---|---|
| Log level is disabled | 17 ns, 40 B | 33 ns, 40 B |
| Two ordinary strings | 93 ns, 80 B | 187 ns, 224 B |
| One string redacted by name | 94 ns, 112 B | 405 ns, 696 B |
| Object with a marked property | 195 ns, 632 B | 613 ns, 1,472 B |
| Nested object with a marked property | 308 ns, 1,392 B | 880 ns, 2,176 B |

Measured with BenchmarkDotNet on .NET 10, using a short run and a log provider that only formats the message.

## When to use something else

- **You use `[LoggerMessage]` everywhere:** Microsoft's redaction is enough.
- **You use Serilog directly, without `ILogger<T>`:** see [Destructurama.Attributed](https://www.nuget.org/packages/Destructurama.Attributed) and [Serilog.Enrichers.Sensitive](https://github.com/serilog-contrib/Serilog.Enrichers.Sensitive).

## Planned

**Before the first release**

- Specs that run in ASP.NET Core and Azure Functions, and with OpenTelemetry.
- A check on the registration order that also covers `ILoggerFactory`.
- A testing package that lets your own tests verify that no sensitive data reaches the log.

**Later**

- Recognition of personal data by value, such as an IBAN or email address inside a text.
- A package for FluentValidation, which exposes rejected values through `AttemptedValue`.
- An analyzer that warns about sensitive values in ordinary log calls.

## Building

To build this repository locally, you need the following:
* The [.NET SDK](https://dotnet.microsoft.com/en-us/download/visual-studio-sdks) for .NET 10.0 (see `global.json`), and the .NET 8 runtime to run the specs.
* Visual Studio, JetBrains Rider or Visual Studio Code with the C# DevKit

You can also build, run the unit tests and package the code using the following command-line:

`build.ps1`

Or, if you have, the [Fallout tool installed](https://fallout.build/):

`fallout`

Also try using `--help` to see all the available options or `--plan` to see what the scripts does.

## Contributing

Your contributions are always welcome! Please have a look at the [contribution guidelines](CONTRIBUTING.md) first.

Previous contributors include:

<a href="https://github.com/dennisdoomen/redactly/graphs/contributors">
  <img src="https://contrib.rocks/image?repo=dennisdoomen/redactly" alt="contrib.rocks image" />
</a>

(Made with [contrib.rocks](https://contrib.rocks))

## Versioning
This library uses [Semantic Versioning](https://semver.org/) to give meaning to the version numbers. For the versions available, see the [releases](https://github.com/dennisdoomen/redactly/releases) on this repository.

## Credits
This library wouldn't have been possible without the following tools, packages and companies:

* [Fallout](https://fallout.build/) - Smart automation for DevOps teams and CI/CD pipelines by [Matthias Koch](https://github.com/matkoch)
* [xUnit](https://xunit.net/) - Community-focused unit testing tool for .NET by [Brad Wilson](https://github.com/bradwilson)
* [Coverlet](https://github.com/coverlet-coverage/coverlet) - Cross platform code coverage for .NET by [Toni Solarin-Sodara](https://github.com/tonerdo)
* [GitVersion](https://gitversion.net/) - From git log to SemVer in no time
* [ReportGenerator](https://reportgenerator.io/) - Converts coverage reports by [Daniel Palme](https://github.com/danielpalme)
* [StyleCopyAnalyzer](https://github.com/DotNetAnalyzers/StyleCopAnalyzers) - StyleCop rules for .NET
* [Roslynator](https://github.com/dotnet/roslynator) - A set of code analysis tools for C# by [Josef Pihrt](https://github.com/josefpihrt)
* [CSharpCodingGuidelines](https://github.com/bkoelman/CSharpGuidelinesAnalyzer) - Roslyn analyzers by [Bart Koelman](https://github.com/bkoelman) to go with the [C# Coding Guidelines](https://csharpcodingguidelines.com/)
* [Meziantou](https://github.com/meziantou/Meziantou.Framework) - Another set of awesome Roslyn analyzers by [Gérald Barré](https://github.com/meziantou)
* [DiffPlex](https://github.com/mmanela/diffplex) - Text diffing by [Matthew Manela](https://github.com/mmanela)

## Support the project
* [Github Sponsors](https://github.com/sponsors/dennisdoomen)
* [Buy me a Coffee](https://ko-fi.com/dennisdoomen)

## You may also like

* [Mockly](https://github.com/dennisdoomen/mockly) - Fluent HTTP mocking for .NET
* [PackageGuard](https://github.com/dennisdoomen/packageguard) - Scans the NuGet packages and licenses of your solution
* [Reflectify](https://github.com/dennisdoomen/reflectify) - Reflection extensions without a dependency
* [Pathy](https://github.com/dennisdoomen/pathy) - Fluently work with file and directory paths
* [.NET Library Starter Kit](https://github.com/dennisdoomen/dotnet-library-starter-kit) - The starting point of this repository

## License
This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.
