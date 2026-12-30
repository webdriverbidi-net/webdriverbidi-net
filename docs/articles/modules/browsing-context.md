# Browsing Context Module

The Browsing Context module provides functionality for managing browser tabs, windows, and iframes, as well as navigating and interacting with pages.

## Overview

A **browsing context** represents a document environment in the browser. This can be:

- A browser tab
- A browser window
- An iframe within a page

Each browsing context has a unique identifier used to target operations.

## Accessing the Module

[!code-csharp[Accessing Module](../../code/modules/BrowsingContextModuleSamples.cs#AccessingModule)]

## Timeout and Cancellation

All commands in this module accept optional `timeoutOverride` and `CancellationToken` parameters. Use `timeoutOverride` to set a per-command timeout (defaults to `BiDiDriver.DefaultCommandTimeout` when omitted). Use `CancellationToken` for cooperative cancellation. The [Navigation with Timeout](#navigation-with-timeout) section below shows an example for `NavigateAsync`; the same parameters apply to all other commands (e.g., `ActivateAsync`, `CaptureScreenshotAsync`, `CreateAsync`). See the [API Design Guide](../advanced/api-design.md#timeout-and-cancellation) for more examples.

## Getting Browsing Contexts

### Get All Contexts

[!code-csharp[Get All Contexts](../../code/modules/BrowsingContextModuleSamples.cs#GetAllContexts)]

### Get Specific Context

[!code-csharp[Get Specific Context](../../code/modules/BrowsingContextModuleSamples.cs#GetSpecificContext)]

### Get Only Top-Level Contexts

[!code-csharp[Get Only Top-Level Contexts](../../code/modules/BrowsingContextModuleSamples.cs#GetOnlyTop-LevelContexts)]

## Creating Contexts

### Create a New Tab

[!code-csharp[Create New Tab](../../code/modules/BrowsingContextModuleSamples.cs#CreateNewTab)]

### Create a New Window

[!code-csharp[Create New Window](../../code/modules/BrowsingContextModuleSamples.cs#CreateNewWindow)]

### Create Context in User Context

[!code-csharp[Create Context in User Context](../../code/modules/UserContextSamples.cs#CreateContextinUserContext)]

## Navigation

### Basic Navigation

[!code-csharp[Basic Navigation](../../code/modules/BrowsingContextModuleSamples.cs#BasicNavigation)]

### Wait for Page Load

[!code-csharp[Wait for Page Load](../../code/modules/BrowsingContextModuleSamples.cs#WaitforPageLoad)]

Readiness states:
- `ReadinessState.None`: Return once the navigation is committed, without waiting for the document to load
- `ReadinessState.Interactive`: Wait for DOM ready
- `ReadinessState.Complete`: Wait for full page load (including images, CSS)

### Navigation with Timeout

Use the `timeoutOverride` parameter (second argument to `NavigateAsync`) to fail fast when a page takes too long to load:

[!code-csharp[Navigation with Timeout](../../code/modules/BrowsingContextModuleSamples.cs#NavigationwithTimeout)]

### Traversing History

Use `TraverseHistoryAsync` to navigate back or forward in the browser history. The method takes a `TraverseHistoryCommandParameters` object with the browsing context ID and a delta value: negative for back, positive for forward. The method returns `TraverseHistoryCommandResult` (an empty result indicating success).

### Back/Forward Navigation

[!code-csharp[Back/Forward Navigation](../../code/modules/BrowsingContextModuleSamples.cs#Back/ForwardNavigation)]

### Reload Page

[!code-csharp[Reload Page](../../code/modules/BrowsingContextModuleSamples.cs#ReloadPage)]

## Closing Contexts

### Close a Tab

[!code-csharp[Close Tab](../../code/modules/BrowsingContextModuleSamples.cs#CloseTab)]

### Close All Tabs in User Context

[!code-csharp[Close All Tabs in User Context](../../code/modules/BrowsingContextModuleSamples.cs#CloseAllTabsinUserContext)]

## Locating Elements

The Browsing Context module provides element location functionality. `LocateNodesAsync` takes one of five locators:

| Locator | Finds |
|---|---|
| `CssLocator` | Elements matching a CSS selector |
| `XPathLocator` | Nodes matching an XPath expression |
| `InnerTextLocator` | Elements by their visible text. `MatchType` chooses a full or partial match, `IgnoreCase` ignores case, and `MaxDepth` limits how deep the search goes. The text cannot be empty |
| `AccessibilityLocator` | Elements by accessible `Role`, `Name` or both. At least one must be set |
| `ContextLocator` | The element, such as an `iframe`, that hosts a child browsing context. The child must be a direct child of the context searched, and `StartNodes` must be empty |

### Locate by CSS Selector

[!code-csharp[Locate by CSS Selector](../../code/modules/BrowsingContextModuleSamples.cs#LocatebyCSSSelector)]

### Locate by XPath

[!code-csharp[Locate by XPath](../../code/modules/BrowsingContextModuleSamples.cs#LocatebyXPath)]

### Locate by Visible Text

[!code-csharp[Locate by Inner Text](../../code/modules/BrowsingContextModuleSamples.cs#LocatebyInnerText)]

### Locate by Accessibility Attributes

[!code-csharp[Locate by Accessibility](../../code/modules/BrowsingContextModuleSamples.cs#LocatebyAccessibility)]

### Locate the Element Hosting a Frame

[!code-csharp[Locate by Context](../../code/modules/BrowsingContextModuleSamples.cs#LocatebyContext)]

### Locate with Maximum Results

[!code-csharp[Locate with Maximum Results](../../code/modules/BrowsingContextModuleSamples.cs#LocatewithMaximumResults)]

### Locate Within Element

[!code-csharp[Locate Within Element](../../code/modules/BrowsingContextModuleSamples.cs#LocateWithinElement)]

## Setting Viewport

The Browsing Context module provides `SetViewportAsync` to control the viewport dimensions and device pixel ratio of a browsing context. This is useful for responsive layouts, mobile emulation, and consistent screenshot capture.

### Set Viewport Size

[!code-csharp[Set Viewport Size](../../code/modules/BrowsingContextModuleSamples.cs#SetViewportSize)]

### Reset Viewport to Default

To restore the viewport to its default dimensions, use `SetViewportCommandParameters.ResetToDefaultViewport`:

[!code-csharp[Reset Viewport to Default](../../code/modules/BrowsingContextModuleSamples.cs#ResetViewportToDefault)]

## Content Security Policy Bypass

Use `SetBypassCSPAsync` to bypass Content Security Policy (CSP) for specific browsing contexts. This is useful when testing pages that enforce strict CSP rules or when loading resources that would otherwise be blocked. At the time of writing, Firefox does not support this command,
and answers it with an `unknown command` error.

### Enable CSP Bypass

[!code-csharp[Enable CSP Bypass](../../code/modules/BrowsingContextModuleSamples.cs#EnableCSPBypass)]

### Clear CSP Bypass Override

To restore default CSP behavior, use `SetBypassCSPCommandParameters.ResetBypassCSP`:

[!code-csharp[Clear CSP Bypass Override](../../code/modules/BrowsingContextModuleSamples.cs#ClearCSPBypassOverride)]

## Capturing Screenshots

### Screenshot of Entire Viewport

[!code-csharp[Screenshot of Viewport](../../code/modules/BrowsingContextModuleSamples.cs#ScreenshotofViewport)]

### Screenshot of Specific Element

[!code-csharp[Screenshot of Element](../../code/modules/BrowsingContextModuleSamples.cs#ScreenshotofElement)]

### Clipped Screenshot

[!code-csharp[Clipped Screenshot](../../code/modules/BrowsingContextModuleSamples.cs#ClippedScreenshot)]

## Printing to PDF

[!code-csharp[Print to PDF](../../code/modules/BrowsingContextModuleSamples.cs#PrinttoPDF)]

### PDF with Custom Settings

[!code-csharp[PDF with Custom Settings](../../code/modules/BrowsingContextModuleSamples.cs#PDFwithCustomSettings)]

## Screencasting

`StartScreencastAsync` begins a screencast of a browsing context, and `StopScreencastAsync` ends it.
Pass a `StartScreencastCommandParameters` (configuring the target context, and optionally the
`DestinationFolder` the screencast file is saved to, the output `MimeType`, and `Video`/`Audio` track
settings) to start the capture. The result carries a
`ScreencastId`; stopping requires that ID, passed in the `StopScreencastCommandParameters`
constructor. Screencast output is written by the remote end for the duration of the capture.

## Handling User Prompts

By default the browser dismisses a prompt as soon as it opens, and `HandleUserPromptAsync` then fails with a `no such
alert` error. To handle prompts yourself, create the session with an `UnhandledPromptBehavior` that leaves them open:

[!code-csharp[Leave Prompts Open](../../code/modules/BrowsingContextModuleSamples.cs#LeavePromptsOpen)]

A session that already exists when you connect to it keeps the behavior it was created with. In Chromium-based browsers
you can instead set `UnhandledPromptBehavior` on a user context you create; Firefox currently ignores it there.

While a prompt is open, the page is blocked: a command that caused the prompt, such as an `EvaluateAsync` that calls
`confirm()`, does not complete until the prompt is handled.

### Accept Alert/Confirm

[!code-csharp[Accept Alert](../../code/modules/BrowsingContextModuleSamples.cs#AcceptAlert)]

### Dismiss Prompt

[!code-csharp[Dismiss Prompt](../../code/modules/BrowsingContextModuleSamples.cs#DismissPrompt)]

### Enter Text in Prompt

[!code-csharp[Enter Text in Prompt](../../code/modules/BrowsingContextModuleSamples.cs#EnterTextinPrompt)]

## Activation

### Bring Tab to Foreground

[!code-csharp[Activate Tab](../../code/modules/BrowsingContextModuleSamples.cs#ActivateTab)]

## Events

### Navigation Events

The browsing context module raises seven navigation events, each carrying `NavigationEventArgs`:
`OnNavigationStarted`, `OnNavigationCommitted`, `OnFragmentNavigated` (a same-document navigation to a
URL fragment), `OnDomContentLoaded`, `OnLoad`, `OnNavigationFailed`, and `OnNavigationAborted`.

Three further events accompany a navigation but carry their own argument types: `OnHistoryUpdated`
(`HistoryUpdatedEventArgs`), `OnDownloadWillBegin` (`DownloadWillBeginEventArgs`) and `OnDownloadEnd`
(`DownloadEndEventArgs`). The sample below adds observers for those alongside the navigation events; subscribe to each event with `Session.SubscribeAsync` for the remote end to send it.

[!code-csharp[Navigation Events](../../code/modules/BrowsingContextModuleSamples.cs#NavigationEvents)]

### Context Lifecycle Events

`OnContextCreated` carries `ContextCreatedEventArgs` and `OnContextDestroyed` carries
`ContextDestroyedEventArgs`. Both expose the same context properties as a `BrowsingContextInfo` in a
`GetTreeAsync` result (`BrowsingContextId`, `Url`, `Title`, `UserContextId`, `ClientWindowId`, `OriginalOpenerId`,
`ParentId`, and `Children`). `ContextCreatedEventArgs` adds `HasPlannedNavigation`, a `bool?` that is `true` when
the browser will navigate the new context right after the event is sent, and `null` when the remote end omits the
field, as the Chromium mapper does. When it is `true`, `Url` is usually the initial `about:blank` rather than the
page the context will load.

[!code-csharp[Context Lifecycle Events](../../code/modules/BrowsingContextModuleSamples.cs#ContextLifecycleEvents)]

When you subscribe, the browser sends a `contextCreated` event for every context that is already open, so an observer
added before subscribing sees them all. To handle the open contexts with the same code without subscribing, convert each
one in a `GetTreeAsync` result with `ToContextCreatedEventArgs()`; do not do both, or each open context is handled twice.
The protocol does not send a parent ID with the children in a tree, so pass the parent's ID when converting a child; without it, the child looks
like a top-level context. `HasPlannedNavigation` is `null` on a converted context.

[!code-csharp[Handle Existing Contexts](../../code/modules/BrowsingContextModuleSamples.cs#HandleExistingContexts)]

### User Prompt Events

[!code-csharp[User Prompt Events](../../code/modules/BrowsingContextModuleSamples.cs#UserPromptEvents)]

### Download Events

`OnDownloadWillBegin` fires when the browser is about to begin a file download. The event args
(`DownloadWillBeginEventArgs`) carry the download ID (`DownloadId`), the suggested file name
(`SuggestedFileName`), the originating URL (`Url`), and the browsing context ID
(`BrowsingContextId`).

`OnDownloadEnd` fires when the download finishes. The event args (`DownloadEndEventArgs`) carry
the same `DownloadId` and `Url`, along with `Status` (`DownloadEndStatus.Complete` or
`DownloadEndStatus.Canceled`). `DownloadEndEventArgs` is abstract, and the status decides its type. A
completed download arrives as `DownloadCompleteEventArgs`, whose `FilePath` is the path of the
downloaded file, or null when the remote end cannot supply one. A canceled download arrives as
`DownloadCanceledEventArgs`, which has no file path. To reach `FilePath`, call
`TryAs<DownloadCompleteEventArgs>()`, or `As<DownloadCompleteEventArgs>()` when the download is known to
have completed; `As<T>()` throws a `WebDriverBiDiException` when the event args are the other type.

[!code-csharp[Download Events](../../code/modules/BrowsingContextModuleSamples.cs#DownloadEvents)]

> **Note:** Both events must be subscribed to via `Session.SubscribeAsync` before they are
> delivered. Use `"browsingContext.downloadWillBegin"` and `"browsingContext.downloadEnd"` as the
> event names.

## Common Patterns

### Wait for Page Load Pattern

[!code-csharp[Wait for Page Load Pattern](../../code/modules/BrowsingContextModuleSamples.cs#WaitforPageLoadPattern)]

### Multi-Tab Pattern

[!code-csharp[Multi-Tab Pattern](../../code/modules/BrowsingContextModuleSamples.cs#Multi-TabPattern)]

## Best Practices

1. **Always wait for readiness**: Use `ReadinessState.Complete` for reliable automation
2. **Handle prompts**: Set up observers for user prompts before triggering actions that may create them
3. **Clean up contexts**: Close tabs when done to free resources
4. **Use appropriate locators**: CSS selectors are generally faster than XPath
5. **Cache context IDs**: Store context IDs rather than repeatedly calling GetTree

## Error Handling

Commands in this module throw `WebDriverBiDiCommandException` when the browser returns a protocol error response (for example, when a browsing context ID is invalid or a navigation target cannot be reached), and `WebDriverBiDiTimeoutException` when a command exceeds its timeout. See the [Error Handling guide](../advanced/error-handling.md) for full details on exception types, `TransportErrorBehavior` options, and recommended catch patterns.

## Next Steps

- [Script Module](script.md): Execute JavaScript in browsing contexts
- [Input Module](input.md): Simulate user interactions
- [Network Module](network.md): Monitor navigation traffic
- [Examples](../examples/common-scenarios.md): See complete examples

## API Reference

See the [API documentation](../../api/index.md) for complete details on all classes and methods.

