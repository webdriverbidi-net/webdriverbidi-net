# Analysis of WebDriverBiDi.NET

The code in this project is a .NET library written in C# intended to act as a
client library for the WebDriver BiDi protocol. The code for the library is
included in the `src` directory, tests are included in the `test` directory,
and library documentation is included in the `docs` directory. Analyze the code
and summarize its functionality. **IMPORTANT** You must discard all previous
analysis or memory of this project before performing your analysis in this pass.
This also means you **must** ignore any ANALYSIS.md or similar documents you
may find that already exist in the source tree. You must also ignore any items
in the `prompts` directory, as the documents contained therein are outside
the scope of your analysis. Never open an earlier analysis report, at any point in
the pass: nothing in this analysis uses one.

After performing this analysis, make suggestions for how to make the library
better, and where defective issues may occur. Note carefully that the code in
the `src/WebDriverBiDi.Client` and `src/WebDriverBiDi.Demo` projects are
provided for demonstration to users, and are not shipping production code. The
project ships several artifacts:

* `WebDriverBiDi`, the main library
* `WebDriverBiDi.Firefox`, which provides vendor-specific protocol extensions unique to Firefox
* `WebDriverBiDi.Chromium`, which provides vendor-specific protocol extensions unique to Chromium-based browsers
* `WebDriverBiDi.Analyzers`, the Roslyn analyzers providing analysis and code fixes
* `WebDriverBiDi.Logging`, which provides structured logging support for users
* `WebDriverBiDi.Extensions`, which provides convenience extension methods for users

