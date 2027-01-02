# Unit tests for the main library

## Where a test goes

A test belongs to the class whose behavior it checks. `src/WebDriverBiDi/Protocol/Connection.cs` is tested by
`ConnectionTests`, in `Protocol/ConnectionTests.cs`: same folder, same namespace, the name of the class plus `Tests`.

* **Decide by what would have to change for the test to fail**, not by what the test creates. A test that starts a
  driver to find out how a transport treats a message is a test of `Transport`.
* **The tests of a class cover it on their own.** Running only `ConnectionTests` reaches every line and branch of
  `Connection`. Coverage that comes from the tests of another class does not count, because it disappears when they change.
* **Don't create a test class for a feature, a rule or a bug.** Add the tests to the class they are about. If they check a
  rule of a [specification](../../docs/specs), name it with `[Trait("Rule", "C-6")]`.
* **Split a large test class by topic, into partial files.** `TransportTests.Ending.cs` holds the part of `TransportTests` about
  how a session ends. `TransportTests.cs` holds what fits no topic, and the helpers that several parts use. A helper that
  several test classes use goes into `TestUtilities`.

To check what the tests of one class cover:

```bash
dotnet test --project test/WebDriverBiDi.Tests --filter-class WebDriverBiDi.Protocol.ConnectionTests \
  --coverlet --coverlet-output-format lcov --coverlet-include "[WebDriverBiDi]*" --results-directory test/coverage
```

## Exceptions

These check something that spans classes, so they have no library class of their own name:

| Tests | What they check |
|---|---|
| `Conventions` | Conventions that every type of the library follows |
| `CultureIndependenceTests` | That no result depends on the culture of the machine |
| `UnpairedSurrogateTests` | That text which is not valid Unicode passes through the library unchanged |
| `TransportEventSourceIntegrationTests` | The diagnostic events of `WebDriverBiDiEventSource`, as the whole stack raises them |
| `EventReceiverTests`, `UnobservedTaskExceptionMonitorTests` | Helpers that the tests themselves rely on |

## The order of serialization tests

The tests of command parameters, command results and event arguments (`*CommandParametersTests`, `*CommandResultTests` and
`*EventArgsTests`), here and in the tests of the Chromium and Firefox libraries, all have the same order:

1. For command parameters, the name of the command.
2. Successful serialization or deserialization.
3. Failures, one property at a time: a missing value, `null`, an invalid value, and then a value of the wrong data type. Their
   names end in `Throws`.
4. Anything else.
5. Copy semantics, for record types.

## Checking serialized JSON

Serialize with System.Text.Json, as the library does, then parse the result with Newtonsoft.Json (`JObject.Parse`) and check its
properties. A second JSON library checks the first one. Don't compare the JSON with a string: that fails when only the order of
the properties or the escaping changes.

* To check that a number is written with a decimal point, check that its type is `JTokenType.Float`.
* To check how a date is written, parse with `JsonExtensions.ParseKeepingDateText`, because Newtonsoft.Json otherwise turns the
  text into a date.

Compare text only where the text itself is what is tested: escaping (`UnpairedSurrogateTests`), payloads that are kept exactly as
received (the CDP payloads of the Chromium library), and what a connection sends and receives.
