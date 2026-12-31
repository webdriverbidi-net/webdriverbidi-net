# WebDriverBiDi.Extensions Package

Conveniences for code that works with the WebDriver BiDi protocol directly: one-call extension methods and an input action builder.

## Overview

The core `WebDriverBiDi` package mirrors the protocol: each command takes a parameters object and returns a result object. That keeps it complete and predictable, and it makes common tasks verbose. This package adds shortcuts on top, without hiding the protocol:

- **Extension methods** on the modules send one command, or a short fixed sequence, and return natural .NET types.
- **`InputBuilder`** assembles `input.performActions` sequences.

Every type and method lives in the namespace of the module it belongs with, such as `WebDriverBiDi.BrowsingContext` and `WebDriverBiDi.Input`, so no extra `using` directive is needed.

Nothing here waits for page state, retries, or keeps state between calls; for that, see [Dramaturge](https://www.nuget.org/packages/Dramaturge), which also records network traffic as HAR files. For browsers to drive, see the [Browser Setup Guide](../browser-setup.md).

## Installation

```bash
dotnet add package WebDriverBiDi.Extensions
```

## Extension Methods

[!code-csharp[Extensions Quick Start](../../code/PackageReadmeSamples.cs#ExtensionsQuickStart)]

| Module | Method | Returns |
| --- | --- | --- |
| Session | `SubscribeAsync(eventNames, browsingContextIds)` | The subscription ID |
| Session | `UnsubscribeAsync(subscriptionId)` | |
| BrowsingContext | `GetTopLevelBrowsingContextsAsync()` | The tabs and windows, without their frames |
| BrowsingContext | `NavigateAsync(contextId, url, wait)` | The URL navigated to |
| BrowsingContext | `CaptureScreenshotAsync(contextId, origin)` | The PNG image, as `byte[]` |
| BrowsingContext | `LocateNodesByCssSelectorAsync`, `ByXPathAsync`, `ByAccessibleRoleAsync`, `ByVisibleTextAsync` | References to the matching nodes |
| BrowsingContext | `CloseAsync(contextId)` | |
| Script | `CallFunctionAsync(contextId, function)` and `CallFunctionAsync<T>` | The result, as a `RemoteValue` or the `RemoteValue` type `T` |
| Script | `AddPreloadScriptAsync(function)` / `RemovePreloadScriptAsync(id)` | The preload script ID |
| Input | `ClickElementAsync(contextId, element)`, `SendKeysAsync(contextId, text)` | |
| Input | `PerformActionsAsync(contextId, builder)`, `ReleaseActionsAsync(contextId)` | |

For the browsing contexts of a subscription and the nodes to search within, an empty list means the same as `null`: every context, or the whole document.

Every method takes the same optional timeout override and `CancellationToken` as the command it sends.

`CallFunctionAsync` awaits a returned promise. When the function throws, it throws a `ScriptException`:

[!code-csharp[Script That Throws](../../code/advanced/ExtensionsSamples.cs#ScriptThatThrows)]

The message gives the line and column counted from one; `Details` holds the zero-based numbers the browser reported. Chrome runs the function inside code of its own and counts that code too, so the line it reports is later than the line in your function.

`SendKeysAsync` types into whichever element has focus. To type into a particular element, click it first, or focus it with a script.

## Input

[!code-csharp[Input](../../code/PackageReadmeSamples.cs#ExtensionsInput)]

The helper methods cover the common gestures:

[!code-csharp[Input Helpers](../../code/advanced/ExtensionsSamples.cs#InputHelpers)]

The helpers that take an element do not scroll to it. If it is not in view, the browser either rejects the actions with `ErrorCode.MoveTargetOutOfBounds` or, as Chrome sometimes does, reports success after acting on something else. Scroll to it first:

[!code-csharp[Scroll with a Script](../../code/advanced/ExtensionsSamples.cs#ScrollWithScript)]

### How Ticks Work

The builder follows the protocol's model:
- Each input source (a keyboard, a pointer, a wheel, or a `none` source, which pauses or scrolls an element into view) has its own list of actions.
- The browser runs them in ticks: in each tick it takes the next action from every source.
- `AddAction` adds a tick in which one source acts and every other source pauses.
- `AddActions` adds a tick in which several sources act together, with at most one action for each source.

A source created partway through pauses for the ticks that came before it.

[!code-csharp[Simultaneous Sources](../../code/advanced/ExtensionsSamples.cs#InputSimultaneousSources)]

`DefaultKeyInputSource`, `DefaultPointerInputSource` (a mouse), `DefaultWheelInputSource`, and `DefaultNoneInputSource` are created the first time they are used. `CreatePointerInputSource` adds another pointer, such as a pen or a touch point for multi-touch, and that pointer never becomes the default. `Clear()` removes every source and action, including the defaults.

Pointer coordinates are fractional CSS pixels. `PointerActionProperties` sets the pen and touch properties the protocol defines: width, height, pressure, tangential pressure, twist, and altitude and azimuth angles.

Typed text is split into user-perceived characters, so an emoji (including a family, a flag, or one with a skin tone) or a letter with combining accents is sent as one key, on .NET Framework too. A line break (`\n`, `\r` or `\r\n`) is sent as `Keys.Enter` and a tab as `Keys.Tab`, so in a single-line field they can submit the form or move the focus, as they do for a user.

`Keys.Enter` and `Keys.Equal` are the keys of the number pad. A page that looks only at the name of the key sees no difference, but one that looks at its position (`event.code`) does. For the main keyboard, use `Keys.Return` and `"="`.

### Scrolling an Element into View

`NoneInputSource.CreateScrollIntoView` scrolls an element into the viewport as one step of a sequence. The optional `block` and `inline` arguments set where the element ends up on each axis, as `Start`, `Center`, `End`, or `Nearest`. `block` is the axis along which lines of text stack (vertical for horizontal text), and `inline` is the one along which text runs. When they are left out, the browser uses `End` for `block` and `Nearest` for `inline`. The browser scrolls only when the element is not already in view, unless `onlyIfNecessary` is `false`.

[!code-csharp[Scroll into View](../../code/advanced/ExtensionsSamples.cs#InputScrollIntoView)]

At the time of writing, Chrome and Firefox do not support this action, and reject the whole action sequence with an `invalid argument` error. Until they do, scroll with a script, as shown under [Input](#input).

## See Also

- [Input Module](../modules/input.md): the protocol commands these conveniences send
- [WebDriverBiDi.Extensions NuGet package](https://www.nuget.org/packages/WebDriverBiDi.Extensions)