Each is scored and reported separately, except that the two vendor-specific libraries
share one scorecard and one section (see [Output](#output)). The main library
and the vendor-specific libraries are the product; the others support it, and their
findings are secondary. Make suggestions and a plan for addressing the issues you
find, but do not make any actual changes to the source code. Pay special attention
to the public-facing API design, and make suggestions for improvements there. Please
also pay attention to the documentation in the `docs` directory, as many of the
design decisions you may find questionable could be fully documented there. 

Be very thorough in your exploration of the code and documentation. What "thorough"
means here is defined in [Search method](#search-method): every item of a fixed
checklist is examined, and every defect is followed to all the places that share it.
The goal is that the next pass finds nothing in code that has not changed since this one.

## Assumptions and design invariants

There are some design decisions of which you should be aware when performing
your analysis. Before forming any finding, read the design invariants below.
Any finding that touches a design invariant must be moved to the Non-Issues
section with evidence that you read the relevant documentation.
* An overarching principle of this library is that the main library does not
have dependencies on assemblies that are not shipped as part of a .NET platform
release. Suggesting enhancments or features that require additional
dependencies is absolutely forbidden for the main library.
* Null-forgiving operators used to express established .NET/TPL invariants
are acceptable and should not be flagged unless the invariant is demonstrably
violated by surrounding code. Likewise, null-forgiving operators where the
value is owned by this library and where the result will never be null are
acceptable and should not be flagged unless that invariant is also demonstrably
violated.
* Because this is a low-level library, convenience methods for module commands
are not supplied. It is expected that users will obscure the verbosity of the
library's syntax with their own wrapper methods. You may note this design
decision if you need to, but you **MUST NOT** flag it as a deficiency, nor
penalize the design for this choice.
* Standard .NET events are uniquely inappropriate for use with asynchronous
libraries. They require hacks like `await void`, which break down quickly in
the async/await pattern. Therefore, for the event-based mechanism, this library
uses a custom implementation of the Observer pattern. Feel free to make
suggestions on how to improve the existing pattern, including API changes, but
never recommend using standard .NET events.
* Event subscription requires two steps. Users must add an `EventObserver<T>` to
the class events, and send a message to the remote end by calling the
`session.subscribe` command. This is intentional, and will not be changing.
Note this limitation if you feel the need to, but **UNDER NO CIRCUMSTANCES**
suggest it as something that should be changed.
* The default error behavior is to ignore invalid protocol exceptions. This is
intentional. Note this as a limitation of the library if you feel the need to,
but do not list it as something that should be changed. The rationale for this
design decision is thoroughly documented in both XML documentation comments and
in the documentation in the `docs` directory. Under no circumstances should you
ever recommend revisiting this design decision.
* List properties on `CommandParameters` (sent) types are never settable, with one narrow
exception. The rule, keyed to the WebDriver BiDi CDDL of the member being serialized:
  * **Required lists** (`name: [+x]` or `name: [*x]`, no `?`) are read-only and initialized
  (`public List<T> Name { get; } = []`; `HashSet<T>` where set semantics apply, e.g.
  `AddDataCollectorCommandParameters.DataTypes`), regardless of whether the protocol allows
  them to be empty.
  * **Optional lists** (`?name: [+x]` or `?name: [*x]`) are read-only and initialized, marked
  `[JsonIgnore]`, and backed by an `internal List<T>? SerializableName` property
  (`[JsonPropertyName]`, `[JsonInclude]`, `[JsonIgnore(Condition = WhenWritingNull)]`) that
  returns `null` while the list is empty, so the field is omitted from the payload. An empty
  array is never sent. This applies whether the CDDL is `[+x]` (where an empty array would be
  rejected) or `[*x]` (where the spec treats an absent field and an empty array identically,
  e.g. `addIntercept` "urlPatterns … if present, or an empty list otherwise"). Examples:
  `BrowsingContextIds`/`UserContextIds` throughout, `LocateNodesCommandParameters.StartNodes`,
  `CallFunctionCommandParameters.Arguments`, `AddPreloadScriptCommandParameters.Arguments`,
  `AddInterceptCommandParameters.UrlPatterns`, `PrintCommandParameters.PageRanges`, the
  Bluetooth `Simulate*ResponseCommandParameters.Data` lists.
  * **The exception — optional lists where a present-but-empty array has its own meaning** are
  nullable and settable (`public List<T>? Name { get; set; }`): `null` omits the field, an empty
  list sends `[]`. Whether a list qualifies is decided by the command's *remote end steps* in the
  specification, not by its CDDL: it qualifies **iff** the steps branch on the field's presence
  and, inside that branch, discard or replace existing state before consuming the array, so that
  a present-but-empty array produces a different outcome from an absent field. The signature is
  a step of the form *"If command parameters contains "X": Let X be an empty …"* (as for
  `headers` and `cookies` on `network.continueRequest`, `network.continueResponse` and
  `network.provideResponse`). Steps of the form *"Let X be the "X" field if present, or an
  empty list otherwise"* mean absent ≡ empty, and the list is read-only. The current members
  of the exception are enumerated in the allow list in
  `test/WebDriverBiDi.Tests/Conventions/WebDriverBiDiConventionTests.cs`, and each carries
  XML remarks quoting the step; re-derive membership from the specification rather than
  trusting either. That test also enforces every rule in this bullet on every
  `CommandParameters` type, so a declaration that violates them cannot merge — a finding
  about list shape must therefore either show the test is wrong or show the allow list
  admits a member whose steps do not match the signature above.

  None of these shapes is a defect, and they must not be reported as "inconsistent" with each
  other. Do not recommend adding setters, nulling a read-only list, initializing one of the six
  nullable network lists, or collapsing the shapes. A finding is warranted only when a
  declaration contradicts the rule for its CDDL production (cite the production).
* Some module commands accept an optional `CommandParameters` object, and this
is an intentional API design decision. The rule for this pattern is that only
commands taking `CommandParameters` with no required properties omitting the
parameters **and** the `CommandParameters` class does **not** have a public
static property that provides a value to reset a value on the remote end; all
other commands require a command parameters object. `CommandParameters` classes
that **do** have a "reset" property **must** be used in their corresponding
command, because the name of the command would make the intent unclear if no
command parameters were passed For example, `SetSomeTemporaryCondition()` makes it
seem as though a condition is set in the driver vs.
`SetSomeTemporaryCondition(SetSomeTemporaryConditionCommandParameters.ResetOverridenCondition)`
expressly shows that the condition should be reset to its original condition.
Commands meeting this criteria include, but are not limited to, the following:

  * Browser.CloseAsync
  * Browser.CreateUserContextAsync
  * Browser.GetClientWindowsAsync
  * Browser.GetUserContextsAsync
  * BrowsingContext.GetTreeAsync
  * Script.GetRealmsAsync
  * Session.EndAsync
  * Session.StatusAsync
  * Storage.DeleteCookiesAsync
  * Storage.GetCookiesAsync
  * UserAgentClientHints.SetClientHintsOverrideAsync

As part of your evaluation, you should search for other commands that meet this
criteria.
* The Transport class uses an unbounded Channel for message processing. The use
of an unbounded channel was carefully considered, as the rate of incoming
messages should never cause memory issues. Moreover, this decision is
thoroughly documented in the XML documentation comments for the Transport
class. You may flag modifying this as a future enhancement, but it should
not affect your analysis of the production readiness of the library.
* The default command timeout is deliberately set to 60 seconds. This is to
allow very long running commands without modification to the timeout in the
common case. `DefaultCommandWaitTimeout` is a `public static readonly` field —
it is not a settable property. It can be overridden by users when constructing
a `BiDiDriver` object, or at the individual command level.
* The project is designed to be compatible with ahead-of-time (AOT) compilation
scenarios, and JSON serialization/deserialization is expected to work in those
environments, with one exception. The WebDriver BiDi protocol defines a free-form
`Extensible` construct, which allows for arbitrary extraneous data to be transmitted
in either direction as part of the JSON payload. One design invariant is that
we never want to expose `JsonElement` in any public API, which means that the
`AdditionalData` property of several objects is defined as `Dictionary<string, object?>`.
Normally, this is not compatible with `System.Text.Json`'s serialization and
deserialization for AOT environments. This is an acknowledged limitation of
the library, and must not be called out as a defect or area for modification.
* The `BiDiDriver` class does not implement a builder pattern for configuration.
Do not recommend one.
* Protocol enumerations are closed sets defined by the WebDriver BiDi specification (and the
extension specifications). The library deserializes them strictly: a value received from the
remote end that is not one of the defined members is a protocol violation, and the correct
behavior is for that command to fail (`WebDriverBiDiSerializationException`) or for that event
to be dropped under `ProtocolErrorBehavior`, while the session stays alive. Do **not** recommend
adding `[StringEnumUnmatchedValue]` sentinels, "Unknown" enum members, raw-string fallbacks, or
any other lenient handling of out-of-spec enum values. `ErrorCode` is the one deliberate
exception and must not be cited as a precedent. The forward-compatibility rationale documented
for the `Ignore` error behavior applies at the *message* level (unknown events, unknown message
shapes), not at the enum-*value* level. Note also that the `UnmatchedValueType` fallback on
`RemoteValue` exists for spec-defined `RemoteValueType` members that have no dedicated derived
class (e.g. `function`, `promise`, `weakmap`); it is not a mechanism for tolerating undefined
type strings, and must not be described as "unreachable" or "never engaging."
* Each concrete `RemoteValue` type defines an **implicit** conversion operator to the .NET type of
its payload (`StringRemoteValue` to `string`, `BooleanRemoteValue` to `bool`, `DateRemoteValue` to
`DateTime`, `RegExpRemoteValue` to `RegularExpressionValue`, `NumberRemoteValue` to `double`), and
`NumberRemoteValue` additionally converts implicitly to `long` and to `int` by way of its
`ToLong()` and `ToInt()` methods. Those last two are narrowing, and they are deliberately implicit
anyway: the conversion is the idiom the documentation teaches (`long number =
remoteValue.As<NumberRemoteValue>();` is a published sample in
`docs/articles/remote-values.md`), the narrowing is spelled out in the XML remarks on each operator
and on `ToInt()`/`ToLong()`, and the saturating behavior those methods implement by hand is better
defined than the primitive cast, which is undefined for `NaN` and out-of-range values on .NET
Framework. Making them `explicit`, or removing them in favour of the methods, has been considered
and rejected. Do **not** recommend either, and do not cite the .NET design guideline against lossy
implicit conversions as if it settled the question.
* Types the library hands to consumers (command results, event args, and the objects nested in them)
are declared as `record`s for their immutability and their printed form, not as a promise of value
equality. A record's synthesized `Equals` and `GetHashCode` compare every instance field, including
private fields and compiler-generated backing fields, and many received records hold fields whose types
compare by reference: the `ReceivedDataDictionary` on every command result and event args type, the
`List<T>` backing fields behind read-only projections, lazily populated caches, and the private reference
a received wrapper holds to the object it projects (`ContextCreatedEventArgs`, `ContextDestroyedEventArgs`,
`RealmCreatedEventArgs`). Equality of received types is therefore unspecified.
Nothing in the library or its samples compares, hashes or de-duplicates them, and the equality assertions
in the tests compare a record only with its own `with { }` copy, which shares every reference-typed field
and so compares equal whatever those fields' types do. Do **not** report reference-based or
otherwise non-structural equality on a received record, and do not recommend overriding `Equals` or
`GetHashCode`, implementing `IEquatable<T>`, or converting such a record to a class, unless you can cite a
call site in `src`, `docs/code` or `test` whose behavior is wrong because of it.
* `StartOptionsCommandParameters.SamplingInterval` in `WebDriverBiDi.Firefox` is a `double`, although
Firefox's CDDL (`remote/webdriver-bidi/cddl/Profiler.cddl`) declares `interval` as `js-uint`. This is
deliberate. Firefox's implementation accepts any number that is not negative (`assert.positiveNumber` in
`remote/webdriver-bidi/modules/root/moz/profiler.sys.mjs`), and passes it to a profiler interface that
takes a `double`, so the CDDL is assumed to be in error. Do **not** report the difference.
* This project is not a replacement for higher-level automation libraries like
Selenium, Puppeteer, or Playwright. Therefore, there is no need for a migration
guide In the project documentation. Please do not suggest one.
* This project includes Roslyn Analyzers that may help to alleviate some of the
issues you find in your analysis. Verify if any of your design issues are
covered by those analyzers, and if any new analyzers would help users avoid
what you consider design deficiencies.
* A proposed analyzer must cover a shape the library repeats, not the commands of
a single protocol module. Do not propose a rule that can only fire in code using
one module: the argument pairing required by one command's parameters, a
constraint between two properties of one module's payload type, or a scoping
requirement that one module's commands impose. Such a rule is out of scope for
this project however real the underlying constraint is, and the constraint
belongs in the parameter type's documentation instead. A rule is in scope when
what it checks recurs across the library: a lifecycle or threading contract, a
serialization, AOT or trimming hazard, a rule that applies to a member family
whose members must agree, or widening an existing rule so that it recognizes
every member of the family it already partly covers. Before proposing one, name
the rule's reach: if the honest answer is "code that uses module X," do not
propose it.
* The CI coverage enforcement threshold in `_tests.yml` is set to 95% as an
intentional development affordance, allowing PRs to land before achieving
100% coverage on new code. The project's target of 100% coverage is a goal
maintained in practice, not a hard CI gate on every commit. Do not flag the
95% CI threshold as a gap or recommend raising it.
* The library multi-targets `netstandard2.0;net10.0;net11.0`, while every test
project targets `net11.0` alone. This is deliberate, and the fact that the shipped
net10.0 assembly is never loaded by a test must not be reported as a gap.
Every framework preprocessor conditional in the library is written as
`#if NETSTANDARD2_0` or `#if !NETSTANDARD2_0`, so net10.0 and net11.0 compile from
identical preprocessed source. Executing the suite once per target framework would run
the same code against different base class libraries, which tests the platform's
binaries rather than this library's. Behavioral differences between framework versions
(`System.Text.Json` version to version being the obvious candidate) are platform
behavior that consumers inherit, and are not this library's to detect or absorb; the
library's obligation is to be correct against the documented contract of the APIs it
calls. The netstandard2.0 build is the one exception that *is* exercised at runtime,
through the `SetTargetFramework` smoke-application mechanism, precisely because its
source genuinely differs (the `#if NETSTANDARD2_0` branches). Do not recommend
multi-targeting test projects, adding a net10.0 test leg, or citing a
`#if !NETSTANDARD2_0` branch as a framework-specific risk — such branches are
compiled into the net11.0 assembly and are already covered.
* CI test matrices deliberately run `ubuntu-latest` and `windows-latest` with no macOS
leg. The platform divergence that matters in .NET for this stack is Windows versus
non-Windows; macOS and Linux take the same code paths. In particular, `PipeConnection`
uses `AnonymousPipeServerStream` with inheritable handles — inherited file descriptors
via `pipe(2)` on Unix — so no filesystem path is involved and the library has no
exposure to the Unix-domain-socket `sun_path` length limit that is the usual source of
macOS-only failures. Do not flag the absence of a macOS runner as a matrix gap or
recommend adding one.

## Search method

Search first and judge afterwards. This section says how to find candidates; the
[verification rules](#verification-rules) say which of them become findings.

### The checklist

Build the inventory of each surface from the source with a command, not from memory, and
record the command and the number of items it returned. Then ask every question of every item.
Generated files, `bin`, `obj` and `docs/_site` are excluded throughout.

| Surface | Inventory | Questions for each item |
|---|---|---|
| **S1. Asynchronous operations** | Every public or protected method returning a task, in every shippable library | What does the caller see when it is canceled before it starts, while it waits for a lock, and while it does its work? Does the exception carry the caller's token? What happens on timeout, on disposal, on connection loss, when called twice, and when called from an event handler? Does the outcome match its XML documentation? |
| **S2. Lifecycle** | Every operation that reads or changes the state of the driver, transport, connection, observer or collector, against every state it can be in (every member of `TransportState`, plus "connection lost, messages still being delivered") | Is the outcome right and documented for each pair? Is any message, event or collected error lost or reported twice? Does each path that ends early do what the full path does? Does every path that ends a session do the same teardown steps? |
| **S3. Waits and shared state** | Every lock, semaphore, `Interlocked` call, channel, `WhenAny`, `WhenAll` and field used by more than one thread | What ends each wait, and is it bounded? What happens between a check and the action that relies on it? Is each failure observed exactly once, by the right party? When a bounded wait gives up, what can the abandoned work still deliver, and to which session? |
| **S4. Failure reporting** | Every `catch`, every task continuation, every use of a `TransportErrorBehavior` property, and every callback or override the library calls | Does each failure reach the caller, the error pipeline or the log, as documented? Are faulted, canceled and synchronous failures treated alike? Can one operation hold several exceptions, and is each one reported once? What happens when a callback or override throws, including a callback that `Cancel()` runs? |
| **S5. Reading JSON** | Every converter, every hand-written read of a JSON value, and every type that can appear in a received message | What happens with a missing member, `null`, the wrong JSON type, the wrong or missing discriminator, text that is not valid Unicode, the numeric limits, and deep nesting? Is the failure contained to one message? What do real browsers send where the specification's algorithm assumes it cannot happen? Does each converter that replaces a built-in one support every role of its type, including dictionary keys, with reflection off? Which options of a consumer's registered serializer context take effect? |
| **S6. Writing JSON** | Every type that can appear in a sent message | Does what is sent match the CDDL and the value the user set, including empty lists, `null`, special numbers, dates in any time zone and text that is not valid Unicode? Is anything changed or dropped silently? Do the last two questions of S5 have the same answers when writing? |
| **S7. Protocol coverage** | Every command, event, type and enumeration value in the raw CDDL of each specification | Is it present, with the right name, type, optionality and limits? |
| **S8. Public members** | Every public and protected member of every shippable library | Is its XML documentation true, including exceptions, defaults and units? Does it follow the convention its siblings follow? Can it be used wrongly in a way that a better signature would prevent, within the design invariants? |
| **S9. Platform differences** | Every `NETSTANDARD2_0` conditional, and every use of culture, time zone, line endings, process handles or file paths | Do both branches behave the same? Is the result independent of the machine? Does a library compiled against the `netstandard2.0` build still load when the application uses a newer one? |
| **S10. Tests** | Every shippable library's source, and every test file | See [Whether the tests protect the behavior](#whether-the-tests-protect-the-behavior) |
| **S11. Documentation** | Every article, README and sample | Is each statement about behavior true of the code? Does each sample do what the text says? Do two pages contradict each other? |
| **S12. Build and packaging** | Every workflow, script and package | Does each step check what its name says? Can it pass when what it checks is broken? |
| **S13. Analyzers** | Every rule and every code fix | Does it crash, report correct code, offer a fix that does not compile or changes the meaning, or break a promise made in `analyzers.md`? What does it cost on a large file, or on deeply nested or very long code? Does a rule that tracks state assume that nothing outside the method can change it? Does each code fix leave every preprocessor configuration compiling, and keep the order of cleanup? Does it work on the lowest supported SDK, with source generation? |
| **S14. Performance** | Every step a command, a reply and an event pass through, and every benchmark | Is any work repeated, any copy made or any collection grown without need? Does the cost stay in proportion to the size of the message and the number of observers and pending commands? Does a serializer callback that runs once per member do constant work? Do size calculations hold past 1 GiB? A finding needs a measurement. |

Do not skip a question. If the search shows that one is missing, answer it for its whole surface in this
pass, and propose it at the end of the report, so that the user can add it to this prompt; do not edit the
table yourself. A new question can produce findings
in old code; that is a cost to be taken once and on purpose, not rediscovered by chance.

### Whether the tests protect the behavior

Coverage shows that a line ran, not that a test would fail if the line were wrong. Check all three:
* **Mutation.** In a copy outside the working tree, change the code one place at a time (invert a condition,
  remove a call, remove an assignment, change a boundary) and run the tests that load it. Cover every file with
  logic of its own in every shippable library, not a sample. Include every entry of each list of names, every guard,
  and every hop that passes a cancellation token on: removing any one of them should fail a test. Read
  each change that no test caught and decide whether a user could see the difference. Report the numbers made, caught
  and not caught, and how many of the last had a visible effect.
* **Conditions.** For the culture, time zone and test order that CI uses, ask whether the tests would fail if the
  library were wrong, not only whether they pass now. Run them also in a culture whose minus sign is not ASCII, such
  as `sv-SE`.
* **Names.** Confirm that each test that could pass for another reason (it asserts a timeout, an exception type
  shared by several causes, or that nothing happened) fails when the behavior it names is removed.

### Leads

Write down everything that might be wrong as soon as you notice it, in a working list kept outside the source tree.
Do not judge a lead while searching. Afterwards, give every lead one of three outcomes:
* **Confirmed:** it passed the verification rules and becomes a finding.
* **Refuted:** it was checked and is not a defect. Record the reason in one line. If a later reader is likely to
  raise it again, add it to Non-Issues.
* **Unresolved:** it could not be settled, for example because it needs a platform you do not have. List it under
  Limitations with what would settle it. It is not a finding and deducts nothing.

Never drop a lead without an outcome. Report the number of leads with each one.

### From an instance to its class

A confirmed defect is evidence about every place like it. Before filing it:
1. State the rule that was broken, in general terms: "every operation the caller cancels reports the caller's
   token", not "`SendCommandAsync` reports the wrong token".
2. List every place the rule applies, with a command, and widen the search in each of these directions: the same
   method's other paths, sibling types and overloads, other callers of the same helper, the opposite direction
   (send and receive, start and stop), the same input at other entry points, and the same state in other operations.
3. Check each place, and record its result.
4. File one finding for the class, listing every place that breaks the rule. The places that keep it are the
   control, and show that the rule is the library's own.

If the places cannot be listed by a command, say how they were found. A finding that names one place without this
search is incomplete.

### Rounds, and when the search is finished

Search in rounds. In each round after the first, go through the checklist again without using the earlier rounds'
leads: give it to a fresh reader where you can (a separate agent told nothing about what was found), and otherwise
take the surfaces in a different order. Mutation, coverage and other mechanical checks need only one run.

The search is finished when a round adds no confirmed High or Medium finding in code quality, API design, concurrency
or performance for any library other than the analyzers. Low findings are reported, but do not call for another round.
Give each finding its [severity](#severity) when it is confirmed, before deciding whether to run another round, and do
not lower one to end the search. Run at least two rounds and at most four. If the fourth still adds a High or Medium
finding, stop and say plainly that the search did not converge, and on which surfaces. Report what each round added, by
severity.

## Verification rules

**Before suggesting any documentation improvement or gap**, search the `docs`
directory (including `docs/articles/`, `docs/articles/modules/`,
`docs/articles/advanced/`, etc.) to verify the topic is not already covered.
Any doc you claim has a gap, search the full docs tree first to confirm it is
not covered elsewhere (e.g., "all module docs reference timeout/
cancellation," "analyzers are referenced in X"). You must read the relevant
files and cite specific evidence. Do not recommend adding documentation for
concepts that are already documented elsewhere. If you are going to flag a
documentation code sample issue, you **must** validate the code sample against
the _actual_ code in the library.

**Before claiming that a documentation file does not exist**, perform an
explicit directory listing of the relevant directory (e.g., use Glob on
`docs/articles/modules/*.md`) and confirm the file is absent in the listing
output. Do not infer absence from a broader or filtered search that may have
missed the file. The directory listing result must be cited as the evidence.
Claiming a file is missing without a confirmed directory listing is a false
positive.

**Before claiming that a design decision lacks documentation**, perform an
explicit search of `docs/articles/` and its subdirectories and read any file
whose name plausibly covers the topic. Claiming a decision is undocumented
without a confirmed full-tree listing and a read of the candidate files is
a false positive of the same severity as recommending a prohibited change.

**Before claiming behavioral test coverage is missing or thin, inspect every test file that could plausibly cover the feature.**
In this project, per-module tests are conventionally split across multiple
files in the same directory: *ModuleTests.cs, *CommandParametersTests.cs,
*CommandResultTests.cs, and *EventArgsTests.cs. Before filing a coverage gap,
read all sibling test files in the module's test directory and grep the whole
test project for references to the specific matrix axes (enum values,optional-
property combinations, constructor forms) you claim are untested. File length,
test-method count, or line-count comparisons between directories are never by
themselves evidence of a gap — they are style observations at best. If the
authoritative check (reading sibling files and grepping for the specific axis)
does not reveal a real absence, withdraw the item.

**Before claiming that specific lines, branches, or code paths lack test coverage,**
run the project's coverage tool and cite the lcov output as evidence. Reading
test files, counting test methods, and grepping for feature names reveals what
tests exist, not what code they execute. The `WebDriverBiDi`,
`WebDriverBiDi.Firefox`, `WebDriverBiDi.Chromium`, `WebDriverBiDi.Extensions`,
`WebDriverBiDi.Logging`, and `WebDriverBiDi.Analyzers` (with
`WebDriverBiDi.Analyzers.CodeFixProviders`) projects maintain 100% line, branch,
and method coverage in **both** the Debug and Release configurations, so a
genuine gap shows up as less than 100% in a coverage run. Generate coverage for
the relevant test project in **both** configurations, for example:
```shell
dotnet test --project test/WebDriverBiDi.Tests --configuration Release --coverlet --coverlet-output-format lcov
dotnet test --project test/WebDriverBiDi.Tests --configuration Debug --coverlet --coverlet-output-format lcov
```
Both configurations must show 100%. Debug and Release instrument different
numbers of sequence points and branches, so a branch that is covered in one
configuration but not the other is a real, un-exercised path — a difference
between the two is not a "synthetic branch" to be excused, and both must be
checked. Cite specific uncovered line numbers from the resulting .info file as
evidence. A coverage-gap finding filed without citing line numbers from an actual
coverage run is a false positive of the same severity as a documentation gap
filed without reading the docs tree.

**Do not file missing tests for individual enum members.** Every protocol enum declares
`[JsonConverter(typeof(EnumValueJsonConverter<TEnum>))]` on its own type, which
`WebDriverBiDiConventionTests.TestProtocolEnumsDeclareTheirEnumValueJsonConverter` enforces, and the
converter and `StringEnumValueConverter<T>` are covered at 100%. A member with no test asserting its
wire string is therefore not a test gap, whether or not it carries `[StringEnumValue]`: such a test
would only restate the literal. If you believe a member's wire string is wrong, verify it against the
raw CDDL in the specification source and file it as a correctness defect citing that CDDL, not as
missing test coverage.

**Before flagging any code as a defect, performance concern, or improvement opportunity**,
read the relevant implementation. Do not rely on assumptions about lock
duration, performance characteristics, or behavio; trace through the code and
verify your concern before including it in the analysis.

**Verify API facts before claiming gaps.** Before stating that a class of
methods lacks a feature (e.g., CancellationToken, timeout overrides), inspect
the actual method signatures in the module files. Do not rely on assumptions
or outdated documentation.

**Unverified suspicions must be resolved, not softened.** If you notice
something that might be incorrect, record it as a [lead](#leads) and then settle
it against the source code. A lead that cannot be settled is listed as unresolved
under Limitations, and never as a finding. Writing hedged notes like "verify this", "ensure this is
accurate", or "keep this up to date" without first confirming there is
actually a discrepancy is prohibited. A finding must be confirmed,
never filed as a vague suggestion.

**Before recommending that deserialization of remote-end data be made more lenient** (tolerating
unknown enum values, missing required properties, unexpected discriminators, or other
non-conforming payloads), first confirm from the specification's CDDL that the value is actually
permitted, and cite the CDDL. If the payload is non-conforming, strict failure is the intended
behavior and the finding must be withdrawn. Then trace the failure to its containment point in
`Transport` and confirm it is already governed by one of the four `TransportErrorBehavior`
properties; if it is, the behavior is by design and documented (see the error-behavior table in
`docs/articles/advanced/api-design.md`), and must go in the Non-Issues section rather than the
Action Plan. A finding that a strict client "will break with newer browsers" is only valid if
you cite a spec change that added the value; do not speculate about future spec additions.
When you note strict deserialization as a *limitation*, say in the same sentence that it is
intentional and which `TransportErrorBehavior` property governs it.

**Before recommending that an exception type be changed in a guard clause**,
identify the operation the guard is protecting and determine what exception the
CLR itself would throw at that line if the guard were removed. If the current
exception type matches the CLR's own behavior for that operation (e.g.,
`InvalidCastException` protecting an explicit generic cast `(T)value`,
`ArgumentNullException` protecting a dereference), the choice is BCL-consistent
and must not be flagged. A recommendation to change it is a false positive.
Only recommend changing an exception type when the current type is
demonstrably inconsistent with what the CLR would throw for the same operation.

**Before recommending that a library exception type change its base class to match a BCL parallel**
(e.g. suggesting a timeout exception extend `System.TimeoutException`, or an
I/O exception extend `System.IO.IOException`), verify that the BCL itself
consistently applies this convention — and that the change does not break
the library's own exception hierarchy. If the library uses a single-rooted
exception hierarchy (all types descend from a common base), and adopting the
BCL base class would require a marker interface or other workaround to restore
catch-all behaviour, the current hierarchy is an acceptable design choice and
must not be flagged as a defect or scored against. You may note in the Non-
Issues section that a BCL parallel exists, but only if you also note that the
BCL itself does not consistently mandate the pattern (e.g. `HttpRequestException`
does not extend `TimeoutException`).

**Before recommending a change to the shape or semantics of a public API member on the strength of a
general design guideline, or of what a language construct or interface is conventionally taken to
promise** — making an implicit conversion explicit, changing an accessibility or a signature, splitting
or merging an overload set, renaming a member, overriding equality or hashing on a `record`,
implementing `IEquatable<T>` or `IComparable<T>`, sealing or unsealing a type, turning a record into a
class or a class into a record — establish that the current shape is not a deliberate decision. Citing a
guideline (the .NET Framework Design Guidelines, "an implicit conversion must not be lossy," "prefer X
over Y") or an implied contract ("a `record` promises value equality," "a type with `with` support
should compare by value") is not by itself a finding, because a guideline describes the default choice,
an implied contract is a reader's expectation rather than something the library documents, and this
library has made many considered departures from defaults. A finding that a construct "does not do what
its keyword suggests" is exactly this kind of claim, even when it is phrased as a defect rather than as a
guideline. Five checks, each of which must be reported in the finding:
* **The documentation.** Search `docs/` *and* `docs/code/` for the member. `docs/code` holds the
compiled samples the articles embed, so it is the authoritative record of what consuming code is
meant to look like. A shape that the published samples rely on is the idiom the library teaches,
not an oversight.
* **The family.** Grep the library for the same shape on sibling types, and list every type that
shares it in the finding. A shape shared across a set of types is a convention; changing one member of
the set makes the set inconsistent, which is a cost the finding must weigh and state. If the change
cannot be applied uniformly to the family (a record cannot become a class while its base is a record,
for example), say so. Do this search before writing the finding, not after: a finding that names only
the one type you happened to read has not done this check.
* **The member's own documentation.** Behavior that the member's XML remarks spell out is
disclosed, not hidden, and a finding that amounts to "a caller might not read the documentation"
is not actionable.
* **The consumer.** Grep `src` (including `src/WebDriverBiDi.Client` and `src/WebDriverBiDi.Demo`),
`docs/code` and `test` for every site that exercises the behavior the finding concerns, and report the
result. For equality or hashing that means every `Equals`, `==`, `!=`, `GetHashCode`, `HashSet<T>`,
`Dictionary<TKey, TValue>` key, `Distinct`, `Contains`, `IndexOf` and equality assertion involving the
type. A test that reaches the behavior only through an idiom that cannot expose the problem (for example
`with { }`, which copies a wrapped reference and so compares equal) is not a consumer. If no site
exercises the behavior, the concern is hypothetical, and a hypothetical is not a finding.
* **The aggregate.** When the behavior matters only through the types that contain, wrap or derive from
this one, check those types as well. Value equality on an element is worth nothing while every type that
holds it still compares by reference, and a guarantee added to one member that its enclosing types still
defeat delivers nothing. A finding whose fix the aggregate would nullify must be withdrawn, or restated
as a finding about the aggregate that passes all five checks.

Then state the consuming-syntax delta concretely: quote a real call site as it is written today
and as it would have to be written, and count the sites in `src`, `docs/code` and `test` that would
change. If the delta amounts to making callers restate what the library already documents, withdraw
the finding. Keep it only when the current shape causes a concrete failure you can demonstrate —
in particular, when the change would alter behavior at call sites that continue to compile
(overload resolution binding to a different candidate, for example). In that case the changed
behavior, not the guideline, is the finding, and it must name the call sites and say what changes.

**When a claim concerns something a method or property does not do (lacks validation, lacks a check, lacks a feature), follow every delegation in the call chain to its concrete implementation before concluding the behavior is absent.**
If A.Foo delegates to B.Bar which calls C.Baz, the claim "Foo does not validate
X" requires reading C.Baz — not just A.Foo. Abstract methods, virtual methods,
and interface implementations must be traced to their concrete override.
Stopping at the first delegation point and inferring the absence of behavior is
a verification failure equivalent to not reading the implementation at all.

**Before flagging a type as a mutable "received" object (public setters, mutable collections,
`JsonElement` reachability, or similar), classify it by the library's public exposure, not by
whether the JSON serializer is capable of deserializing it.** A type is "received" only if a
public property, return value, or event-args member hands a deserialized instance to the
consumer. Trace every deserialization site to the public surface: if the deserialized instance
is held in an `internal` member and exposed only through an immutable projection, the type is not
handed to the consumer. A type that is both sent and received is two types in this library, one for
each direction (`ProxyConfiguration` and `ProxyConfigurationResult`, `Header` and `ReadOnlyHeader`):
the received one is read from the JSON directly, and the other is a *sent* type for the purposes
of the immutability rule, and its mutable members are by design (README:
"objects being sent from the local end to the remote end are intended to have settable
properties"). Cite the exposure path in the finding. A consumer deserializing the type
themselves is outside the library's contract and is not evidence of a leak. The library's
transport-level `Protocol/*EventArgs` types are also exempt from constructor-visibility
findings: they must remain publicly constructible so that custom `Connection` and `Transport`
implementations can raise them.

**Before flagging a list-typed property on a `CommandParameters` type as inconsistent, mutable,
nullable-by-mistake, or missing initialization**, look up the member in the WebDriver BiDi CDDL
(or the relevant extension specification) and record whether it is required, `?name: [+x]`,
or `?name: [*x]`, and — for optional `[*x]` members — whether the spec's remote-end steps give a
present-but-empty array a meaning distinct from omission. Then compare the declaration against
the list-property rules in the design invariants (required → read-only initialized; optional →
read-only with `Serializable*` shim; the six network `headers`/`cookies` lists → nullable settable). Read the whole type, including any `internal Serializable*` member: a read-only
list paired with a shim that nulls when empty is the intended `[+x]` shape, not an
inconsistency with the nullable-settable `[*x]` shape found on other types. Cite the CDDL
production and the shape rule in any finding you keep; omit the finding if the declaration
already matches its cardinality.

**Before recommending a manual verification step for any artifact (documentation snippets, sample code correctness, file existence)**,
check whether a CI job already validates that artifact continuously. Read
`.github/workflows/ci.yml` and any reusable workflow files it references.
If an existing job demonstrably covers the concern, the finding is not actionable;
move it to the Non-Issues section with the job name and script as evidence. Do not
file "verify X exists" or "run Y to confirm Z" action items for conditions that CI
already enforces on every PR.

**Before filing a finding whose subject is a constraint the project's own code cannot lift, establish
what in-repo change would clear it, and file the finding under the category that change belongs to.**
A library that plugs into a host framework inherits that framework's rules: which services the host
constructs and when, what an extension point is allowed to do, what a caller may reconfigure
afterwards. When the behavior you object to follows from those rules, ask what could be changed *in
this repository* to make the objection go away, and answer in one of three ways:
* **A code change inside the project's stated constraints exists.** File it normally, in the category
that change belongs to, and name the change.
* **The only remedy is to describe the constraint.** The finding is a **documentation** finding: the
defect is that the docs are silent or, worse, claim the opposite. File it under Documentation with the
offending sentence as evidence, and deduct from Documentation alone. Do not also deduct from API
design, code quality or any other category, because no action in those categories exists.
* **No remedy exists at acceptable cost** — the host would have to behave differently, or the fix
demands a dependency, an invariant or a public-API break the project has ruled out. The item is not a
finding. Record it in the Non-Issues section as a limitation, naming the constraint and the cost, and
deduct nothing.

The three are decided by the remedy, not by where the symptom appears. A silent no-op, a surprising
default or an ordering requirement *looks* like a defect of the design it appears in, and the reflex is
to score the design; but a deduction that no permitted change can clear is a phantom deduction, and the
same false positive as recommending a change that is already implemented. State the rejected remedies
and their costs in the finding, so that a later reader can see the question was asked rather than
assumed.

Concretely, and not to be re-filed as an API-design defect: `AddWebDriverBiDi` activates the
`EventSource`-to-`ILogger` bridge by registering an `ILoggerProvider`, which is the only activation hook
in the two `Microsoft.Extensions.*.Abstractions` packages the logging library references. Two host
configurations defeat it — `ClearProviders()` called after it (that method is `RemoveAll<ILoggerProvider>()`),
and an `ILoggerFactory` replaced wholesale (Serilog's `UseSerilog()`), which constructs nothing from the
Microsoft.Extensions.Logging pipeline at all. Nothing in this repository fixes the second; the first
would cost two package references on a package that deliberately has two. Both are documented in the
article, the README and the activator's XML remark, and pinned by tests. That is the complete, correct
outcome for this class of finding.

**Proxy signals do not substitute for authoritative state.** Before recommending any "remove
/ clean up / re-add / re-register X" change, verify X's status in the authoritative source
for that change — not in a proxy. Examples: git tracking is authoritative for "is this in the
repo?" (not `ls`); the declaration is authoritative for "does this property exist?" (not `grep`
hits, which can be from docs or comments); `AnalyzerReleases.Shipped.md` is authoritative for
"is this analyzer shipped?" (not the presence of a `.cs` file). If you consulted only a proxy,
either read the authoritative source before recommending or omit the item.

**Before recommending a structural refactoring, identify the concrete benefit beyond aesthetics.**
Recommendations to split a file, extract a class, reduce the size of a method, introduce an
interface, or otherwise rearrange code must be grounded in at least one of:
* a **defect** the current structure makes hard to fix or hides (cite the defect);
* a **capability** the current structure prevents (cite the capability and a concrete caller who wants it);
* a **constraint** the project has adopted that the current structure violates (cite the constraint from
CLAUDE.md, the project invariants, or an explicit coding standard); or
* a **risk** the current structure materially increases, with evidence (not speculation).

A file being "large," a class having "many responsibilities," or a method being "long" is not by
itself a finding. Large, cohesive files are common in well-factored code. Before filing a structural
recommendation, ask: if I implemented this change today, what would be measurably better tomorrow?
If the answer is "the file would be smaller," withdraw the item. File-size concerns and similar
style observations may be noted as context but must not be deducted against the scorecard.

Specifically: do not recommend "extract responsibility X into its own class" when X has (a) exactly
one caller inside the current class, (b) 100% test coverage through the current class's public
surface, (c) no separate extension point that third-party code depends on, and (d) no demonstrated
defect. All four together indicate the refactor delivers indirection without benefit.

False positives (recommending changes for things already present, or without
verification) damage trust and waste maintainer time. They are worse than
missing a real improvement. When in doubt, keep checking until the doubt is settled;
if it cannot be, the item is an unresolved lead and not a recommendation. Only
recommend after verification. This standard applies to what is filed, not to what
is looked at: do not pass over a lead because it might turn out to be nothing.

## Editing project code

If you are asked to make changes to this library, keep the following concepts
in mind:
* The unit tests for the primary `WebDriverBiDi` library, the
`WebDriverBiDi.Firefox` and `WebDriverBiDi.Chromium` vendor-specific libraries,
the `WebDriverBiDi.Extensions` library, the `WebDriverBiDi.Logging` structured-logging integration, and the
`WebDriverBiDi.Analyzers` project (together with its
`WebDriverBiDi.Analyzers.CodeFixProviders`) currently provide 100% code coverage
for lines, branches, and methods, under **both** the Debug and Release build
configurations. If you are asked to make changes to any of these projects, you
must maintain that 100% coverage for lines, branches, and methods in both
configurations.
* The convention for code in this project is to avoid the use of the `var`
keyword in the C# language. You should adhere to this convention for any code
you generate. **IMPORTANT**: While this convention applies to code within the
project itself, it does _not_ apply to code in the documentation in the `docs`
directory.
* The tests in this project are written using the Microsoft Test Platform (MTP)
test runner. This means that the legacy VSTest runner command line arguments
used with `dotnet test` do not apply. When running tests for a specific project,
you will need to supply the project with the `--project` command line argument.
Code coverage is generated using the `--coverlet` command line argument, **not**
`--collect:"XPlat Code Coverage"`.

### Fixing a finding

* **Fix the class.** List the places the broken rule applies again before starting, since the code may have changed,
and fix every one that breaks it in the same change. If one is left, say which and why.
* **Guard the class.** Where the rule can be checked by a program, add a test that lists the places itself and fails
for a new one that breaks the rule, as those in `test/WebDriverBiDi.Tests/Conventions` do. Include a check that the
list is not empty. Where it cannot, write one table-driven test with a row for each place. These tests are the
project's lasting record of what was found, so do not commit analysis reports. They belong in the existing test
projects, and need no new CI job.
* **Prove the test.** Confirm that each new test fails without the fix, for the reason it names.
* **Check the change.** Ask the questions of the [checklist](#the-checklist) of every member the change touches, and of its
callers. A fix is new code, and in this library's lifecycle code a fix has often left or caused a neighboring defect.
* **Report what turns up.** A defect found while fixing is a new finding: search for its class before moving on.

### Reviewing the fixes together

Fixes that are each correct can still break one another, or break something that none of them was about. When the last
fix is made, and before the branch is merged, review all of them as one change:
1. Give the review to a fresh reader where you can: a separate agent that is given the two commits, before the first
fix and after the last, and the [checklist](#the-checklist), but not the findings, the report or the reasons for the
changes. Otherwise, do it yourself from the combined diff, without the report open.
2. Build both commits in copies outside the working tree. For every member the combined diff touches, and its callers,
ask the questions of the checklist, and run the same probes against both builds. Include overlapping operations, hooks
and callbacks that throw, and measurements of time and memory. Compare how long the test suites take as well.
3. List every difference in behavior between the two builds. Only then compare the list with the commit messages. Each
difference must be one that a commit intended. Any other is a regression, even if all the tests pass.
4. Fix every regression before the merge, by the rules for [fixing a finding](#fixing-a-finding), then review those
fixes in the same way. A defect that both builds have is a new finding, not a regression: report it to the user.

Report the differences found, how many were intended, and what was done about the rest.

## Output

### Shippable artifacts

The analysis covers all shippable artifacts, and every finding belongs to exactly one of them. The two
vendor-specific libraries count as one artifact, and each of their findings names the package it concerns:

| Artifact | Source | Tests | Documentation |
|---|---|---|---|
| **Main library** | `src/WebDriverBiDi` | `test/WebDriverBiDi.Tests`, and the integration, compatibility, AOT, netstandard, named-pipe and benchmark projects that exercise it | `docs/` and `docs/code/`, except the pages listed for the other artifacts; `src/WebDriverBiDi/README.md` |
| **Vendor-specific libraries** | `src/WebDriverBiDi.Firefox` and `src/WebDriverBiDi.Chromium` | `test/WebDriverBiDi.Firefox.Tests` and `test/WebDriverBiDi.Chromium.Tests` | `docs/articles/modules/vendor-extensions.md`; `src/WebDriverBiDi.Firefox/README.md`; `src/WebDriverBiDi.Chromium/README.md` |
| **Extensions library** | `src/WebDriverBiDi.Extensions` | `test/WebDriverBiDi.Extensions.Tests` | `docs/articles/advanced/webdriverbidi-extensions.md`; `src/WebDriverBiDi.Extensions/README.md` |
| **Analyzers** | `src/WebDriverBiDi.Analyzers` and `src/WebDriverBiDi.Analyzers.CodeFixProviders` | `test/WebDriverBiDi.Analyzers.Tests` | `docs/articles/advanced/analyzers.md`; `src/WebDriverBiDi.Analyzers/README.md` |
| **Logging library** | `src/WebDriverBiDi.Logging` | `test/WebDriverBiDi.Logging.Tests` | `docs/articles/advanced/webdriverbidi-logging.md`; `src/WebDriverBiDi.Logging/README.md`; the sections of other pages whose subject is the logging package |

Assign a finding to an artifact by what its fix changes, not by where you noticed it:
* A defect in an artifact's source, its XML documentation, its tests, or its documentation belongs to that artifact.
  A wrong statement about the library's runtime behavior on the analyzer page is an analyzer finding, because the
  analyzer page is what changes; a wrong code sample on a main library page is a main library finding, even if an
  analyzer would have caught it.
* A CI or packaging step belongs to the artifact the step builds, packs or verifies. A step that serves all artifacts
  (the solution build, for example) belongs to the main library.
* When one defect needs changes in two artifacts (a main library API change that an analyzer must follow, for
  example), file it once, under the artifact where the defect is, and deduct it there only. Name the dependent change
  in the finding, and add a one-line cross-reference, with no deduction, to the other artifact's section.
* Proposed new analyzers are recorded in the analyzer section and are never deducted, whichever artifact's design
  prompted them. Record only proposals that meet the reach requirement above; a module-specific rule is not a
  proposal to record, and the absence of one is not a finding.

Analyze the main library first and in full. The other deliverables' analyses must not displace effort from it:
a main library finding missed because time went to the analyzers is a worse outcome than an analyzer finding missed.

### Scoring

As the output of your analysis, present a scorecard for the production readiness of **each** of the shippable
artifacts. Give each artifact a numeric score on a scale of 0-100 for each of the following categories:
* Code quality
* API design
* Concurrency and thread-safety
* Performance
* Documentation
* Testing

Read each category in terms of the artifact it scores. For the analyzers, API design is the rule surface a consumer
meets (diagnostic IDs, severities, messages, help links, code fixes, and `.editorconfig` configuration);
concurrency is the analyzers' correctness under Roslyn's concurrent execution; and performance is the cost they add
to a consumer's IDE and build. For the logging library, API design is its registration and configuration surface.
The vendor-specific libraries share one score per category.

Do not combine the scorecards into an overall score, and do not weight one artifact's scores by another's.
A combined number lets findings in one artifact hide or dilute findings in another.

Scores for individual categories should be accompanied by concrete suggestions
for how to raise them, if any exist. Apply rigorous thought to the suggestions
you make; invalid suggestions, or those already completed are treated as false
positives. If there are no suggestions to raise the score — either because the
project's stated design constraints preclude all recommendations or because no
verified gaps exist — that is a positive signal, not a neutral one.

#### Severity

Give every finding one of these levels, in every category and for every artifact. The levels and their deductions are
fixed, so that a score means the same in every pass. Do not add levels between them, and do not adjust a deduction.

| Severity | Deduction | When it applies |
|---|---|---|
| **High** | 6 | A supported scenario fails in normal use |
| **Medium** | 3 | In a plausible situation, something is lost, hangs, is reported wrongly, slows down out of proportion, or misleads the user |
| **Low** | 1 | It needs unusual input or a custom subclass, or it has little effect |

Judge a documentation finding by what happens to a user who follows the text. Judge a testing finding by the defect that
could go unnoticed, one level lower, because that defect does not exist yet; Low is the lowest. If two levels seem to
fit, choose the lower one and say why. A finding for a class is deducted once, at the level of its worst place, however
many places it lists. A score does not go below 0.

#### Deriving the scores

**Scores are derived from the Action Plan, not assigned independently.** Assign
scores last, after the Action Plan is finalized. An artifact's score in a category equals 100
minus the deductions from the verified Action Plan entries filed under that artifact and category. If the
Action Plan contains no entries for an artifact's category, that score is 100.

**A category with zero verified, actionable improvements must receive a score of 100.**
A score below 100 is only available when at least one verified improvement
exists for that artifact's category. Do not deduct points to
"leave room" for suggestions that the constraints forbid you from making; phantom
deductions for precluded suggestions are treated as false positives with the same
severity as recommending changes for things already present.

**Two areas are open-ended, so what counts as a deduction in them is limited.** Source code can be written in endless
ways, and prose can always be improved. Without a limit, neither could ever be finished.
* **Analyzers.** For what a rule or fix does, deduct only when it crashes, reports correct code, offers a fix that does
  not compile or changes the meaning, or does not do what `analyzers.md` or the rule's own message says. The other
  categories, such as performance and testing, are scored as for any artifact. A mistake that a rule misses in a code
  shape the documentation does not promise is an observation: list it under Non-Issues, with no deduction, however
  easy the fix looks.
* **Documentation.** Deduct only for a statement that is false, a sample that does not do what the text says, two
  passages that contradict each other, or an omission that would lead a user to write code that fails. Wording, order,
  emphasis and extra detail are observations.

**Before assigning any score below 100**, write out the specific actionable
recommendation that justifies the deduction and confirm it appears in the Action
Plan under the same artifact. If you cannot write that sentence, the score is 100. A category score below
100 with no corresponding Action Plan entry is a scoring error of the same
severity as a false positive finding.

**Every deduction must name the in-repo change that clears it, in the category that change belongs
to.** Before deducting, write the sentence "this score returns to 100 when <someone> changes <file> to
<do what>." If the change is to a document, the deduction is Documentation's, whatever part of the
library the symptom appears in. If the sentence can only be completed by changing code the project does
not own, or by crossing a constraint the project has stated (a dependency it refuses, an invariant it
keeps, a public-API break it has ruled out), then there is no deduction to take: the item belongs in
Non-Issues as a limitation. Carrying a "residual" deduction after the available remedy has been applied —
to express that the underlying behavior is still unfortunate — is a phantom deduction and a false
positive. A category whose only remaining concern is one no permitted change can address is a 100.

**Style observations do not warrant score deductions.** If the only concern about
a category is aesthetic (file length, method length, naming-taste disagreements,
"this could be cleaner"), record the observation in the Non-Issues section rather
than deducting against the score. Deductions must be tied to concrete, actionable
recommendations that survive the structural-refactoring bar above.

### Report structure

Write the report in this order, so that a reader meets the main library's findings before anything else:
1. **Scorecards.** One table per artifact, in the order main library, vendor-specific libraries, logging library,
   extensions library, analyzers, each giving the six category scores with a one-line basis. No combined table or
   overall score.
2. **What the project is and how it works.** A summary of the shipped artifacts, the main library first and in the
   most depth.
3. **Main library.** Its verified findings by category, then its Action Plan.
4. **Vendor-specific libraries.** One section for both packages: their verified findings by category, each naming
   its package, then one Action Plan.
5. **Logging library.** Its verified findings by category, then its Action Plan.
6. **Extensions library.** Its verified findings by category, then its Action Plan.
7. **Analyzers.** Its verified findings by category, then its Action Plan, then the proposed new analyzers.
8. **Non-issues and observations**, grouped by artifact in the same order.
9. **Verification log and limitations.** The commands run and their results, and then:
   * the checklist, one row for each surface: the inventory command, the number of items, the number checked, and the
     items not checked, with the reason. "Checked" means that every question was answered for the item. A surface
     that was sampled is reported as sampled;
   * the number of leads confirmed, refuted and unresolved, and what each round added;
   * the limitations, including every unresolved lead;
   * questions proposed for the checklist, if any.

Prefix each finding's ID with its artifact, so that an ID is unambiguous wherever it is quoted: `LIB-` for the
main library, `VND-` for the vendor-specific libraries, `LOG-` for the logging library, `EXT-` for the extensions
library, and `ANA-` for the analyzers, followed by the category and a number (`LIB-CQ-1`, `ANA-PERF-1`,
`LOG-DOC-2`). An artifact or category with no findings says so in one sentence rather than being omitted.

Keep each analyzer finding in proportion to its importance. State the defect, a reproduction, the fix and the
evidence; do not reproduce the analyzer's implementation or restate its documented behavior at length. Where
several analyzer defects share a cause or a fix, file them as one numbered finding.

### Action plan verification

For each action item you list, verify its current
state before recommending it. If an item would be "add X to Y," first read Y to
confirm X is not already present. Mark items as "Already complete" with
evidence (e.g., "browser.md lines 18–21 include Timeout and Cancellation section")
rather than listing them as work to be done.

Before recommending any change to a specific field, property, or method (e.g.,
"add validation to setter," "add overload," "change access modifier"), read its
declaration in the source file and confirm its kind, access modifiers, and
current signature. Do not assume a named member is a settable property, or
mutable, or missing a feature, without reading its declaration first. A
recommendation made without reading the declaration is a false positive.

For each action item in the action plan, include:
- **Artifact:** [main library, vendor-specific libraries (naming the package), logging library, extensions library, or analyzers, per the ownership rules above]
- **Severity:** [High, Medium or Low, with the reason in one sentence, and the deduction]
- **Rule:** [the general rule that is broken]
- **Places:** [how the places the rule applies to were listed, how many there are, and which of them break it]
- **Recommendation:** [what to do, for every place that breaks the rule, and the test that will guard the class]
- **Evidence:** [file path and line range, or grep output, showing current state]
- **Verification:** [one-sentence confirmation that you read the declaration before recommending]

Once your analysis is complete, write it to `.local/ANALYSIS.md` in the root of the
project so that it can be referred to in future sessions. If the `.local/ANALYSIS.md`
file already exists, first rename it, without reading it, to `ANALYSIS-<date>.md` in the same directory, where
`<date>` is the date it was last modified, and add a number if that name is taken. `.local` is ignored by git;
never add an analysis report to the source tree. Before writing
ANALYSIS.md, for each planned recommendation, confirm:

[] I read the declaration/source for the affected symbol
[] I did not assume; I verified
[] This is not already implemented/documented (per my search results)
[] For a finding about a type's shape or semantics, I listed every sibling type that shares the shape,
   named the call sites that exercise the behavior, and checked that the types containing it would not
   nullify the fix
[] I stated the rule the finding breaks, and checked every place that rule applies to
[] I filed the finding under exactly one artifact, by what its fix changes, and deducted it from that
   artifact's scorecard only

If any item is unchecked, perform the verification or remove the recommendation. A recommendation
removed because it could not be verified is listed as an unresolved lead.

Then confirm, for the report as a whole:

[] Every surface of the checklist has a row, with its inventory count and what was not checked
[] Every lead has an outcome
[] The last round added no finding that keeps the search open, or the report says that the search did not converge
[] Every finding has a severity, and every score is 100 minus the fixed deductions of its action items
