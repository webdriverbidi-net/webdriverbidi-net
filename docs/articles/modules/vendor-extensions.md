# Browser Vendor Extensions

Browsers add commands, events and fields of their own to WebDriver BiDi, under a vendor prefix such as `goog:` or `moz:`. They are not part of the specification, exist in one browser only, and can change with any browser release.

Two packages support them, one for each browser engine:

| Package | Module | Protocol extension |
|---------|--------|--------------------|
| `WebDriverBiDi.Chromium` | `CdpModule` | `goog:cdp`: the Chrome DevTools Protocol in Chrome, Edge and other Chromium-based browsers |
| `WebDriverBiDi.Chromium` | `ChromiumBrowsingContextModule` | `goog:browsingContext.getAccessibilityTree`: the accessibility tree of a page |
| `WebDriverBiDi.Firefox` | `DebuggingModule` | `moz:debugging`: breakpoints, stepping and paused variables |
| `WebDriverBiDi.Firefox` | `ProfilerModule` | `moz:profiler`: performance profiles |
| `WebDriverBiDi.Firefox` | `FirefoxWebExtensionModule` | `webExtension.moz:listExtensions`: the installed extensions |

```bash
dotnet add package WebDriverBiDi.Chromium
dotnet add package WebDriverBiDi.Firefox
```

Prefer a standard module where one does what you need: it works in every browser that implements the specification.

## Creating a Module

`BiDiDriver` has no property for these modules, so construct the ones you need, before calling `StartAsync`. A constructor registers the module's events and JSON metadata, and throws `InvalidOperationException` once the driver has started:

