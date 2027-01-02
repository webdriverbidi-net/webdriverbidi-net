# webdriverbidi-net
A .NET client library for the WebDriver BiDi protocol

![CI](https://github.com/webdriverbidi-net/webdriverbidi-net/actions/workflows/ci.yml/badge.svg)
[![Coverage Status](https://coveralls.io/repos/github/webdriverbidi-net/webdriverbidi-net/badge.svg?branch=main&kill_cache=1)](https://coveralls.io/github/webdriverbidi-net/webdriverbidi-net?branch=main)
[![NuGet Version](https://img.shields.io/nuget/v/WebDriverBiDi)](https://www.nuget.org/packages/WebDriverBiDi)


This repository contains a library that is a .NET client for the
[WebDriver BiDi protocol specification](https://w3c.github.io/webdriver-bidi/). This spec is in progress,
and features are added to the library as the specification changes. The repository publishes these packages
to NuGet:
* [WebDriverBiDi](https://www.nuget.org/packages/WebDriverBiDi): the protocol client
* [WebDriverBiDi.Analyzers](https://www.nuget.org/packages/WebDriverBiDi.Analyzers): Roslyn analyzers that flag
common mistakes in code using the client
* [WebDriverBiDi.Logging](https://www.nuget.org/packages/WebDriverBiDi.Logging): `Microsoft.Extensions.Logging`
integration
* [WebDriverBiDi.Extensions](https://www.nuget.org/packages/WebDriverBiDi.Extensions): one-call extension
methods for common commands, and a builder for input actions
* [WebDriverBiDi.Chromium](https://www.nuget.org/packages/WebDriverBiDi.Chromium): the protocol extensions of
Chromium-based browsers, for using the Chrome DevTools Protocol and reading the accessibility tree
* [WebDriverBiDi.Firefox](https://www.nuget.org/packages/WebDriverBiDi.Firefox): the protocol extensions of
Firefox, for debugging scripts, recording profiles, and listing web extensions

This library also includes support for other modules implementing support for the WebDriver BiDi protocol,
but not included in that specification. The other specifications which have WebDriver BiDi support that are
also included in this library are:
* [Permissions](https://www.w3.org/TR/permissions/)
* [Web Bluetooth](https://webbluetoothcg.github.io/web-bluetooth/)
* [Prefetch](https://wicg.github.io/nav-speculation/prefetch.html)
* [User Agent Client Hints](https://wicg.github.io/ua-client-hints/)
* [Digital Credentials](https://www.w3.org/TR/digital-credentials/)

The library allows a user to automate a browser using WebDriver BiDi, a standard protocol developed and maintained
under the auspices of the World Wide Web Consortium (W3C). The protocol is implemented by browser vendors as part
of the Web Platform as a direct alternative to proprietary options like the Chrome DevTools Protocol. It allows
scenarios like:
* Capturing log messages written to the JavaScript console
* Receiving notifications when new browser windows or tabs are opened
* Receiving notifications when navigation events occur
* Adding JavaScript to each page before any other JavaScript is loaded, making that so-called "preload"
script available to the page being automated.
* Other scenarios to be added as features become documented in the specification and implemented by browser
vendors

WebDriver BiDi uses JSON payloads to communicate with the browser to execute commands and receive responses
and events. The payloads travel over a websocket connection, or, for a Chromium-based browser launched with
its remote debugging pipe, over that pipe instead. This library manages the connection and the serializing
and deserializing of the JSON payloads. Consumers of this library should note a general principle about the
.NET API contained herein: objects received from the remote end (browser) of the connection are immutable,
and the data contained within cannot be modified. Objects being sent from the local end to the remote end
are intended to have settable properties to shape the proper values sent across the connection.

It is important to note some of the things this library is explicitly _not_ intended for.
* This library is not itself a replacement for [Selenium](https://selenium.dev), [Puppeteer](https://pptr.dev)
or [Playwright](https://playwright.dev). It does not provide a user-friendly automation API. This is intentional,
as the library is a low-level implementation of a client for the protocol. However, any project like those
aforementioned could conceivably use this library as a mechanism for driving the browser using .NET.
[Dramaturge](https://www.nuget.org/packages/Dramaturge) is one: a higher-level automation API built on this
library, with automatic waiting, locators, and assertions.
* This library does not manage browser launching and/or profile information. It expects a browser to already
be launched, and for the WebDriver BiDi websocket to already be open and available for communication. Moreover,
it is the user's responsibility to know what the URL of the websocket connection is to initiate a session. A
browser driven over a remote debugging pipe rather than a websocket is launched the same way, by the user,
and the session is started with `PipeConnection` in place of the default websocket connection. The companion
[Dramaturge.Browsers](https://www.nuget.org/packages/Dramaturge.Browsers) package does these things:
it downloads, launches, and connects to Chrome, Firefox, Edge, and Safari, and to browsers on remote grids.

## Coding Agents
The repository publishes an agent skill, `webdriverbidi-net`, that teaches coding agents such as Claude Code to use
the library correctly, and the documentation site publishes `llms.txt` and `llms-full.txt` for language models. To
install the skill in Claude Code:

    claude plugin marketplace add webdriverbidi-net/webdriverbidi-net
    claude plugin install webdriverbidi-net@webdriverbidi-net

See [Using with Coding Agents](https://webdriverbidi-net.github.io/webdriverbidi-net/articles/coding-agents.html).

## Getting Started
The library is built to support .NET Standard 2.0. This should allow the widest usage of the library across
the largest number of framework versions, including .NET Framework, .NET Core, and .NET 5 and higher. For
convenience, the library also builds assemblies targeting each version of .NET that is in support under
Microsoft's .NET support policy. At present, that includes .NET 10 (current LTS) and .NET 11 (current STS).

Building the repository itself requires the .NET 11 SDK: the libraries and the test projects target
`net11.0`. `global.json` does not pin an SDK version, so any .NET 11 SDK will do. Consumers of the published package need only one of the
runtimes listed above; see the
[Getting Started guide](https://webdriverbidi-net.github.io/webdriverbidi-net/articles/getting-started.html)
for consumer prerequisites.

To build the library, after cloning the repository, execute the following in a terminal window
in the root of your clone:

    dotnet build

To run the project unit tests, execute the following in a terminal window:

    dotnet test

## Development
The repository's projects are grouped below. Each project's `.csproj` file is named after its directory.

### Libraries

| Project | Purpose | NuGet package |
| --- | --- | --- |
| `src/WebDriverBiDi` | The main library | `WebDriverBiDi` |
| `src/WebDriverBiDi.Analyzers` | Roslyn analyzers that flag antipatterns in code using the main library | `WebDriverBiDi.Analyzers` |
| `src/WebDriverBiDi.Analyzers.CodeFixProviders` | Code fixes for the analyzers' diagnostics | Included in `WebDriverBiDi.Analyzers` |
| `src/WebDriverBiDi.Logging` | `Microsoft.Extensions.Logging` (`ILogger`) integration | `WebDriverBiDi.Logging` |
| `src/WebDriverBiDi.Extensions` | Convenience extension methods and an input action builder | `WebDriverBiDi.Extensions` |
| `src/WebDriverBiDi.Chromium` | Modules for the protocol extensions of Chromium-based browsers | `WebDriverBiDi.Chromium` |
| `src/WebDriverBiDi.Firefox` | Modules for the protocol extensions of Firefox | `WebDriverBiDi.Firefox` |

Dramaturge, a higher-level automation library built on this one that waits automatically for elements to be
ready for interaction, with its browser launcher and command-line tool, is developed in its own repository,
[webdriverbidi-net/dramaturge](https://github.com/webdriverbidi-net/dramaturge).

### Demo

| Project | Purpose |
| --- | --- |
| `src/WebDriverBiDi.Demo` | Console "playground" for trying out the library |
| `src/WebDriverBiDi.DemoWebSite` | In-memory web server hosting content for the demo to run against |
| `src/WebDriverBiDi.Client` | Not published: a copy of Dramaturge's browser launcher and network traffic monitor, for the demo, integration tests, and test applications |

### Tests and tooling

| Project | Purpose |
| --- | --- |
| `test/WebDriverBiDi.Tests` | Unit tests for the main library; its [README](test/WebDriverBiDi.Tests/README.md) says where a test goes |
| `test/WebDriverBiDi.Analyzers.Tests` | Tests for the analyzers and code fix providers |
| `test/WebDriverBiDi.Logging.Tests` | Tests for the logging library |
| `test/WebDriverBiDi.Extensions.Tests` | Unit tests for the extensions library |
| `test/WebDriverBiDi.Chromium.Tests` | Unit tests for the Chromium library |
| `test/WebDriverBiDi.Firefox.Tests` | Unit tests for the Firefox library |
| `test/WebDriverBiDi.NetFramework.Tests` | Runs the netstandard2.0 builds of the library and the extensions library on .NET Framework, for behavior only that runtime has; runs on Windows only |
| `test/WebDriverBiDi.Integration.Tests` | Integration tests that run the main library against real browsers |
| `test/WebDriverBiDi.Compatibility.Tests` | Checks that the main library works when consumed from each build configuration |
| `test/WebDriverBiDi.AotTestApplication` | Smoke test for JSON serialization under ahead-of-time (AOT) compilation |
| `test/WebDriverBiDi.NetStandardTestApplication` | Console app pinned to the netstandard2.0 build; driven by the compatibility tests |
| `test/WebDriverBiDi.FakeBrowser` | Stand-in browser executable launched by the compatibility tests through the `WebDriverBiDi.Client` launcher |
| `test/WebDriverBiDi.NamedPipeTestApplication` | Child process that the pipe connection unit tests exchange messages with over anonymous pipes |
| `test/WebDriverBiDi.TestUtilities` | Helpers shared between test projects (not itself a test project) |
| `test/WebDriverBiDi.ProtocolTestUtilities` | Helpers shared between the test projects that use the main library, such as a scripted connection (not itself a test project) |
| `test/WebDriverBiDi.Benchmarks` | Performance benchmarks; see its [README](test/WebDriverBiDi.Benchmarks/README.md) |
| `docs/code/WebDriverBiDi.DocSnippets.csproj` | The compilable code samples used in the documentation articles |

### Project notes

* **Demo.** Changes to the demo project are not canonical, and its code should not be treated as a model
of good practice.
* **Client.** A copy taken once, so that this repository's demo and tests do not depend on Dramaturge, which
is built against a released version of this library. It is expected to drift from Dramaturge's own code, and
changes made there are not mirrored here.
* **DemoWebSite.** The demo starts this server itself. It can also be used programmatically or run as a
standalone console application, but it is designed for demonstration only and must not be used in production.
* **Compatibility tests.** Each test builds a separate console application whose reference is pinned to the
build configuration under test, then runs it out of process against a scripted WebSocket server. No browser is
involved, which is what separates these from the integration tests.
* **TestUtilities.** Currently holds the plumbing for launching a console application as a child process and
collecting its exit code and console output, which the compatibility and integration tests both rely on.
* **DocSnippets.** Building this project verifies that every documented sample compiles against the current library.

[Visual Studio Code](https://code.visualstudio.com/) is the preferred IDE for development of this library.
It can be used across multiple operating systems, and there should be nothing platform-specific in the
library or its unit tests that would require platform-specific code. For working with C# code, we recommend
using the [C# Dev Kit](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.csdevkit) extension
from Microsoft. It includes a Roslyn based code server, and enables running tests from within the test pane
of VS Code.

The project uses System.Text.Json for JSON serialization/deserialization in the main library, but also
uses [Json.NET](https://www.newtonsoft.com/json) for some unit tests. It is believed that there is some
value in testing serialization by deserializing with a different JSON serialization engine.

The project uses [xUnit.net](https://xunit.net/) for its unit tests.

For testing of browsing web pages and WebSocket traffic, this project uses the
[PinchHitter](https://github.com/jimevans/PinchHitter) test server library.

The project has enabled Roslyn analyzers to help with code quality, and uses the
[StyleCop analyzers](https://www.nuget.org/packages/StyleCop.Analyzers) along with
a `.editorconfig` file to enforce a consistent code style.
PRs should contain no warnings from any of the analyzers. Use of warning suppression in the source code
is mostly prohibited, and will only be allowed on a very strictly reviewed case-by-case basis.

The project has some performance benchmarks, using [BenchmarkDotNet](https://benchmarkdotnet.org/)
to provide baseline tracking of performance metrics.

## Continuous Integration (CI)

The project uses [GitHub Actions](https://github.com/webdriverbidi-net/webdriverbidi-net/actions) for CI.
Code coverage statistics are generated and gathered by [Coverlet](https://www.nuget.org/packages/coverlet.MTP/)
(the `coverlet.MTP` package, which integrates with the Microsoft.Testing.Platform runner the test projects use),
and uploaded to [coveralls.io](https://coveralls.io/github/webdriverbidi-net/webdriverbidi-net?branch=main).
PRs for which the code coverage drops from the current percentage on the `main` branch will need to be carefully
reviewed. For convenience, a task has been configured to collect code coverage statistics when the
tests are executed, so to run code coverage locally, you can run the test task from the Command
Palette (<kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd> or <kbd>Cmd</kbd>+<kbd>Shift</kbd>+<kbd>P</kbd>, 
choose the `Tasks: Run Task` entry, and choose the `dotnet: test with coverage` task).

Coverage is measured in CI twice, in Release by the `unit-tests` job and in Debug by a separate
`unit-tests-debug` job, because the project's standard is 100% line, branch and method coverage in
**both** configurations. The two configurations do not instrument the same branches: a gap has been
observed that a Release run reported and a Debug run did not, so measuring only one of them can miss
a real regression in the other.

**The two jobs are deliberately separate, and should not be collapsed into a `configuration` matrix
on `unit-tests`.** They already run concurrently, so the second job costs runner minutes rather than
elapsed time, and it finishes well inside the required wall-clock time of the integration tests. While
the setup of the two jobs is nearly identical, and a matrix would save that duplication, the `unit-tests`
job also packs the analyzer package, verifies its shipped layout, and uploads coverage to coveralls.
None of those steps may run twice, so each would need an `if:` guard on the matrix value, and if the
guard is wrong, the CI jobs would fail silently without checking the additional things the `unit-tests`
job checks.

The `unit-tests` job also packs the solution and checks the packages with `scripts/check-release-packages.sh`,
which the release runs too (see [Releasing](#releasing)).

## Benchmarks
The library tracks performance across five suites covering command object
creation, JSON serialization, pending-command bookkeeping, observable-event
dispatch, and end-to-end command execution against an in-memory echo
connection. The benchmark suite lives in
[`test/WebDriverBiDi.Benchmarks`](test/WebDriverBiDi.Benchmarks), and a CI
workflow runs it on every PR that touches the main library or the
benchmarks themselves, posting a per-benchmark delta table as a PR comment
relative to a committed baseline.

The numbers below are a sample taken on 2026-12-29 on one Apple Silicon
development machine, running on battery power. They are **not representative**:
absolute figures move with hardware, OS, runtime version and machine load, and the
CI runner (`ubuntu-latest`, x64) is the reference hardware for the committed
baseline. Use them to see the shape of the costs, not to predict your own. See
[REPORTING.md](test/WebDriverBiDi.Benchmarks/REPORTING.md) for how to interpret
results and operate the baseline workflow.

**Runtime environment**
- BenchmarkDotNet 0.16.0-preview.2
- macOS 27.3.1 (Darwin 27.3.0)
- Apple M5 Max, 18 physical / 18 logical cores
- .NET SDK 11.0.100, .NET 11.0.0 runtime, Arm64 RyuJIT (armv8.0-a)

**CommandProcessingBenchmarks** — command object creation overhead

| Method                          | Mean       | Allocated |
|-------------------------------- |-----------:|----------:|
| CreateSimpleCommand             |    8.78 ns |     144 B |
| CreateComplexCommand            |   15.19 ns |     232 B |
| CreateNetworkInterceptCommand   |   40.95 ns |     464 B |
| CreateScriptEvaluateCommand     |   11.57 ns |     176 B |
| CreateScriptCallFunctionCommand |   41.18 ns |     424 B |

**SerializationBenchmarks** — JSON serialization/deserialization of protocol messages

| Method                         | Mean         | Allocated |
|------------------------------- |-------------:|----------:|
| SerializeCommandParameters     |    164.68 ns |     520 B |
| DeserializeCommandResult       |     94.32 ns |     320 B |
| DeserializeNetworkEvent        |  1,836.43 ns |   3,072 B |
| DeserializeSimpleRemoteValue   |    249.37 ns |     208 B |
| DeserializeComplexRemoteValue  |    995.77 ns |   1,024 B |

**PendingCommandCollectionBenchmarks** — transport pending-command bookkeeping

| Method                  | Mean      | Allocated |
|------------------------ |----------:|----------:|
| AddRemovePendingCommand |  56.67 ns |      48 B |

**EventDispatchBenchmarks** — `ObservableEventSource<T>.NotifyObserversAsync` dispatch cost

| Method               | ObserverCount | Mean         | Allocated |
|--------------------- |-------------- |-------------:|----------:|
| NotifyObservers      | 1             |     22.08 ns |       0 B |
| NotifyAsyncObservers | 1             |    348.49 ns |     296 B |
| NotifyObservers      | 4             |     60.80 ns |       0 B |
| NotifyAsyncObservers | 4             |  1,441.49 ns |   1,184 B |
| NotifyObservers      | 16            |    207.79 ns |       0 B |
| NotifyAsyncObservers | 16            |  5,775.70 ns |   4,736 B |

**CommandExecutionBenchmarks** — end-to-end `BiDiDriver.ExecuteCommandAsync` round trip via echo connection

| Method                                       | Mean        | Allocated |
|--------------------------------------------- |------------:|----------:|
| ExecuteCommandRoundTrip                      | 3,533.52 ns |   2,491 B |
| ExecuteCommandRoundTripWithCancellationToken | 3,712.49 ns |   2,498 B |

The second method makes the same call with a `CancellationToken`, which is the
shape [BIDI004 and BIDI013](docs/articles/advanced/analyzers.md) ask callers to
write. The difference between the two is what passing a token costs on a round
trip: the wait for the command's response registers a callback on the caller's
token rather than none. With or without a token, each command also builds a linked
`CancellationTokenSource`, so that a send the caller gives up on can be canceled.
A send builds another only when it has to wait for another send, which does not
happen in the round trip measured here.

To run the suite yourself:

    dotnet run --project test/WebDriverBiDi.Benchmarks -c Release -- --filter '*'

## Documentation
The project includes documentation, in the `docs` directory. The documentation is published
to the [GitHub Pages site for this project](https://webdriverbidi-net.github.io/webdriverbidi-net).
Documentation is built and maintained with [DocFx](https://dotnet.github.io/docfx/), the .NET
documentation framework. To build the documentation, you will need to install the DocFx tooling
using the following command:

    dotnet tool install -g docfx

To update the DocFx tooling, you can use the following command:

    dotnet tool update -g docfx

To build the documentation, use the following commands. The first five steps are required because
`docfx metadata` reads the API surface from the Release `netstandard2.0` builds of the main library
and of the `WebDriverBiDi.Logging`, `WebDriverBiDi.Extensions`, `WebDriverBiDi.Chromium` and `WebDriverBiDi.Firefox` packages
(see `docs/docfx.json`), which
the snippets project does not produce by itself (it builds only the `net11.0` flavour of each):

    dotnet build src/WebDriverBiDi/WebDriverBiDi.csproj --configuration Release
    dotnet build src/WebDriverBiDi.Logging/WebDriverBiDi.Logging.csproj --configuration Release
    dotnet build src/WebDriverBiDi.Extensions/WebDriverBiDi.Extensions.csproj --configuration Release
    dotnet build src/WebDriverBiDi.Chromium/WebDriverBiDi.Chromium.csproj --configuration Release
    dotnet build src/WebDriverBiDi.Firefox/WebDriverBiDi.Firefox.csproj --configuration Release
    dotnet build docs/code/WebDriverBiDi.DocSnippets.csproj
    docfx metadata docs/docfx.json
    docfx build docs/docfx.json
    dotnet run docs/tools/generate-llms.cs -- docs https://webdriverbidi-net.github.io/webdriverbidi-net/

To preview a local version of the documentation prior to publishing, you can do so with the
following command:

    docfx serve docs/_site

This will serve a local copy of the documentation at http://localhost:8080.

## Releasing
A release is cut by tagging a commit on `main` with a `vX.Y.Z` tag (optionally with a
prerelease qualifier, as in `v0.0.58-beta.1`) and pushing that tag. The immediately
prior tag can be found by executing the following command at the terminal:
```shell
git describe --tags --abbrev=0
```
Once the tag is pushed, the `Release` workflow does the rest: it runs the full test
suite, publishes the documentation site, and packs and pushes the NuGet packages.
Before pushing, it checks with `scripts/check-release-packages.sh` that the packages are exactly
this repository's six, `WebDriverBiDi`, `WebDriverBiDi.Analyzers`, `WebDriverBiDi.Logging`,
`WebDriverBiDi.Extensions`, `WebDriverBiDi.Chromium`, and `WebDriverBiDi.Firefox`, and fails without pushing anything otherwise; a new package is added
to the script's list deliberately.
Every version number the shipped assemblies and packages carry (`AssemblyVersion`,
`FileVersion`, `InformationalVersion`, and `PackageVersion`) is derived from the
tag at build time, so no file in the repository records them.

A few files do need updating when the version is bumped, and `scripts/prep-release.sh` makes
those changes, where `<version>` is the release tag to apply (`vX.Y.Z`):

    ./scripts/prep-release.sh <version>

A PowerShell version is available for Windows, and makes the same changes:

    ./scripts/prep-release.ps1 <version>

It moves the pending entries in `AnalyzerReleases.Unshipped.md` into a `## Release <version>`
section of `AnalyzerReleases.Shipped.md` (skipped for prerelease versions, which the build does not
accept in such a heading), updates the pinned package versions shown in
`docs/articles/getting-started.md` and `docs/articles/advanced/analyzers.md` (skipped for
prerelease versions, which those pages should not recommend), and then runs the local subset of
the release gates: a Release build with
`-warnaserror`, the unit test projects, and the documentation region validation. Pass `--dry-run`
to see the changes without writing them, or `--skip-verification` to stop after making them
(`-DryRun` and `-SkipVerification` in the PowerShell version). The documentation region
validation is a bash script, so the PowerShell version skips that one step when bash is not on
`PATH`; Git for Windows provides it, and CI runs it again on the tag push regardless.

The script deliberately stops at the working tree — it never commits, tags, or pushes. Review the
changes, commit them, get the commit onto `main`, and only then tag and push the tag. The release
workflow refuses to publish a tag that is not an ancestor of `origin/main`.

## Prompts
The `prompts` directory contains prompts that one can use to prompt a large language
model (LLM), colloquially known as "AI," to aid in development of this library.
This directory is _not_ intended as a place for prompts to use while _using_ the
library at this time.
