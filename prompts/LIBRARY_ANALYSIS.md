# Analysis of WebDriverBiDi.NET

WebDriverBiDi.NET is a .NET client library, written in C#, for the WebDriver BiDi protocol. Find out whether it does what it
promises, and report every place where it doesn't.

The result is a set of verdicts, each with its evidence. No result is preferred: finding nothing and finding fifty defects are
both acceptable, if the work supports it. Don't look for something to report in order to have something, and don't
leave something out because the code looks careful or because the report is already long.

## Ground rules

* **Judge the code as it is now.** Discard any memory of this project. Never open an earlier analysis report (`ANALYSIS*.md`, in
  `.local` or elsewhere) or anything else in `prompts`, and don't use commit messages or history as a source of leads or as
  evidence. A comment, a test name or a document that says the code is correct is a claim to check.
* **Change nothing.** Don't edit, commit or stash anything in the working tree. Build, probe and mutate in a copy outside it. The only
  file you write there is the [report](#report).
* **Scope.** Analyze the shipped libraries:

  | ID | Artifact | Source | Tests |
  |---|---|---|---|
  | `LIB` | Main library | `src/WebDriverBiDi` | `test/WebDriverBiDi.Tests`, and the integration, compatibility, AOT, netstandard, .NET Framework, named-pipe and benchmark projects |
  | `VND` | Vendor-specific libraries | `src/WebDriverBiDi.Firefox`, `src/WebDriverBiDi.Chromium` | `test/WebDriverBiDi.Firefox.Tests`, `test/WebDriverBiDi.Chromium.Tests` |
  | `LOG` | Logging library | `src/WebDriverBiDi.Logging` | `test/WebDriverBiDi.Logging.Tests` |
  | `EXT` | Extensions library | `src/WebDriverBiDi.Extensions` | `test/WebDriverBiDi.Extensions.Tests` |

  Their documentation is in `docs`, in the README files and in XML comments. `src/WebDriverBiDi.Client`, `src/WebDriverBiDi.Demo`
  and `src/WebDriverBiDi.DemoWebSite` are demonstrations, not products. The analyzers have
  [a pass of their own](#the-analyzers), made only when the request asks for it.

## The standard

Judge the code against these, and not against taste or general guidelines. If two disagree, the earlier one decides.

1. **Supported use and guarantees.** `docs/specs/README.md` says where this article is. It sets out what users can rely on, and
   what they must do in return.
2. **The specifications** in `docs/specs`. Every numbered rule applies as written, even if a document is marked as a draft. Code that
   doesn't follow a rule yet breaks it.
3. **The protocol.** The raw CDDL and the remote end steps of WebDriver BiDi and its extension specifications, and the vendors' own
   definitions for the vendor-specific libraries. Read the specification's source (`index.bs`), not a rendered or summarized page.
4. **The library's public documentation**, including XML comments on public members.
5. **The [design decisions](#design-decisions)** below.

### What counts as a finding

A finding is a **demonstrated failure of the standard in supported use**. It is one of these:

| Kind | Meaning | Demonstrated by |
|---|---|---|
| **Broken promise** | The library doesn't do what the standard says | A program that uses only public API, and its output. For the protocol, the JSON and the CDDL or step it contradicts |
| **Broken review rule** | The code breaks a rule marked "Review", or a design decision | The code that breaks it, and the sequence of steps in which that matters, each tied to a line. Add a program where one is possible |
| **API trap** | Natural code compiles without a warning, from the compiler or the project's analyzers, and does something other than it appears to | That code, and its output |
| **Broken convention** | A public member departs from a convention that the rest of its family follows, with no documented reason | The command that lists the family, and its result |
| **Unprotected behavior** | A change to the code that a user would notice passes all the tests, or a test can fail or pass for a reason other than the one it names | The change and the passing run, or the conditions and the wrong result |
| **False documentation** | A statement is false, a sample doesn't do what the text says, two passages contradict each other, or an omission leads a user to write code that fails | The text, and the code or output that contradicts it |

Everything else is an **observation**, including:
* behavior in unsupported use, if the documentation says that the use is unsupported. If it doesn't say so, the
  use is supported;
* style, naming, and the size or structure of files, classes and methods;
* a feature the library doesn't have, and a better way to do something that already works;
* a concern for which no failure can be shown.

Observations never affect a verdict. List them briefly and completely, so that the reader can disagree with where you drew the line.

A race is demonstrated by forcing its order: through a custom connection, a handler or a virtual clock, or by adding delays to a copy
of the library. Delays may only make a sequence likelier, never create one that the original code can't have. Say which you used.

### If the standard is wrong

You may find that a rule contradicts another, can't be met, leaves a situation undecided, or harms users when it is followed. That is
not a defect of the code, so don't file it as one, but don't keep it to yourself either. Report it under
[Questions about the standard](#report), with the situation that shows it. This applies to the design decisions too: you can't
reopen one because you would have chosen differently, but you can say that a fact it rests on is false, and show it.

## Design decisions

These were made on purpose. Don't report the decision itself or recommend another. Do report code that breaks it: the last column says what
to check.

### Scope and dependencies

| # | Decision | Reason | Check |
|---|---|---|---|
| D-1 | The main library depends only on assemblies that ship with .NET, or their packages for `netstandard2.0`. | Users of a low-level library shouldn't inherit dependencies. | The package references of each target framework |
| D-2 | There are no convenience methods for module commands, no builder for `BiDiDriver`, and no migration guide from other libraries. | This is a low-level library that others wrap. | Nothing |
| D-3 | While the version is 0.x, public API can change in any release. | Semantic Versioning makes no promise before 1.0. | That the documentation says so |
| D-4 | The library doesn't validate values against the protocol's ranges or rules. The remote end rejects what it doesn't accept. | The remote end is the authority, and a second copy of its rules goes out of date. | That a rejected value produces a clear error, and that nothing is changed silently on the way |

### Events and errors

| # | Decision | Reason | Check |
|---|---|---|---|
| D-5 | Events use the library's own observer pattern, never .NET events. | .NET events can't be awaited. | Nothing |
| D-6 | Receiving an event takes two steps: adding an observer, and the `session.subscribe` command. | They are separate in the protocol. | That both steps are documented |
| D-7 | All error behaviors default to `Ignore`. | The reasons are documented in `docs` and in XML comments. | That each one does default to `Ignore`, and that every ignored error is logged (T-54) |
| D-8 | The queue of received messages has no size limit. | Slowing the reader would hold up replies. Documented on `Transport`. | Nothing |
| D-9 | The default command timeout is 60 seconds. | Some commands take long. It can be changed for each driver and each command. | That both ways work on every command |

### Data

| # | Decision | Reason | Check |
|---|---|---|---|
| D-10 | No public member exposes a type of a JSON library. Free-form data is `Dictionary<string, object?>`, so under AOT its values need types that the library or a registered context knows. | The JSON library is an implementation detail. | Every public signature; that anything else works under AOT |
| D-11 | Protocol enumerations are strict. An undefined value fails the command, or is handled as `ProtocolErrorBehavior` says for an event. `ErrorCode` is the one exception. | The specification defines closed sets. | That the failure is confined to one message. For a value you think is missing, cite the CDDL that defines it |
| D-12 | `RemoteValue` types convert implicitly to the .NET type of their value, and `NumberRemoteValue` also to `long` and `int`, limiting values that don't fit. | It is the idiom the documentation teaches, and it is defined where a cast isn't. | That the conversions do what their remarks say |
| D-13 | Received types are records for immutability and printing. Their equality is unspecified. | Many hold members that compare by reference. | That no code in `src`, `docs/code` or `test` depends on their equality |
| D-14 | What the library hands to users can't be changed by them, and what users send can. A type used in both directions is two types. The `Protocol/*EventArgs` types have public constructors because custom connections and transports raise them. | Received data is a record of what happened. | Every type reachable from a command result or event. A type is "received" only if a public member hands it out |
| D-15 | `StartOptionsCommandParameters.SamplingInterval` (Firefox) is a `double`, although Firefox's CDDL says `js-uint`. | Firefox accepts and uses fractions. | Nothing |

### Commands

| # | Decision | Reason | Check |
|---|---|---|---|
| D-16 | A command's parameters can be omitted only if none is required and the parameter type has no static "reset" property. | A call such as `SetSomethingAsync()` wouldn't say that it resets. | Every command |
| D-17 | The shape of a sent list follows from its CDDL: see below. | An empty list means different things in different commands. | Every list on a `CommandParameters` type |

For D-17, decide the shape from the specification's text, not from the other members or from the allow list in
`test/WebDriverBiDi.Tests/Conventions/WebDriverBiDiConventionTests.cs`, which enforces it:

| In the specification | Declaration |
|---|---|
| Required (`name: [+x]` or `name: [*x]`) | Read-only and initialized |
| Optional (`?name: [+x]` or `?name: [*x]`) | Read-only and initialized, with an internal `Serializable…` property that leaves the field out while the list is empty |
| Optional, and the remote end steps discard or replace existing state when the field is present, so that an empty list differs from none | Nullable and settable: `null` leaves the field out, and an empty list sends `[]` |

### Tests and builds

| # | Decision | Reason | Check |
|---|---|---|---|
| D-18 | Test projects target `net11.0` only, apart from the .NET Framework one. `net10.0` isn't run separately. | All framework conditionals are on `NETSTANDARD2_0`, so both are compiled from the same source. | That no other framework conditional exists, and that the `netstandard2.0` build is run |
| D-19 | CI has no macOS runner, and no new CI jobs are wanted. | .NET uses the same code there as on Linux for what this library needs. | Nothing |
| D-20 | CI requires 95% coverage, while the project keeps 100% of lines, branches and methods in Debug and Release. | Work in progress can be merged. | Actual coverage, in both configurations |
| D-21 | `AddWebDriverBiDi` has no effect if the application later clears the logging providers, or replaces the logger factory. | The only hook available without more dependencies is a provider. | That the documentation says so |
| D-22 | A null-forgiving operator is acceptable where .NET or the library itself ensures the value. | The compiler can't see every such fact. | That the value really can't be `null` |

## Search

Search first and judge afterwards.

### The rules of the specifications

Take every numbered rule in `docs/specs`, and give it one of three results:

| Result | When |
|---|---|
| **Holds** | For a rule checked by test: you ran a test or a probe that would fail if the rule were broken, and it passed. For one checked by review: you listed every place it applies to, and read each one |
| **Broken** | You have a [finding](#what-counts-as-a-finding) |
| **Not established** | Anything else. Say what is missing |

Not having found a breach isn't a reason to say that a rule holds. Do the same for each numbered guarantee and each
other statement of the supported use article, and for each design decision with something to check. Most guarantees reach beyond the
specifications: data, threads and .NET Framework have no specification, so check them directly against the article.

### The surfaces

Then search the code itself, because the standard can't name everything that may go wrong. List the items of each surface
with a command, and ask every question of every item. Leave out generated files, `bin`, `obj` and `docs/_site`.

| Surface | Items | Questions |
|---|---|---|
| **S1. Asynchronous operations** | Every public or protected method that returns a task | What does the caller see if it is canceled before it starts, while it waits, and while it works? Does the exception carry the caller's token? What happens on a timeout, a disposal or a lost connection, when it is called twice, and when it is called from a handler? |
| **S2. Lifecycle** | Every operation on a driver, transport, connection, observer or collector, in every state it can be in | Is the outcome right? Is a message, event or error lost or reported twice? Does a path that ends early do everything that the full one does? |
| **S3. Waits and shared state** | Every lock, semaphore, interlocked call, channel, combined wait, and field used by several threads | What ends each wait, and when? What can happen between a check and the action that relies on it? What can work that was given up on still do? |
| **S4. Failures** | Every `catch`, task continuation, error behavior, and call to user code | Does each failure reach the right place, once? Are faulted, canceled and synchronous failures treated alike? |
| **S5. Reading JSON** | Every converter, hand-written read, and received type | What happens with a missing member, `null`, a wrong type or discriminator, invalid Unicode, extreme numbers and deep nesting? Is the failure confined to one message? Do real browsers send something else? |
| **S6. Writing JSON** | Every sent type | Does the JSON match the CDDL and the value that was set, including empty lists, `null`, special numbers, dates in any time zone and invalid Unicode? Does it work with reflection turned off? |
| **S7. Protocol coverage** | Every command, event, type and enumeration value in the CDDL | Is it there, with the right name, type and optionality? |
| **S8. Public members** | Every public and protected member | Is its documentation true, including exceptions, defaults and units? Does it follow its family's conventions? What is the most natural way to misuse it, and what happens then? |
| **S9. Platforms** | Every framework conditional, and every use of culture, time zone, line endings, processes and paths | Is the result the same everywhere? |
| **S10. Tests** | Every source file with logic, and every test | See [Tests](#tests) |
| **S11. Documentation** | Every article, README file and sample | Is every statement about behavior true? Does every sample do what the text says? |
| **S12. Build and packages** | Every workflow, script and package | Can a step pass when what it checks is broken? Does the package contain what it should, and work in a new project? |
| **S13. Cost** | Every step that a command, a reply and an event go through | Does the cost grow faster than the size of the message, or the number of observers or pending commands? Only a measurement shows that it does |

If you find that a question is missing, ask it of its whole surface in this pass, and propose it in the report.

### Tests

Coverage shows that a line ran, not that a test would notice if it were wrong.
* **Changes.** In a copy, change the code one place at a time (invert a condition, remove a call or an assignment, move a boundary), and
  run the tests that load it. Cover every file with logic, every guard, every entry in a list of names, and every place that
  passes a token on. Judge each change that no test notices: could a user tell the difference?
* **Conditions.** Run the tests in a culture whose minus sign isn't ASCII, such as `sv-SE`, in a time zone far from UTC, in
  another order, and on a machine under load.
* **Reasons.** For every test that waits, expects a timeout, or asserts that something did not happen, confirm that it fails when the
  behavior it names is removed, and that it can't fail because a machine is slow.

Report how many changes were made, how many were noticed, and how many of the others a user could notice.

### Leads

Write down everything that might be wrong when you notice it, in a list kept outside the working tree. Don't judge it yet, and don't pass over
something because it may turn out to be nothing. Afterwards, every lead gets one of four outcomes: **finding**, **observation**,
**refuted**, with the reason in one line, or **unresolved**, with what would settle it.

### From one place to all of them

A defect is evidence about every place like it. Before you file one:
1. State what was broken as a general rule: "every operation that its caller cancels reports the caller's token".
2. List every place that the rule applies to, with a command. Look at the other paths of the same method, sibling types and
   overloads, other callers of the same helper, and the opposite direction (send and receive, start and stop).
3. Check each one, and file a single finding that names every place that breaks the rule.

### Rounds

Repeat the search in rounds, each by a fresh reader where you can: an agent that is given this prompt and told nothing about
earlier rounds. Otherwise, take the surfaces in another order. Mechanical checks, such as those of the tests, need only one run.

The search is complete when a whole round adds no finding other than false documentation. Make at least two rounds. If the fourth still
adds one, stop, and say that the search was not complete and on which surfaces.

## Verification

### Trying to disprove each finding

Give each finding to a second reader, where you can a separate agent, whose task is to disprove it. Hand over the claim
and the demonstration, but not your reasoning. That reader runs the demonstration again, and asks:
* Is this supported use? Does the standard really say what the finding claims?
* Could something else cause the result, such as a mistake in the demonstration?
* Does the behavior exist after all, in a method that the code calls, an override, a base class, a sibling test file or another article?
* Is it a [design decision](#design-decisions)?
* Would the remedy work, and can it be made in this repository? If the only remedy is to describe a limit of the platform or of a host
  framework, the finding is about documentation.

A finding is dropped only on evidence, just as it is filed only on evidence. If the two readers still disagree,
report it as unresolved, with both arguments.

### Evidence for particular claims

| Before you claim that… | Do this |
|---|---|
| something is missing (a check, an overload, a feature) | Read the declaration, and follow every call to its concrete implementation |
| documentation is missing | List the files in `docs`, and read every one that could cover the subject |
| a test is missing | Show a change that no test notices. Counting or searching tests proves nothing. A test that would only repeat an enumeration member's text isn't missing |
| a line isn't covered | Run the coverage tool in Debug and Release, and cite the line numbers |
| a sample is wrong | Compile and run it against the current code |
| reading should be more tolerant | Cite the CDDL that permits the value, or show a browser that sends it |
| a public type or member has the wrong shape | Look for the decision in `docs`, `docs/code` and the member's remarks, list the family that shares the shape, and show code that fails because of it. A general guideline isn't evidence |
| an exception has the wrong type | Show what the documentation promises, or what .NET itself throws for that operation |
| code is slow | Measure it, at two sizes at least |
| something should be checked by hand | Look in `.github/workflows` for a job that checks it already |

The tests use the Microsoft Testing Platform, so the older `dotnet test` arguments don't apply. To measure coverage:

```shell
dotnet test --project test/WebDriverBiDi.Tests --configuration Release --coverlet --coverlet-output-format lcov
dotnet test --project test/WebDriverBiDi.Tests --configuration Debug --coverlet --coverlet-output-format lcov
```

## Verdicts

Give each artifact one verdict in each area. There are no scores.

| Area | Met when there is no… |
|---|---|
| Code and protocol | broken promise or broken rule about what the library does, sends or reads |
| Concurrency and lifecycle | broken promise or broken rule about sessions, waits, threads or cancellation |
| API design | API trap or broken convention |
| Cost | measured cost that the standard rules out |
| Tests | unprotected behavior |
| Documentation | false documentation |

| Verdict | Meaning |
|---|---|
| **Met** | There are no findings, and nothing in the area is unresolved, not established or unchecked |
| **Not met** | There is at least one finding |
| **Not established** | There are no findings, but something in the area wasn't settled. Say what |

"Not established" is an honest result. Never report "met" in its place.

File each finding once, under the artifact and the area that its remedy changes. Order findings by the harm they do to a user, and
describe that harm in one sentence, with how likely it is.

## Report

Write the report to `.local/ANALYSIS.md`. If that file exists, first rename it, without reading it, to `ANALYSIS-<date>.md`, using the date
it was last modified, and add a number if the name is taken. Git ignores `.local`; never put a report anywhere else in the repository.

1. **Verdicts:** one table, with a row for each artifact and a column for each area, then a short summary of what matters most.
2. **Findings**, by artifact in the order of the [scope](#ground-rules) table, and by area. Say so in one sentence where there are none.
3. **Questions about the standard.**
4. **Unresolved leads**, and the rules that were not established, with what would settle each.
5. **Observations**, one line each.
6. **What was checked:**
   * the commit, the machine, the commands that were run, and their results;
   * every rule, with its result, and the test, probe or places that support it;
   * every surface, with the command that listed its items, how many there are, how many were checked with every question, and
     why any were not. If you only took a sample, say so;
   * the number of leads with each outcome, and what each round added;
   * questions proposed for the surfaces.

Each finding has an ID made of its artifact, its area and a number, such as `LIB-API-1` (`CODE`, `CONC`, `API`, `COST`, `TEST`, `DOC`), and
these parts:

* **What happens:** the failure, the harm it does, and how likely it is.
* **Standard:** the rule, guarantee, statement or convention that is broken, by number or quotation.
* **Demonstration:** the program or steps, and the actual output.
* **Places:** how they were listed, how many there are, and which break the rule.
* **Remedy:** what to change, and the test that would catch it in every place.
* **Attempt to disprove:** what was tried, and why the finding stands.

Before you finish, confirm that every rule has a result, every lead has an outcome, every finding has all its parts, and every "met" satisfies
its definition.

## The analyzers

Make this pass only when the request asks for it. It covers `src/WebDriverBiDi.Analyzers`, `src/WebDriverBiDi.Analyzers.CodeFixProviders`, their
tests, their README file and `docs/articles/advanced/analyzers.md`. Its findings have the ID `ANA`.

Everything above applies, except for what counts as a finding. C# can be written in endless ways, so an analyzer that catches every mistake isn't possible. Only
these are findings:
* an analyzer or a code fix crashes, or takes time out of proportion to the size of the code;
* a rule reports correct code;
* a code fix produces code that doesn't compile, or that does something else than intended;
* a rule doesn't do what its message or `analyzers.md` says;
* unprotected behavior, for any of these.

Everything else is an observation, including a mistake that a rule misses in a form the documentation doesn't promise. Don't propose new rules.
