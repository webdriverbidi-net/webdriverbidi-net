# WebDriverBiDi.Firefox

The extensions that Firefox adds to the WebDriver BiDi protocol, for the [WebDriverBiDi](https://www.nuget.org/packages/WebDriverBiDi) .NET client library.

- `DebuggingModule` sets breakpoints, steps through scripts, and reads the variables of a paused script.
- `ProfilerModule` records performance profiles.
- `FirefoxWebExtensionModule` lists the installed extensions.
- Extension properties on the standard types give access to Firefox's own fields for listing browsing contexts, installing extensions and reading session capabilities, in C# 14 and later.
- Works on .NET Standard 2.0, .NET 10 and later, and with native AOT.

These extensions are not part of the WebDriver BiDi specification, work in Firefox only, and can change with any browser release.

## Installation

```bash
dotnet add package WebDriverBiDi.Firefox
```

## Quick Start

<!-- readme-csharp: docs/code/PackageReadmeSamples.cs#FirefoxQuickStart -->
```csharp
using WebDriverBiDi;
using WebDriverBiDi.Firefox.WebExtension;

await using BiDiDriver driver = new(TimeSpan.FromSeconds(30));
FirefoxWebExtensionModule extensions = new(driver); // Before StartAsync
await driver.StartAsync(webSocketUrl); // The URL of a session, as geckodriver reports it

ListExtensionsCommandResult installed = await extensions.ListExtensionsAsync();
foreach (ExtensionInfo extension in installed.Extensions)
{
    Console.WriteLine($"{extension.Name} {extension.Version}");
}
```

Construct each module you need before starting the driver; a constructor throws once the driver has started.

## Debugging Scripts

With a `DebuggingModule` and a connected driver:

<!-- readme-csharp: docs/code/PackageReadmeSamples.cs#FirefoxDebugging -->
```csharp
using WebDriverBiDi.Firefox.Debugging;
using WebDriverBiDi.Session;

TaskCompletionSource<PausedEventArgs> paused = new(TaskCreationOptions.RunContinuationsAsynchronously);
debugging.OnPaused.AddObserver(e => { paused.TrySetResult(e); });
await driver.Session.SubscribeAsync(new SubscribeCommandParameters(debugging.OnPaused.EventName));

await debugging.SetDebuggerEnabledAsync(
    new SetDebuggerEnabledCommandParameters { IsDebuggerEnabled = true, BrowsingContextIds = { contextId } });
await debugging.SetBreakpointAsync(
    new SetBreakpointCommandParameters(new BreakpointLocation("https://example.com/app.js", 12)));

// Completes when the page runs line 12 of the script.
PausedEventArgs pause = await paused.Task;
Console.WriteLine($"Paused in {pause.CallFrames[0].FunctionName}");
await debugging.ResumeAsync(new ResumeCommandParameters(contextId));
```

A command that runs a paused script, such as `script.evaluate`, completes only when the script does.

## Recording Profiles

<!-- readme-csharp: docs/code/PackageReadmeSamples.cs#FirefoxProfiling -->
```csharp
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Firefox.Profiler;

await profiler.StartAsync(new StartPresetCommandParameters("web-developer"));

await driver.BrowsingContext.NavigateAsync(
    new NavigateCommandParameters(contextId, "https://example.com") { Wait = ReadinessState.Complete });

StopCommandResult recording = await profiler.StopAsync();
Console.WriteLine($"Profile saved to {recording.ProfilePath}");
```

Firefox saves the profile in its downloads directory. Open it at [profiler.firefox.com](https://profiler.firefox.com).

## Documentation

The [Browser Vendor Extensions guide](https://webdriverbidi-net.github.io/webdriverbidi-net/articles/modules/vendor-extensions.html) covers the package in more detail, and the [API reference](https://webdriverbidi-net.github.io/webdriverbidi-net/api/index.html) lists every member.
