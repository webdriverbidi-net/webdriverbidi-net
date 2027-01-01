# Error Handling

This guide covers comprehensive error handling strategies for WebDriverBiDi.NET applications.

## Overview

WebDriverBiDi.NET operations can fail for various reasons:
- Network connectivity issues
- Browser crashes or disconnections
- Invalid command parameters
- Timeout waiting for responses
- JavaScript exceptions in the browser
- Protocol-level errors

Understanding how to handle these errors properly is crucial for building robust automation.

## Exception Types

### Exception Hierarchy

Every *protocol-level* failure is reported through `WebDriverBiDiException`, so one catch clause covers everything the browser or the connection can do to you. Caller mistakes surface as the usual .NET exceptions instead, which are listed [below](#exception-hierarchy) after the table. The more specific protocol types let you react differently to different failures:

```
Exception
└── WebDriverBiDiException
    ├── WebDriverBiDiErrorResponseException (abstract)
    │   ├── WebDriverBiDiCommandException
    │   └── WebDriverBiDiProtocolException
    ├── WebDriverBiDiTimeoutException
    ├── WebDriverBiDiConnectionException
    └── WebDriverBiDiSerializationException
```

| Type | Thrown when | Where you see it |
|------|-------------|------------------|
| `WebDriverBiDiCommandException` | The browser answers a command with an error response | From the command call (`NavigateAsync`, `ExecuteCommandAsync`, ...) |
| `WebDriverBiDiProtocolException` | The browser sends an error response that matches no pending command | Never from a command call; routed through `UnexpectedErrorBehavior` (ignored, collected, or thrown from the next command) |
| `WebDriverBiDiTimeoutException` | A command is not sent and answered within the command timeout; a connection does not open within its `StartupTimeout`; a send does not obtain exclusive access to the connection within its `DataTimeout`; or an operation does not obtain exclusive access to the connection within `Transport.ConnectionLockTimeout` (see [Transport Connection Lock Timeout](connection-management.md#transport-connection-lock-timeout)) | From the command call, or from `StartAsync` or `StopAsync` |
| `WebDriverBiDiConnectionException` | Sending while not connected; starting an already-started driver; the connection drops before a command is sent and answered, or is stopped before it is sent; the connection cannot be opened; or the connection is lost while the session is being established (see [Losing the connection while connecting](connection-management.md#losing-the-connection-while-connecting)) | From the command call, or from `StartAsync` |
| `WebDriverBiDiSerializationException` | Command parameters cannot be serialized, or a response cannot be deserialized | From the command call. A malformed error response or event that belongs to no command is routed through `ProtocolErrorBehavior` instead, and a message that is not valid JSON through `UnknownMessageBehavior` |
| `WebDriverBiDiException` (directly) | The driver is stopped while a command waits for its response; a command returns no result or a result of the wrong type; a duplicate command ID; exactly one error was recorded under `TransportErrorBehavior.Terminate`, which becomes the `InnerException`; an `As<T>()` cast fails on a `RemoteValue`, `EvaluateResult`, `RealmInfo`, `EntryAddedEventArgs`, `DownloadEndEventArgs` or `ProxyConfigurationResult`; a conversion to a `LocalValue` or a remote reference fails; an observer is added to an event that already has its maximum number; `StartCapturingTasks()` is called while a capture session is active; event arguments of an unexpected type | From the call that performed the cast, conversion, registration, capture, or command |

`WebDriverBiDiErrorResponseException` is the abstract base of the two types that carry a structured error from the browser. It exposes `ErrorDetails` (the raw `ErrorResult`), `ErrorCode` (the `ErrorCode` enum value, or `ErrorCode.UnsetErrorCode` for an unrecognized error string), `ProtocolErrorType`, `ProtocolErrorMessage`, and `RemoteStackTrace`. Prefer `ErrorCode` over inspecting `Message` when deciding how to react.

Library calls also throw the usual .NET exceptions for caller mistakes: `ArgumentNullException`/`ArgumentOutOfRangeException` (null parameters, negative timeouts), `ArgumentException` (a connection string the connection cannot accept, such as a `StartAsync` URL that is not an absolute `ws`/`wss` URI), `ObjectDisposedException` (using a disposed driver), `InvalidOperationException` (registering a module, event, or resolver after `StartAsync`), and `OperationCanceledException` (a canceled `CancellationToken`). `StopAsync` throws `AggregateException` when errors were accumulated under `TransportErrorBehavior.Collect`, and the next command throws `AggregateException` under `Terminate` when more than one error accumulated (see [Transport Error Behavior Configuration](#transport-error-behavior-configuration)).

Catching each type:

[!code-csharp[Exception Hierarchy](../../code/error-handling/ErrorHandlingSamples.cs#ExceptionHierarchy)]

### WebDriverBiDiException

Catching the base type handles every library failure in one place:

[!code-csharp[WebDriverBiDiException](../../code/error-handling/ErrorHandlingSamples.cs#WebDriverBiDiException)]

### Common Error Scenarios

Use `ErrorCode` on `WebDriverBiDiCommandException` to distinguish the error responses you expect to handle:

[!code-csharp[Common Error Scenarios](../../code/error-handling/ErrorHandlingSamples.cs#CommonErrorScenarios)]

## Transport Error Behavior Configuration

WebDriverBiDi.NET allows you to configure how transport-layer errors are handled using the `TransportErrorBehavior` enum. This controls errors that no command call can report: exceptions in event handlers, and messages from the browser that the transport cannot process or does not recognize.

**Important:** Command errors always throw exceptions immediately, regardless of this setting. This behavior only affects:
- Exceptions thrown by event handlers (`EventHandlerExceptionBehavior`)
- Protocol errors: an error response that matches no pending command, or a registered event, whose payload cannot be deserialized, or an unexpected failure while processing a message (`ProtocolErrorBehavior`)
- Unknown messages: a message that is not valid JSON, or not a command response, error response or registered event (`UnknownMessageBehavior`)
- Unexpected error responses without matching commands (`UnexpectedErrorBehavior`)

**Late responses are not errors.** When a command times out, is canceled by its `CancellationToken`, or is
canceled directly through `Transport.CancelCommand`, the browser does not know that you stopped waiting and
may still answer. The transport remembers the commands among its most recent cancellations (the last
1,024 per session by default, adjustable through `driver.TransportConfiguration.MaxTrackedCanceledCommands`)
and, when such a response or error response arrives, discards it after
logging a `Debug`-level message through `OnLogMessage` and emitting the `CanceledCommandResponseDiscarded`
EventSource event. It is **not** counted under `UnknownMessageBehavior` or `UnexpectedErrorBehavior`, so
a slow navigation that times out and then completes does not terminate the session in `Terminate` mode.
Only a response whose command ID was never issued, or whose command has been forgotten because a full window of
further commands was canceled after it, is treated as an unknown message or unexpected error. The window
counts cancellations, so a command can be forgotten even when the late responses for the commands canceled
after it have already arrived. The commands remembered are those of the current session, so a response to a
command of an earlier session that the connection delivers only after the transport has reconnected is also
treated as an unknown message or unexpected error; command IDs are never reused, so it cannot be mistaken
for the response to a command of the new session.

Each remembered entry is a `CanceledCommandInfo`, carrying the command's `CommandId` and `CommandName`, the
`ResponseType` the answer would have been deserialized to, the `TimeSinceCancellation`, and a `Reason` of type
`CommandCancellationReason`:

| Reason | Meaning |
|---|---|
| `Canceled` | The command's `CancellationToken` fired, or the command was canceled directly through `Transport.CancelCommand` |
| `TimedOut` | The command's timeout elapsed before a response arrived |
| `ConnectionClosed` | The command was still pending when the connection closed |

The reason appears in the `Debug` log message and in the `CanceledCommandResponseDiscarded` EventSource
event's payload, which is how you tell a slow-but-successful command apart from one abandoned at shutdown.

<!-- inline-csharp: the library's own enum declaration, quoted for reference -->
```csharp
public enum TransportErrorBehavior
{
    Ignore,     // Neither collect nor throw; still reported through diagnostics (default)
    Collect,    // Store errors for later inspection
    Terminate   // Throw exception on next command
}
```

### Understanding Event Handler Error Propagation

Event handlers run on separate threads from your main application code. This means exceptions in event handlers don't directly propagate to the calling code. The transport error behavior determines what happens when event handler exceptions occur:

- **Ignore (default)**: Exception is neither collected nor thrown; it is raised on `OnEventHandlerErrorOccurred`
- **Collect**: Exception is stored in a list for later inspection
- **Terminate**: Exception is stored and thrown when you send the next command

For handlers registered with `ObservableEventHandlerOptions.RunHandlerAsynchronously`, this behavior also applies to exceptions that occur after the handler has returned control to the transport thread. In other words, exceptions from handlers being run asynchronously are not silently dropped.

Each failing observer is reported on its own, whether it runs synchronously or asynchronously, and the report identifies it: `OnEventHandlerErrorOccurred` receives the observer's `ObserverId` and `ObserverDescription`, the name of the event it was added to, and the exception it threw. When several observers of one event fail, each is reported separately, and every observer is still notified.

The one important exception is capture session task capture. If you capture async handler tasks by using `WaitForCapturedTasksAsync()` or `WaitForCapturedTasksCompleteAsync()`, those task exceptions remain owned by your code. They are propagated through the captured task path rather than being surfaced again through `EventHandlerExceptionBehavior`. `WaitForCapturedTasksCompleteAsync()` can throw only one exception, so when several handlers fail, the failures after the first do go through `EventHandlerExceptionBehavior`.

### Why Ignore is the Default

WebDriverBiDi.NET defaults all error behaviors to `Ignore` for several important reasons:

**1. Protocol Stability During Evolution**
- The WebDriver BiDi protocol is actively evolving with new features being added regularly
- Browsers may send events or messages that aren't yet fully specified
- Unknown messages (ones that match no structure the library recognizes) are common during protocol transitions
- `Ignore` mode allows automation to continue working even when protocols diverge slightly between library and browser versions

**2. Event Handler Resilience**
- Event handlers are secondary to the main automation flow
- In many cases, a failing log observer or network monitor shouldn't halt critical automation workflows
- Users can explicitly handle errors within their handlers using try-catch blocks
- Forcing all users to handle potential event handler exceptions would add significant boilerplate

**3. Graceful Degradation**
- Libraries like this are often used for web scraping, testing, and monitoring where partial success is acceptable
- Stopping the entire driver on a malformed protocol message would be overly aggressive
- Users can opt-in to stricter error handling (Terminate mode) when needed

**4. Backward Compatibility**
- As browsers implement new WebDriver BiDi features, older library versions will encounter unknown protocol extensions
- `Ignore` allows older library versions to continue functioning with newer browsers
- This is especially important for long-running automation infrastructure

**When to Change from the Default:**
- **Development/Testing**: Use `Terminate` mode to catch issues early and ensure proper error handling
- **Diagnostics**: Use `Collect` mode to gather all errors for troubleshooting
- **Production (with mature code)**: Consider `Terminate` mode once your automation is stable and tested

### Ignore Mode (Default)

Ignore mode neither collects nor throws transport errors. This is the default behavior for all error types. An
ignored error is not silent, though: each kind is still reported through the driver's diagnostic channels, so you
can watch for it without changing the behavior:

| Error | Still reported through |
|---|---|
| Event handler exception | `OnEventHandlerErrorOccurred`, and the `EventHandlerError` EventSource event |
| Protocol error | `OnLogMessage` at `Error`, and, for a payload that cannot be deserialized, the `ProtocolError` EventSource event as well. A fault of the message-processing loop itself raises that EventSource event and is not logged. No observable event is raised for any of them |
| Unknown message | `OnUnknownMessageReceived`, and the `UnknownMessageReceived` EventSource event; a message that is not valid JSON is also written to `OnLogMessage` at `Error` |
| Unexpected error | `OnUnexpectedErrorReceived` |


[!code-csharp[Ignore Mode](../../code/error-handling/ErrorHandlingSamples.cs#IgnoreMode)]

**Use Ignore Mode When:**
- Working with evolving protocol versions where unknown messages are expected
- Event handler failures shouldn't stop critical automation workflows
- You handle all errors within event handlers themselves using try-catch
- Operating in scenarios where graceful degradation is preferred
- Backward compatibility is more important than strict error reporting

**⚠️ Note:** While this is the default, consider using `Terminate` mode during development to catch issues early. The default exists primarily for protocol stability and backward compatibility, not because it's always the best choice for your use case

### Collect Mode

Collect mode stores transport errors in a list, throwing them when the driver is stopped:

[!code-csharp[Collect Mode](../../code/error-handling/ErrorHandlingSamples.cs#CollectMode)]

**Use Collect Mode When:**
- Diagnosing flaky or failing event handlers
- You want to continue operation despite event handler errors
- Testing error resilience of your event handling code
- You need a complete error report after operations
- Protocol errors might be transient

**Important:** Your code continues normally—errors throw when driver stopped as an `AggregateException`.
This includes exceptions from handlers being run asynchronously unless you have explicitly captured those handler tasks via a capture session.

**Collected errors are thrown only by `StopAsync()`.** `DisposeAsync()` calls `StopAsync()` internally, but it catches
the resulting `AggregateException`, logs it at `Warn` level through `OnLogMessage`, and does not rethrow. If you rely on
`await using` (or a bare `DisposeAsync()`) without calling `StopAsync()` first, every collected error is discarded after that single log message.
Always call `await driver.StopAsync()` inside a `try` block and observe the `AggregateException` there, as the sample above
does. Each error is thrown once: one that arises after `StopAsync()` has thrown, such as the later failure of a handler
run asynchronously, is thrown by the next `StopAsync()`, or logged by `DisposeAsync()` if it arises before the disposal
ends. Calling `StartAsync()` first discards it, without an exception or a log message. A `DisposeAsync()` that gives up
waiting for a `StopAsync()` still in progress logs the errors and leaves them for that `StopAsync()` to throw.
The [BIDI043](analyzers.md#available-analyzers) analyzer reports a warning when a `Collect` behavior is configured
in a method that disposes the driver without stopping it first.

**Errors belong to the session they arose in.** An error that arises while the transport processes a message received
in one session, including a fault in a handler run for that message, even one run asynchronously that faults much
later, is collected by that session alone. If the transport has reconnected by the time the error arises, that session
has ended: its collected errors can no longer be thrown by stopping it, and it can no longer be terminated. The error is
therefore not collected by the new session, under `Collect` or `Terminate`; it is logged at `Warn` level through
`OnLogMessage` instead, so it cannot fail or terminate a session it has nothing to do with. The one exception is the
failure of an `OnLogMessage` observer itself: logging it would call the failing observer again, so it is only raised
through `OnEventHandlerErrorOccurred`. An operation you call from an event handler, such as sending a command, works for
the session that is current when you call it, even if the handler was run for an earlier one.

### Terminate Mode

Terminate mode stores exceptions from event handlers and throws them when you send the next command:

[!code-csharp[Terminate Mode](../../code/error-handling/ErrorHandlingSamples.cs#TerminateMode)]

**Note:** If an error log event occurs, the exception won't throw immediately because the event handler runs on a separate thread. The exception will be thrown when you send the next command (e.g., `NavigateAsync`), and your catch block will receive it. With exactly one accumulated error the thrown exception is a `WebDriverBiDiException` wrapping it; if more than one error accumulated before the next command, an `AggregateException` containing all of them is thrown instead, so catch both.

**Why This Matters:**
- Event handlers execute asynchronously on the transport thread
- Your main code doesn't directly wait for event handlers to complete
- Terminate mode ensures errors are eventually reported to your code, including exceptions from handlers being run asynchronously
- The error surfaces when you send the next command, which is a natural synchronization point

**Capture-session-owned exceptions are different:** if you use `WaitForCapturedTasksAsync()` or `WaitForCapturedTasksCompleteAsync()` to take ownership of async handler tasks, exceptions from those tasks propagate through the returned task path instead of terminating on the next command.

**Use Terminate Mode When:**
- You want event handler errors to be reported (recommended for development)
- You need fast failure on protocol errors
- Operating in production with known stable protocol versions
- You prefer explicit error handling over silent failures

### Behavior Comparison

| Mode | Event Handler Exceptions | Protocol Errors | Command Errors | When Error Surfaces |
|------|-------------------------|-----------------|----------------|---------------------|
| **Ignore (default)** | Neither stored nor thrown; raised on `OnEventHandlerErrorOccurred`, including exceptions from asynchronously run handlers when those tasks are not capture-session-owned | Discarded and logged | Always throws immediately | Never |
| **Collect** | Stored in list, including exceptions from asynchronously run handlers when those tasks are not capture-session-owned | Stored in list | Always throws immediately | When driver stopped |
| **Terminate** | Throws on next command, including exceptions from asynchronously run handlers when those tasks are not capture-session-owned | Throws on next command | Always throws immediately | Synchronization point (next command); `WebDriverBiDiException` for one error, `AggregateException` for several |

When async handler tasks are explicitly owned via a capture session, their exceptions are owned by the caller instead of being routed through the transport behavior above.

### Threading Model and Error Propagation

Understanding the threading model is crucial for error handling:

[!code-csharp[Threading Model](../../code/error-handling/ErrorHandlingSamples.cs#ThreadingModel)]

### Connection-Level Error Monitoring

For real-time error visibility without affecting behavior, use connection events:

[!code-csharp[Connection-Level Error Monitoring](../../code/error-handling/ErrorHandlingSamples.cs#Connection-LevelErrorMonitoring)]

### Complete Error Handling Pattern

Combine all approaches for comprehensive error management. See the [Collect Mode](#collect-mode) and [Complete Event Handler Pattern](#complete-event-handler-pattern) sections for the key patterns.

### Best Practices

1. **Use Terminate mode during development**: Surfaces handler bugs and protocol issues as exceptions instead of leaving them to diagnostic events nothing may be watching
2. **Handle errors inside event handlers**: Use try-catch within handlers when possible
3. **Use Collect mode for diagnostics**: Helpful for troubleshooting event handler issues
4. **Monitor connection events**: Use `driver.OnConnectionLost` to learn when the connection ends, and `OnConnectionError` for real-time error visibility
5. **Remember the threading model**: Event handlers run on separate threads
6. **Check for errors at logical points**: With Collect mode, inspect errors after operations
7. **Don't lean on Ignore mode to hide errors**: The Ignore default is appropriate for production only when your handlers do their own error handling (see the mode table below); it is not a substitute for explicit error handling

## Script Execution Errors

### Handling JavaScript Exceptions

JavaScript errors are returned as `EvaluateResultException` rather than thrown:

[!code-csharp[Handling JavaScript Exceptions](../../code/script/ScriptSamples.cs#HandlingJavaScriptExceptions)]

### Safe Script Execution Pattern

[!code-csharp[TryEvaluateAsync](../../code/script/ScriptSamples.cs#TryEvaluateAsync)]

[!code-csharp[TryEvaluateAsync Usage](../../code/script/ScriptSamples.cs#TryEvaluateAsyncUsage)]

## Connection Errors

### Handling Disconnections

[!code-csharp[ResilientDriver Class](../../code/error-handling/ErrorHandlingSamples.cs#ResilientDriverClass)]

[!code-csharp[ResilientDriver Usage](../../code/error-handling/ErrorHandlingSamples.cs#ResilientDriverUsage)]

## Timeout Handling

For per-command timeouts, **prefer the built-in `timeoutOverride` parameter** over custom patterns (e.g., `Task.WhenAny` with `Task.Delay`). Use custom patterns only when you need different semantics than the built-in timeout.

### Preferred Approach: Use the Built-in Timeout Override

The simplest and recommended way to set a per-command timeout is the `timeoutOverride` parameter on module methods. Every module command accepts this as the second parameter:

[!code-csharp[Preferred Approach](../../code/error-handling/TimeoutSamples.cs#PreferredApproach)]

You can also use `ExecuteCommandAsync` when working at the driver level:

[!code-csharp[ExecuteCommandAsync](../../code/error-handling/TimeoutSamples.cs#ExecuteCommandAsync)]

### When to Use Custom Timeout Patterns

Use a custom pattern (e.g., `Task.WhenAny` with `Task.Delay`) only when you need different semantics than the built-in timeout—for example, returning `null` instead of throwing, or implementing custom retry logic:

[!code-csharp[NavigateWithTimeoutAsync](../../code/error-handling/TimeoutSamples.cs#NavigateWithTimeoutAsync)]

[!code-csharp[Usage](../../code/error-handling/TimeoutSamples.cs#Usage)]

**When to use each:**

| Need | Use |
|------|-----|
| Standard per-command timeout | `timeoutOverride` parameter on module methods |
| Return `null` on timeout instead of throwing | Custom wrapper that catches `WebDriverBiDiTimeoutException` |
| Different timeout per retry attempt | Custom retry loop with `timeoutOverride` |

## Element Not Found Handling

### Safe Element Location

[!code-csharp[FindElementSafelyAsync](../../code/error-handling/ErrorHandlingSamples.cs#FindElementSafelyAsync)]

[!code-csharp[FindElementSafelyAsync Usage](../../code/error-handling/ErrorHandlingSamples.cs#FindElementSafelyAsyncUsage)]

### Wait for Element Pattern

[!code-csharp[WaitForElementAsync](../../code/error-handling/ErrorHandlingSamples.cs#WaitForElementAsync)]

## Event Handler Errors

### Observable Event Handler Options

Event handlers can be configured with `ObservableEventHandlerOptions` to control execution behavior:

[!code-csharp[Observable Event Handler Options](../../code/error-handling/ErrorHandlingSamples.cs#ObservableEventHandlerOptions)]

<!-- inline-csharp: the library's own enum declaration, quoted for reference -->
```csharp
public enum ObservableEventHandlerOptions
{
    RunHandlerSynchronously = 0,  // Synchronous execution (default)
    RunHandlerAsynchronously = 1   // Asynchronous execution
}
```

### Synchronous vs. Asynchronous Handlers

By default (`RunHandlerSynchronously`), event handlers run synchronously on the transport thread, which blocks message processing:

[!code-csharp[Synchronous vs Asynchronous Handlers](../../code/error-handling/ErrorHandlingSamples.cs#SynchronousvsAsynchronousHandlers)]

**When to Use Asynchronous Handlers:**
- Handler performs I/O operations (file, network, database)
- Handler does CPU-intensive work
- Handler calls async APIs
- You want to avoid blocking message processing
- **Recommended for most scenarios where handler does more than trivial work**

### Exception Handling in Event Handlers

Event handler exceptions are subject to the `TransportErrorBehavior` setting. That includes an `OperationCanceledException` that ends a handler, such as the timeout of an `HttpClient` request. Unhandled exceptions depend on the mode (Terminate/Collect/Ignore). Handle exceptions within the handler for best results:

[!code-csharp[Exception Handling in Event Handlers](../../code/error-handling/ErrorHandlingSamples.cs#ExceptionHandlinginEventHandlers)]

### Handler Execution Behavior

[!code-csharp[Handler Execution Behavior](../../code/error-handling/ErrorHandlingSamples.cs#HandlerExecutionBehavior)]

### Multiple Handlers for Same Event

When multiple handlers are registered, they all execute in sequence. With synchronous handlers, Handler 1 executes completely, then Handler 2. With asynchronous handlers, both start and run concurrently:

[!code-csharp[Multiple Handlers Sync](../../code/error-handling/ErrorHandlingSamples.cs#MultipleHandlersSync)]

[!code-csharp[Multiple Handlers Async](../../code/error-handling/ErrorHandlingSamples.cs#MultipleHandlersAsync)]

### Complete Event Handler Pattern

[!code-csharp[Complete Event Handler Pattern](../../code/error-handling/ErrorHandlingSamples.cs#CompleteEventHandlerPattern)]

### Handler Options Decision Guide

| Handler Does | Use Option | Why |
|--------------|------------|-----|
| Quick in-memory work (<10ms) | RunHandlerSynchronously (default) | Minimal overhead, acceptable blocking |
| File I/O | RunHandlerAsynchronously | Don't block transport on disk operations |
| Network requests | RunHandlerAsynchronously | Don't block transport on network |
| Database queries | RunHandlerAsynchronously | Don't block transport on DB operations |
| CPU-intensive work | RunHandlerAsynchronously, with the work in `Task.Run` or an `Action<T>` handler | An `async` handler runs on the transport thread until its first incomplete `await`, so the option alone does not move the work |
| Logging to console | RunHandlerSynchronously | Quick operation, synchronous is fine |
| Updating counters/state | RunHandlerSynchronously | Quick operation, synchronous is fine |

### Best Practices for Event Handlers

1. **Use async handlers for I/O**: Prevent blocking the transport thread
2. **Handle exceptions internally**: Use try-catch within handlers when possible
3. **Keep handlers fast**: Even async handlers should complete quickly
4. **Don't perform long operations**: Offload heavy work to background services
5. **Test handler error paths**: Verify your error handling works correctly
6. **Monitor handler performance**: Track execution time to identify bottlenecks

## Validation and Defensive Programming

### Parameter Validation

[!code-csharp[Parameter Validation - SafeNavigateAsync](../../code/error-handling/ErrorHandlingSamples.cs#ParameterValidation-SafeNavigateAsync)]

### Context Validation

[!code-csharp[Context Validation - IsContextValidAsync](../../code/error-handling/ErrorHandlingSamples.cs#ContextValidation-IsContextValidAsync)]

[!code-csharp[IsContextValidAsync Usage](../../code/error-handling/ErrorHandlingSamples.cs#IsContextValidAsyncUsage)]

## Logging and Diagnostics

### Comprehensive Logging

[!code-csharp[Comprehensive Logging - ExecuteWithLoggingAsync](../../code/error-handling/ErrorHandlingSamples.cs#ComprehensiveLogging-ExecuteWithLoggingAsync)]

### Error Context Capture

[!code-csharp[ErrorContext Class](../../code/error-handling/ErrorHandlingSamples.cs#ErrorContextClass)]

[!code-csharp[ErrorContext Usage](../../code/error-handling/ErrorHandlingSamples.cs#ErrorContextUsage)]

## Recovery Strategies

### Graceful Degradation

[!code-csharp[Graceful Degradation - GetPageTitleAsync](../../code/error-handling/ErrorHandlingSamples.cs#GracefulDegradation-GetPageTitleAsync)]

### Circuit Breaker Pattern

[!code-csharp[CircuitBreaker Class](../../code/error-handling/ErrorHandlingSamples.cs#CircuitBreakerClass)]

[!code-csharp[CircuitBreaker Usage](../../code/error-handling/ErrorHandlingSamples.cs#CircuitBreakerUsage)]

## Testing Error Scenarios

### Simulating Errors

[!code-csharp[Test Navigation Timeout Pattern](../../code/error-handling/ErrorHandlingSamples.cs#TestNavigationTimeoutPattern)]

[!code-csharp[Test Invalid Context Pattern](../../code/error-handling/ErrorHandlingSamples.cs#TestInvalidContextPattern)]

## Best Practices

1. **Always handle WebDriverBiDiException**: Protocol errors should be caught and handled
2. **Check script result types**: Don't assume success, check for exceptions
3. **Validate inputs**: Check parameters before sending commands
4. **Log errors comprehensively**: Include context for debugging
5. **Implement retries**: Handle transient failures with retry logic
6. **Use timeouts**: Always specify appropriate timeouts
7. **Clean up resources**: Use try-finally or using statements
8. **Test error paths**: Write tests for failure scenarios
9. **Provide fallbacks**: Implement graceful degradation where possible
10. **Monitor health**: Track error rates and patterns

## Common Pitfalls

### Don't Swallow Exceptions

[!code-csharp[Don't Swallow Exceptions](../../code/error-handling/ErrorHandlingSamples.cs#DontSwallowExceptions)]

### Don't Use Generic Catch

[!code-csharp[Don't Use Generic Catch](../../code/error-handling/ErrorHandlingSamples.cs#DontUseGenericCatch)]

## Troubleshooting and FAQ

### Common Error Messages

| Error Message | Likely Cause | What to Do |
|---------------|--------------|------------|
| "Transport must be connected to a remote end to execute commands" | Commands sent before `StartAsync` or after disconnect | Ensure `StartAsync` has completed before sending commands. Check `IsStarted` before operations. |
| "no such frame" / "no such window" | Browsing context was closed or no longer exists | Verify the context ID is still valid. Use `GetTreeAsync` to refresh context list. |
| "Timed out executing command" | Command exceeded the timeout | Increase `timeoutOverride` for the command, or construct the driver with a larger `DefaultCommandTimeout` (it is set via the `BiDiDriver` constructor). |
| "Cannot register a type info resolver after the transport is connected" | `RegisterTypeInfoResolver` called after `StartAsync` | Register type resolvers before calling `StartAsync`. |
| "This observable event only allows N observer(s)" | Too many observers added to an event with `MaxObserverCount` | Remove observers with `Unobserve()` or `Dispose()` before adding new ones. |
| "This observable event only allows 1 observer" on `OnDataReceived` | `OnDataReceived` transfers ownership of a pooled buffer, so it admits only the `Transport` | Do not observe `OnDataReceived`. To inspect traffic, set `LogLevel` to `Trace` and observe `OnLogMessage`. See [Connection Management](connection-management.md). |
| "The provided connection already has a listener for its OnDataReceived event" | A `Transport` was constructed over a connection whose `OnDataReceived` was already observed | Remove the observer; the `Transport` requires exclusive use of that event. |

### Connection Diagnostics

When the connection fails or behaves unexpectedly:

1. **Verify the WebSocket URL**: Ensure the URL is a WebDriver BiDi endpoint — the `webSocketUrl` from a driver session (e.g., `ws://localhost:9515/session/...`) or Firefox's `/session` — not Chrome's CDP `/devtools/browser/...` URL, which accepts the connection but fails every command.
2. **Check browser is running**: The remote end must be listening before you connect.
3. **Use connection events**: Subscribe to `connection.OnConnectionError` and `connection.OnLogMessage` for real-time diagnostics, and to `driver.OnConnectionLost` to learn when the browser has closed the connection.
4. **Inspect `UnhandledErrors`**: `Transport.UnhandledErrors` is `protected`, so it is readable only from within your own `Transport` subclass (see [Custom Modules — Pending commands and unhandled errors](custom-modules.md#pending-commands-and-unhandled-errors) for its members); from application code, observe collected errors through the `AggregateException` thrown by `StopAsync()` (when using `TransportErrorBehavior.Collect`).

### Interpreting TransportErrorBehavior

| Mode | When to Use | Trade-off |
|------|-------------|-----------|
| **Ignore** (default) | Protocol evolution, backward compatibility, event handlers that should not stop automation | Errors may go unnoticed. Use for production when you handle errors in handlers. |
| **Collect** | Diagnostics, gathering all errors for post-mortem analysis | Errors surface only when you stop the driver. Operation continues despite errors. |
| **Terminate** | Development, strict protocol conformance, fail-fast behavior | First error stops the driver on the next command. Best for catching issues early. |

### Event Handlers Not Firing

If events are not received:

1. **Add observer before subscribing**: Call `AddObserver` before `Session.SubscribeAsync`.
2. **Subscribe to the event**: Adding an observer alone is not enough—you must call `Session.SubscribeAsync` with the event names.
3. **Use correct event names**: Prefer `driver.Log.OnEntryAdded.EventName` over string literals to avoid typos.
4. **Check context filtering**: If you passed `BrowsingContextIds` or `UserContextIds` to `SubscribeCommandParameters`, events are limited to those contexts.

### See Also

- [API Design Guide](api-design.md): Timeout and cancellation patterns
- [Architecture](../architecture.md): Transport, connection lifecycle, error configuration
- [Common Pitfalls](../common-pitfalls.md): Event subscription, blocking handlers, registration timing

## Next Steps

- [Performance Considerations](performance.md): Optimize your automation
- [Core Concepts](../core-concepts.md): Understanding the fundamentals
- [Architecture](../architecture.md): System design and patterns