[!code-csharp[Create Vendor Modules](../../code/modules/VendorExtensionsSamples.cs#CreateVendorModules)]

Create one of each per driver. A second `CdpModule` or `DebuggingModule` throws `ArgumentException`, because the first has already registered the events. To get a module back from the driver later, register it with `driver.RegisterModule(cdp)` and call `driver.GetModule<CdpModule>(CdpModule.CdpModuleName)`.

The modules work with native AOT and need no further setup.

## Chrome DevTools Protocol

`CdpModule`, in the `WebDriverBiDi.Chromium.Cdp` namespace, sends Chrome DevTools Protocol (CDP) commands and receives CDP events over the WebDriver BiDi connection you already have. You do not need Chrome's own CDP endpoint, which `BiDiDriver` cannot use (see [Browser Setup](../browser-setup.md)).

### Sending Commands

`GetSessionAsync` returns the ID of a browsing context's CDP session. Set it as the command's `SessionId` to address that page; without it, the command goes to the browser, which is what methods such as `Browser.getVersion` expect.

[!code-csharp[Send CDP Command](../../code/modules/VendorExtensionsSamples.cs#SendCdpCommand)]

CDP parameters and results are dictionaries, because the library does not model CDP itself. The [CDP reference](https://chromedevtools.github.io/devtools-protocol/) documents each method's.

To read a result with a JSON library instead, use `ResultJson`, which holds the UTF-8 text the browser sent. It suits large results, because the dictionary is created only when you read `Result`, and it keeps integers too large for a `long`, which become `double` values in the dictionary. An event has the same choice, in `CdpParameters` and `CdpParametersJson`.

[!code-csharp[Read CDP Result as JSON](../../code/modules/VendorExtensionsSamples.cs#ReadCdpResultAsJson)]

`ResolveRealmAsync` converts a WebDriver BiDi realm ID to the CDP execution context ID that methods such as `Runtime.evaluate` take as `contextId`.

### Receiving Events

Every CDP event arrives through `OnEventReceived`, with the CDP name in `CdpEventName`. Two things must happen before the browser sends any: a subscription to `goog:cdp.<CDP event name>`, or to `goog:cdp` for all of them, and, for most domains, that domain's `enable` command.

[!code-csharp[Receive CDP Events](../../code/modules/VendorExtensionsSamples.cs#ReceiveCdpEvents)]

## Reading the Accessibility Tree

`ChromiumBrowsingContextModule`, in the `WebDriverBiDi.Chromium.BrowsingContext` namespace, gets the accessibility tree of a page in a Chromium-based browser, which is what a screen reader sees:

[!code-csharp[Get Accessibility Tree](../../code/modules/VendorExtensionsSamples.cs#GetAccessibilityTree)]

Pass a top-level browsing context. The tree leaves out the documents of its frames. To use a node with a standard command, create a `SharedReference` from its `SharedId`, which is `null` for a node that does not come from an element or other DOM node.

The command comes from chromium-bidi, which is built into chromedriver. As of December 2026, the stable chromedriver, version 159, does not have it yet and rejects it as an unknown command. chromium-bidi 160 has it.

To find elements by role or name, prefer the standard `AccessibilityLocator`, which works in other browsers too.

## Debugging Scripts

`DebuggingModule`, in the `WebDriverBiDi.Firefox.Debugging` namespace, pauses scripts in Firefox and inspects them. Enable the debugger first. Until you do, Firefox rejects `ListScriptsAsync` and `GetScriptSourceAsync`, and accepts a breakpoint without ever pausing at it. A script then pauses at each breakpoint and at each `debugger;` statement. Lines and columns count from 1. For a script inside an HTML page, they count from the start of the page, not of the script, so use the line on which the code appears in the page's source. `RemoveBreakpointAsync` removes a breakpoint.

[!code-csharp[Debug Script](../../code/modules/VendorExtensionsSamples.cs#DebugScript)]

A command that runs a paused script completes only when the script does, and its timeout keeps running meanwhile. Do not await it before resuming, and pass a longer `timeoutOverride` if the script may stay paused for long.

While a script is paused, `StepIntoAsync`, `StepOverAsync` and `StepOutAsync` move it on. Each raises `OnResumed`, and then `OnPaused` at the new location if the script has not finished.

A `ScopeVariable` holds either a `Value` or, when Firefox cannot give one, an `UnavailableReason`.

`ListScriptsAsync` returns the URLs of a page's scripts, and `GetScriptSourceAsync` the source of one. To turn the debugger off, pass `SetDebuggerEnabledCommandParameters.ResetDebuggerEnabled`; Firefox does not accept `false`. A reset clears only the scope it names, so add the same `BrowsingContextIds` or `UserContextIds` that you enabled the debugger for.

## Recording Profiles

`ProfilerModule`, in the `WebDriverBiDi.Firefox.Profiler` namespace, records a performance profile, which you can open at [profiler.firefox.com](https://profiler.firefox.com):

[!code-csharp[Record Profile](../../code/modules/VendorExtensionsSamples.cs#RecordProfile)]

`StopAsync` saves the profile in Firefox's downloads directory, on the machine that runs the browser, and returns its path. Set `DiscardRecording` to stop without saving. To choose the features and threads yourself instead of using a preset, pass `StartOptionsCommandParameters`.

Only one recording can run at a time: starting another fails. `IsActiveAsync` tells you whether one is running.

## Listing Installed Extensions

`FirefoxWebExtensionModule`, in the `WebDriverBiDi.Firefox.WebExtension` namespace, lists the extensions installed in Firefox. The standard [WebExtension module](webextension.md) installs and uninstalls them.

[!code-csharp[List Firefox Extensions](../../code/modules/VendorExtensionsSamples.cs#ListFirefoxExtensions)]

Firefox omits hidden extensions from the list. It reports `SourceUrl` and `Policy` only when system access is allowed, which you do by setting the environment variable `MOZ_REMOTE_ALLOW_SYSTEM_ACCESS=1` for the Firefox process. System access lets a session reach the browser's own privileged pages, so allow it only for a browser you use for testing.

## Vendor Fields on Standard Commands

Browsers also add fields to standard commands, results and events. The packages give the most useful ones properties, which appear on the standard type once you import the namespace:

| Type | Properties | Namespace |
|------|------------|-----------|
| `CreateUserContextCommandParameters` | `ProxyServer`, `ProxyBypassList` | `WebDriverBiDi.Chromium.Browser` |
| `RequestData` | `PostData`, `HasPostData`, `ResourceType` | `WebDriverBiDi.Chromium.Network` |
| `Cookie` | `Priority`, `SourceScheme`, `SourcePort`, `IsSession`, `PartitionKey`, `IsPartitionKeyOpaque` | `WebDriverBiDi.Chromium.Network` |
| `PartialCookie` | `Priority`, `SourceScheme`, `SourcePort`, `Url`, `PartitionKey` | `WebDriverBiDi.Chromium.Storage` |
| `StorageKeyPartitionDescriptor`, `PartitionKey` | `HasCrossSiteAncestor` | `WebDriverBiDi.Chromium.Storage` |
| `GetTreeCommandParameters` | `Scope` | `WebDriverBiDi.Firefox.BrowsingContext` |
| `BrowsingContextInfo` | `Scope`, `Name` | `WebDriverBiDi.Firefox.BrowsingContext` |
| `InstallCommandParameters` | `IsPermanent`, `AllowPrivateBrowsing` | `WebDriverBiDi.Firefox.WebExtension` |
| `CapabilitiesResult` | `BuildId`, `IsHeadless`, `PlatformVersion`, `ProcessId`, `ProfilePath`, `ShutdownTimeout`, `UserContextId` | `WebDriverBiDi.Firefox.Session` |

`CapabilitiesResult` comes from `Session.NewSessionAsync`. When geckodriver creates the session, the same values are in its HTTP response instead.

Firefox sends `Scope` and `Name` only when [system access](#listing-installed-extensions) is allowed. It rejects a `GetTreeCommandParameters` that sets both `Scope` and `RootBrowsingContextId`.

This example asks Firefox for its own windows rather than its pages, which also requires system access:

[!code-csharp[Vendor Fields](../../code/modules/VendorExtensionsSamples.cs#VendorFields)]

A property that you read is `null` if the browser did not send the field, or sent a value the package does not know. Setting one to `null` stops it from being sent. You do not need to create a module to use these properties.

They are C# extension properties, which need C# 14 or later, the default for projects that target .NET 10 or later. The properties only read and write the object's `AdditionalData`, or for `CapabilitiesResult` its `AdditionalCapabilities`, so with an earlier version, use that directly. The API reference lists each property as a `get_` method and, if you can set it, a `set_` method.

Use the same dictionary for every other vendor field too. This example sets a Chromium cookie's priority without its property, and reads a field that has none:

[!code-csharp[Vendor Fields in AdditionalData](../../code/modules/VendorExtensionsSamples.cs#VendorFieldsInAdditionalData)]

See [API Design](../advanced/api-design.md) for where extension data is captured.

## Next Steps

- [Custom Modules](../advanced/custom-modules.md): Adding a module for an extension these packages do not support
- [WebExtension Module](webextension.md): Installing and uninstalling extensions
- [Session Module](session.md): Subscribing to events
- [API Reference](../../api/index.md): Complete API documentation
