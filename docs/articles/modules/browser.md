# Browser Module

The Browser module provides browser-level operations including managing user contexts and controlling browser windows.

## Overview

The Browser module allows you to:

- Manage user contexts (profiles/incognito)
- Control browser window state
- Set download behavior
- Set file dialog behavior
- Close the browser

## Accessing the Module

[!code-csharp[Accessing Module](../../code/modules/BrowserModuleSamples.cs#AccessingModule)]

## Timeout and Cancellation

All commands in this module accept optional `timeoutOverride` and `CancellationToken` parameters. Use `timeoutOverride` to set a per-command timeout (defaults to `BiDiDriver.DefaultCommandTimeout` when omitted). Use `CancellationToken` for cooperative cancellation. See the [API Design Guide](../advanced/api-design.md#timeout-and-cancellation) for details and examples.

## User Contexts

User contexts represent isolated browsing sessions (similar to browser profiles or incognito windows).

### Create User Context

[!code-csharp[Create User Context](../../code/modules/BrowserModuleSamples.cs#CreateUserContext)]

### Get User Contexts

[!code-csharp[Get User Contexts](../../code/modules/BrowserModuleSamples.cs#GetUserContexts)]

### Remove User Context

[!code-csharp[Remove User Context](../../code/modules/BrowserModuleSamples.cs#RemoveUserContext)]

### Create Tab in User Context

[!code-csharp[Create Tab in User Context](../../code/modules/BrowserModuleSamples.cs#CreateTabinUserContext)]

## Client Windows

Client windows represent the browser window frames.

### Get Client Windows

[!code-csharp[Get Client Windows](../../code/modules/BrowserModuleSamples.cs#GetClientWindows)]

### Set Window State

[!code-csharp[Set Window State](../../code/modules/BrowserModuleSamples.cs#SetWindowState)]

### Set Window Size

[!code-csharp[Set Window Size](../../code/modules/BrowserModuleSamples.cs#SetWindowSize)]

## Download Behavior

Control how the browser handles downloads.

### Allow Downloads

[!code-csharp[Allow Downloads](../../code/modules/BrowserModuleSamples.cs#AllowDownloads)]

### Deny Downloads

[!code-csharp[Deny Downloads](../../code/modules/BrowserModuleSamples.cs#DenyDownloads)]

### Reset Download Behavior

To remove a download behavior override and restore the browser's default handling, pass `SetDownloadBehaviorCommandParameters.ResetDownloadBehavior`. It returns a new instance on each access, so you can add entries to its `UserContextIds` to reset the behavior for those user contexts only:

[!code-csharp[Reset Download Behavior](../../code/modules/BrowserModuleSamples.cs#ResetDownloadBehavior)]

## File Dialog Behavior

Control how the browser handles file dialogs, such as the one opened by clicking an `input type="file"` element. The behavior is configured before a dialog opens, and takes precedence over the `File` and `Default` user prompt handlers of the session.

> **Browser support:** at the time of writing, Chrome and Firefox do not support `browser.setFileDialogBehavior`, and answer it with an `unknown command` error.

### Accept File Dialogs

Accepting selects the given paths without displaying the dialog:

[!code-csharp[Accept File Dialogs](../../code/modules/BrowserModuleSamples.cs#AcceptFileDialogs)]

Pass additional paths to the `FileDialogBehaviorAccept` constructor, or add them to its `Paths` property, to select multiple files. The browser interprets the paths, and might require them to be absolute. If it cannot select them in a given dialog (for example, a file does not exist, or there are multiple paths but the dialog accepts only one), it dismisses the dialog without reporting an error.

### Dismiss File Dialogs

[!code-csharp[Dismiss File Dialogs](../../code/modules/BrowserModuleSamples.cs#DismissFileDialogs)]

### Reset File Dialog Behavior

To remove a file dialog behavior override and restore the browser's default handling, pass `SetFileDialogBehaviorCommandParameters.ResetFileDialogBehavior`. It returns a new instance on each access, so you can add entries to its `UserContextIds` to reset the behavior for those user contexts only:

[!code-csharp[Reset File Dialog Behavior](../../code/modules/BrowserModuleSamples.cs#ResetFileDialogBehavior)]

To be notified when a file dialog opens, see the [FileDialogOpened event](input.md#filedialogopened).

## Closing Browser

### Close Browser

[!code-csharp[Close Browser](../../code/modules/BrowserModuleSamples.cs#CloseBrowser)]

Note: This closes the entire browser, not just a tab. To close a tab, use `BrowsingContext.CloseAsync`, passing a `CloseCommandParameters` identifying the browsing context to close.

## Common Patterns

### Isolated Session Pattern

[!code-csharp[Isolated Session Pattern](../../code/modules/BrowserModuleSamples.cs#IsolatedSessionPattern)]

### Multi-Window Testing

[!code-csharp[Multi-Window Testing](../../code/modules/BrowserModuleSamples.cs#Multi-WindowTesting)]

## Best Practices

1. **Clean up user contexts**: Remove user contexts when done to free resources
2. **Use default context**: The default user context exists automatically
3. **Test window states**: Not all window states work on all platforms
4. **Handle downloads carefully**: Set download behavior before triggering downloads

## Error Handling

Commands in this module throw `WebDriverBiDiCommandException` when the browser returns a protocol error response, and `WebDriverBiDiTimeoutException` when a command exceeds its timeout. See the [Error Handling guide](../advanced/error-handling.md) for full details on exception types, `TransportErrorBehavior` options, and recommended catch patterns.

## Next Steps

- [Browsing Context Module](browsing-context.md): Working with tabs and windows
- [Storage Module](storage.md): Managing cookies and storage
- [API Reference](../../api/index.md): Complete API documentation

