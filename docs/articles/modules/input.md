# Input Module

The Input module provides functionality for simulating user input including mouse, keyboard, touch, and wheel events.

## Overview

The Input module allows you to:

- Simulate mouse movements and clicks
- Send keyboard input
- Perform touch gestures
- Simulate wheel scrolling
- Scroll an element into view
- Chain multiple actions together

## Accessing the Module

[!code-csharp[Accessing Module](../../code/modules/InputModuleSamples.cs#AccessingModule)]

## Timeout and Cancellation

All commands in this module accept optional `timeoutOverride` and `CancellationToken` parameters. Use `timeoutOverride` to set a per-command timeout (defaults to `BiDiDriver.DefaultCommandTimeout` when omitted). Use `CancellationToken` for cooperative cancellation. See the [API Design Guide](../advanced/api-design.md#timeout-and-cancellation) for details and examples.

## Performing Actions

### Mouse Click

[!code-csharp[Mouse Click](../../code/modules/InputModuleSamples.cs#MouseClick)]

### Keyboard Input

[!code-csharp[Keyboard Input](../../code/modules/InputModuleSamples.cs#KeyboardInput)]

### Click on Element

[!code-csharp[Click on Element](../../code/modules/InputModuleSamples.cs#ClickonElement)]

### Scroll an Element into View

`ScrollIntoViewAction` scrolls an element into the viewport partway through an action sequence. It belongs to a
`NoneSourceActions` source, because it does not come from an input device. Identify the element with an
`ElementOrigin`, and optionally set:

- `Block` and `Inline`: where the element ends up on the block axis (vertical in horizontal text) and the inline
  axis, as `Start`, `Center`, `End` or `Nearest`. The browser uses `End` for `Block` and `Nearest` for `Inline`
  when they are not set.
- `OnlyIfNecessary`: when `true`, the default, the browser scrolls only if the element is not already in view.
  Set it to `false` to apply the alignment even then.

Actions from every source in one call run together, one tick at a time: tick 1 runs the first action of each
source, tick 2 the second, and so on. To scroll before clicking, give the pointer source a `PauseAction` for the
tick in which the scroll happens:

[!code-csharp[Scroll into View](../../code/modules/InputModuleSamples.cs#ScrollIntoView)]

> **Browser support:** at the time of writing, Chrome and Firefox do not support this action, and reject the whole
> action sequence with an `invalid argument` error. Until they do, scroll with a script that calls the element's
> `scrollIntoView` method.

The `InputBuilder` in WebDriverBiDi.Extensions adds the pauses for you; see
[Scrolling an Element into View](../advanced/webdriverbidi-extensions.md#scrolling-an-element-into-view).

### Send Keys to Element

[!code-csharp[Send Keys to Element](../../code/modules/InputModuleSamples.cs#SendKeystoElement)]

### Modifier Keys

[!code-csharp[Modifier Keys](../../code/modules/InputModuleSamples.cs#ModifierKeys)]

### Reusing an Input Source Across Calls

Every `SourceActions` object (`KeySourceActions`, `PointerSourceActions`, `WheelSourceActions`, `NoneSourceActions`)
is identified on the remote end by its `SourceId` (sent as `id`). The browser keeps per-source state — which keys and buttons are
currently pressed, and where the pointer is — keyed by that ID, and the state persists across
`PerformActionsAsync` calls until you call `ReleaseActionsAsync`. By default a new source gets a random ID, so
each call starts from a fresh, released source. To continue a sequence across calls (for example, press in one
call and drag-and-release in another), create the source with an explicit ID and reuse it:

[!code-csharp[Reusing Input Source IDs](../../code/modules/InputModuleSamples.cs#ReusingInputSourceIds)]

Two sources in the same `PerformActionsAsync` call must have different IDs.

### Release Actions

[!code-csharp[Release Actions](../../code/modules/InputModuleSamples.cs#ReleaseActions)]

### Set Files on File Input

Use `SetFilesAsync` to programmatically set files on an `input type="file"` element without opening the file dialog. Locate the file input element, create `SetFilesCommandParameters` with the browsing context and element reference, add file paths to the `Files` collection, and call `SetFilesAsync`:

[!code-csharp[Set Files](../../code/modules/InputModuleSamples.cs#SetFiles)]

The file path format depends on the browser and driver; consult your driver documentation for supported formats.

## Events

### FileDialogOpened

The `OnFileDialogOpened` event fires when a file dialog is opened (for example, when a user clicks an `input type="file"` element). Subscribe to the event to handle file dialogs programmatically. When the event includes an `Element` reference, you can use `SetFilesAsync` with that element to provide files without the user selecting them:

[!code-csharp[File Dialog Opened](../../code/modules/InputModuleSamples.cs#FileDialogOpened)]

Remember to call `Session.SubscribeAsync` with the event name before the file dialog can be triggered. Use `ObservableEventHandlerOptions.RunHandlerAsynchronously` when the handler calls commands such as `SetFilesAsync`.

To choose the files, or dismiss the dialog, before it opens, use [`Browser.SetFileDialogBehaviorAsync`](browser.md#file-dialog-behavior). At the time of writing, Chrome and Firefox do not support that command.

## Common Key Constants

[!code-csharp[Common Key Constants](../../code/modules/InputModuleSamples.cs#CommonKeyConstants)]

Use Unicode values for special keys: Enter `\uE007`, Tab `\uE004`, Control `\uE009`, etc. A partial list is in the table below.

| Key         | Unicode Value |
|-------------|---------------|
| Enter       | `\uE007`      |
| Tab         | `\uE004`      |
| Backspace   | `\uE003`      |
| Delete      | `\uE017`      |
| Escape      | `\uE00C`      |
| Control     | `\uE009`      |
| Shift       | `\uE008`      |
| Alt         | `\uE00A`      |
| Arrow Up    | `\uE013`      |
| Arrow Down  | `\uE015`      |
| Arrow Left  | `\uE012`      |
| Arrow Right | `\uE014`      |

## Best Practices

1. **Release actions**: Call `ReleaseActionsAsync` between test scenarios
2. **Use delays**: Add small delays between actions for reliability
3. **Focus elements**: Click or tab to elements before sending keys
4. **Check element state**: Ensure elements are visible and enabled

## Building Action Sequences with InputBuilder

The `WebDriverBiDi.Extensions` package adds an `InputBuilder` that assembles action sequences tick by tick, helpers for clicks, typing, key chords, drag-and-drop, and scrolling, and a `Keys` class naming the special keys:

[!code-csharp[Input Builder](../../code/PackageReadmeSamples.cs#ExtensionsInput)]

See [WebDriverBiDi.Extensions](../advanced/webdriverbidi-extensions.md#input) for how ticks work and how to use several input sources at once.

## Error Handling

Commands in this module throw `WebDriverBiDiCommandException` when the browser returns a protocol error response (for example, when an action sequence targets an invalid element or browsing context), and `WebDriverBiDiTimeoutException` when a command exceeds its timeout. See the [Error Handling guide](../advanced/error-handling.md) for full details on exception types, `TransportErrorBehavior` options, and recommended catch patterns.

## Next Steps

- [Browsing Context Module](browsing-context.md): Locating elements to interact with
- [Examples](../examples/form-submission.md): Form interaction examples
- [API Reference](../../api/index.md): Complete API documentation

