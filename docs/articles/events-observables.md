# Events and Observables

WebDriver BiDi is an event-driven protocol. This guide explains how to work with events and the observable pattern in WebDriverBiDi.NET.

## Overview

Browser events allow you to react to things happening in the browser in real-time:

- Navigation events (page loads, redirects)
- Network events (requests, responses)
- Console log messages
- Browsing context creation/destruction
- And more...

## The Two-Step Subscription Process

Receiving an event takes two steps:

1. **Add an observer or data collector** to handle or accumulate the event
2. **Subscribe to the event** through the Session module

After that, events are delivered as they occur; wait for them with the capture API or a data collector if your code needs to synchronize on them.

**Important**: The two steps are separate by design to prevent race conditions. Adding an observer or data collector registers your handler locally; subscribing tells the browser to send events. The recommended order is to add observers/collectors first (step 1), then subscribe (step 2).

### Complete Example

[!code-csharp[Complete Example](../code/events-observables/EventObserverSamples.cs#CompleteExample)]

## Observable Events

Each event is exposed as an `ObservableEvent<TEventArgs>` property on the relevant module.

### Available Events by Module

#### BrowsingContext Module

[!code-csharp[BrowsingContext Events](../code/events-observables/EventObserverSamples.cs#BrowsingContextEvents)]

<!-- inline-csharp: a list of event member names, not statements -->
```csharp
driver.BrowsingContext.OnLoad                    // Page load complete
driver.BrowsingContext.OnDomContentLoaded        // DOM ready
driver.BrowsingContext.OnNavigationStarted       // Navigation begins
driver.BrowsingContext.OnNavigationCommitted     // Navigation committed
driver.BrowsingContext.OnNavigationAborted       // Navigation cancelled
driver.BrowsingContext.OnNavigationFailed        // Navigation error
driver.BrowsingContext.OnFragmentNavigated       // Hash navigation
driver.BrowsingContext.OnHistoryUpdated          // History entry updated
driver.BrowsingContext.OnDownloadWillBegin       // Download about to begin
driver.BrowsingContext.OnDownloadEnd             // Download completed
driver.BrowsingContext.OnContextCreated          // New tab/window/iframe
driver.BrowsingContext.OnContextDestroyed        // Tab/window closed
driver.BrowsingContext.OnUserPromptOpened        // Alert/confirm/prompt
driver.BrowsingContext.OnUserPromptClosed        // Dialog closed
```

#### Network Module

[!code-csharp[Network Events](../code/events-observables/EventObserverSamples.cs#NetworkEvents)]

<!-- inline-csharp: a list of event member names, not statements -->
```csharp
driver.Network.OnBeforeRequestSent     // Request about to be sent
driver.Network.OnResponseStarted       // Response headers received
driver.Network.OnResponseCompleted     // Response fully received
driver.Network.OnFetchError            // Network error occurred
driver.Network.OnAuthRequired          // Authentication needed
```

#### Log Module

[!code-csharp[Log Events](../code/events-observables/EventObserverSamples.cs#LogEvents)]

<!-- inline-csharp: a list of event member names, not statements -->
```csharp
driver.Log.OnEntryAdded               // Console log message
```

#### Script Module

[!code-csharp[Script Events](../code/events-observables/EventObserverSamples.cs#ScriptEvents)]

<!-- inline-csharp: a list of event member names, not statements -->
```csharp
driver.Script.OnMessage               // Message from preload script
driver.Script.OnRealmCreated          // New execution realm
driver.Script.OnRealmDestroyed        // Realm destroyed
```

#### Input Module

[!code-csharp[Input Events](../code/events-observables/EventObserverSamples.cs#InputEvents)]

<!-- inline-csharp: a list of event member names, not statements -->
```csharp
driver.Input.OnFileDialogOpened       // File selection dialog opened
```

#### Speculation Module

[!code-csharp[Speculation Events](../code/events-observables/EventObserverSamples.cs#SpeculationEvents)]

<!-- inline-csharp: a list of event member names, not statements -->
```csharp
driver.Speculation.OnPrefetchStatusUpdated   // Prefetch status of a resource updated
```

#### Bluetooth Module

[!code-csharp[Bluetooth Events](../code/events-observables/EventObserverSamples.cs#BluetoothEvents)]

<!-- inline-csharp: a list of event member names, not statements -->
```csharp
driver.Bluetooth.OnCharacteristicEventGenerated   // GATT characteristic event generated
driver.Bluetooth.OnDescriptorEventGenerated       // GATT descriptor event generated
driver.Bluetooth.OnGattConnectionAttempted        // GATT connection attempted
driver.Bluetooth.OnRequestDevicePromptUpdated     // Device request prompt updated
```

#### Modules Without Observable Events

The remaining modules define commands only, and expose no observable events: `Browser`,
`DigitalCredentials`, `Emulation`, `Permissions`, `Session`, `Storage`, `UserAgentClientHints`,
and `WebExtension`. Together with the seven modules listed above, this accounts for all 29
observable events in the library.

### Driver-Level Observable Events

In addition to the module events above, `BiDiDriver` exposes seven observable events that reflect the
library's own communication layer. These events do **not** correspond to WebDriver BiDi protocol events
and do **not** require a `session.SubscribeAsync` call — they fire whenever the transport or driver
itself raises the underlying condition.

[!code-csharp[Driver-Level Events Listing](../code/events-observables/EventObserverSamples.cs#DriverLevelEventsListing)]

These events are also available through the `IBiDiDriverEvents` interface, which means they can be
observed on any object that implements the interface.

#### OnEventReceived

Fires once for every protocol event message that the transport delivers to the driver, **after** the
event has been dispatched to the relevant module observers. The two stages are independent: a fault in a
module observer does not suppress this event, and faults from both stages are surfaced together, each
governed by `EventHandlerExceptionBehavior` exactly as it would be in isolation. This is useful for
protocol-level logging, auditing, or routing custom module events.

[!code-csharp[OnEventReceived](../code/events-observables/EventObserverSamples.cs#OnEventReceived)]

The `EventName` property contains the full protocol event name (e.g., `"log.entryAdded"`). `EventData`
contains the deserialized event payload, whose concrete type depends on the event (for example,
`log.entryAdded` carries an `EntryAddedEventArgs`). Only events whose name has been registered with the driver — the
built-in module events, plus any custom events registered via `RegisterEvent` or `RegisterEventPrefix` before `StartAsync` — reach
this observable. An event message the driver does not recognize is never delivered here; it is routed to
[`OnUnknownMessageReceived`](#onunknownmessagereceived) and counted under `UnknownMessageBehavior`.

#### OnUnexpectedErrorReceived

Fires when the browser sends an error response that does not correspond to any pending command — for
example, a spontaneous error message. This is distinct from command errors, which are surfaced as
exceptions from `ExecuteCommandAsync`.

[!code-csharp[OnUnexpectedErrorReceived](../code/events-observables/EventObserverSamples.cs#OnUnexpectedErrorReceived)]

The `ErrorData` property is an `ErrorResult` containing `ErrorCode`, `ErrorMessage`, and an optional
`StackTrace`. Whether this event causes the driver to throw depends on `UnexpectedErrorBehavior`
(default: `TransportErrorBehavior.Ignore`, which logs the error on `OnLogMessage` at `Warn`).

#### OnUnknownMessageReceived

Fires when the transport receives a message it does not recognize: one that is not valid JSON, or one that
is neither a response to a command the driver sent, an error response, nor a registered event. The raw
message text is available in `Message`.

[!code-csharp[OnUnknownMessageReceived](../code/events-observables/EventObserverSamples.cs#OnUnknownMessageReceived)]

Whether this event causes the driver to throw depends on `UnknownMessageBehavior` (default:
`TransportErrorBehavior.Ignore`, which logs the error on `OnLogMessage` at `Warn`).

#### OnEventHandlerErrorOccurred

Fires when an exception is thrown inside any observer registered on any `ObservableEvent<T>` in the
driver — including module-level events. This is a cross-cutting diagnostic hook; it fires in addition to
(not instead of) the normal error-behavior flow controlled by `EventHandlerExceptionBehavior`. Under
`TransportErrorBehavior.Ignore`, the default, the exception is also logged on `OnLogMessage` at `Warn`.

This event is delivered in the background, in order with the messages of `OnLogMessage`; see
[Delivery of Diagnostic Events](#delivery-of-diagnostic-events). A handler of either event that throws is reported to
the other handlers, but not to itself. If one of those handlers throws in turn, that second exception is neither
raised nor logged, so failing handlers cannot set each other off; `EventHandlerExceptionBehavior` still applies to it.

[!code-csharp[OnEventHandlerErrorOccurred](../code/events-observables/EventObserverSamples.cs#OnEventHandlerErrorOccurred)]

The `ErrorInfo` property is an `EventObserverErrorInfo` record with the following fields:

| Property | Description |
|---|---|
| `ObservableEventName` | The name of the event the faulted observer was added to (e.g., `"log.entryAdded"`, `"driver.unknownMessageReceived"`); for an observer of `OnEventReceived`, the name of the protocol event it was notified of |
| `ObserverId` | The `Id` of the observer that faulted, as returned by `AddObserver` |
| `ObserverDescription` | The `Description` of the observer that faulted |
| `Exception` | The exception thrown by the observer; each failing observer is reported separately |
| `IsAsynchronousHandler` | `true` if the observer was registered with `RunHandlerAsynchronously` |
| `FaultOccurredAfterHandlerReturned` | `true` for async handlers, whose failure always surfaces after their `Task` was returned |

#### OnLogMessage

Fires when the library itself emits a diagnostic log message. These are library-internal messages (e.g.,
"Opening WebSocket connection to ws://...", "WebSocket connection closed"), not browser console messages. Use this event to route
library diagnostics to your own logging infrastructure.

[!code-csharp[OnLogMessage](../code/events-observables/EventObserverSamples.cs#OnLogMessage)]

`Level` is a `WebDriverBiDiLogLevel` value (`Trace`, `Debug`, `Info`, `Warn`, `Error`, `Fatal`). Only
messages at or above `BiDiDriver.TransportConfiguration.LogLevel` are raised; it defaults to `Info`, so `Debug` (a message
per command and per event received) and `Trace` (every message exchanged with the remote end) must be opted into. The enum's
`Off` member is never the level of a raised message: it exists to be assigned to `LogLevel`, where
it suppresses everything.
`ComponentName` identifies the part of the library that emitted the message: `"BiDiDriver"`, `"Transport"` or
`"Connection"`, the `LoggerComponentName` constant of the emitting type. `Timestamp` is set to
`DateTime.UtcNow` at the time the message was created.

> **Note:** For browser console log messages, use `driver.Log.OnEntryAdded` (a module-level event that
> requires `session.SubscribeAsync`). `OnLogMessage` is for library diagnostics only.

#### Delivery of Diagnostic Events

`OnLogMessage` and `OnEventHandlerErrorOccurred` are delivered differently from every other event. Their occurrences
wait in a queue, and are delivered in the background, one at a time and in the order they were raised:

- **Nothing waits for their handlers.** Sending a command, receiving a message and stopping all go on while a handler runs, so
  a message can reach your handler after the operation that logged it has finished. `Timestamp` says when it was logged.
- **A handler can send commands and wait for their results,** without `RunHandlerAsynchronously`. Choose which messages
  it does so for: each command logs messages of its own, so a handler that sends one for every message never finishes.
- **A synchronously run handler holds up later occurrences** of both events, which wait in memory with no limit on their
  number. Keep such a handler quick, especially at the `Trace` level.
- **`StopAsync()` and `DisposeAsync()` wait for what is in the queue,** for at most one more
  `TransportConfiguration.ShutdownTimeout`. What is left then is still delivered, but nothing waits for it. A synchronously run handler
  that waits for its own driver to stop is therefore held until that limit.

#### OnTransportDisconnected

Fires once when the session is over, however it ended. `Reason` is a `TransportDisconnectReason`: `Stopped`, `Disposed`,
`ConnectionLost`, or `Terminated` when a command found an error under `TransportErrorBehavior.Terminate`.

[!code-csharp[OnTransportDisconnected](../code/events-observables/EventObserverSamples.cs#OnTransportDisconnected)]

The event is raised after the messages already received have been processed, or given up after `Transport.ShutdownTimeout`.
By then `IsStarted` is `false`, and every command has ended. Nothing waits for its observers: one can stop or dispose the driver
without `ObservableEventHandlerOptions.RunHandlerAsynchronously`, and may still be running when `StopAsync` returns. If one throws,
its exception is logged, whatever `EventHandlerExceptionBehavior` says. The event is not raised for a `StartAsync` that failed.

#### OnConnectionLost

Fires when an established connection ends without the driver being stopped: the browser closed it, as it
does when it exits, or the connection failed. Without it, a browser that quits is noticed only when the next
command fails.

[!code-csharp[OnConnectionLost](../code/events-observables/EventObserverSamples.cs#OnConnectionLost)]

The event is raised after `OnTransportDisconnected`, and the same is true of its observers. It does not wait for the
observers of `OnTransportDisconnected` to finish. Commands with no reply have failed with
`WebDriverBiDiConnectionException`. A driver serves one session, so to go on, create a new one. The
`Exception` property is a `WebDriverBiDiConnectionException` whose message says whether the remote end closed
the connection or the connection failed; for a failure, its `InnerException` is the connection's error.
`StopAsync` does not raise it, and neither does a connection lost while `StartAsync` is still connecting,
which fails `StartAsync` instead. See [Recovering From a Remote Disconnect](advanced/connection-management.md#recovering-from-a-remote-disconnect)
for reconnecting afterwards.

### Event Names

Each observable event has an `EventName` property with the protocol event name:

[!code-csharp[Event Names](../code/events-observables/EventObserverSamples.cs#EventNames)]

### Counting Observers

`ObservableEvent<T>.CurrentObserverCount` reports how many observers are currently attached. It is most
useful when deciding whether a `Session.UnsubscribeAsync` is safe — an event with observers still attached
should stay subscribed — and when asserting in tests that an observer was disposed. A data collector counts
as one observer.

## Collecting Event Data

`EventDataCollector<T>` is an alternative to observers for scenarios where you want to accumulate event data and examine it at a convenient point, rather than reacting to each event as it arrives. It is created from any `ObservableEvent<T>` via `AddDataCollector()` and counts as one observer.

### When to Use a Data Collector

Use a data collector instead of an observer when:

- You want to **inspect results after an operation** rather than reacting event-by-event
- You are writing **test assertions** against events that occurred during a step
- You need a **per-step snapshot**: drain before an action, do the action, drain again — the second drain holds the events that arrived in between
- You don't need to run code on every individual event — just need the list when you're done

Use an observer when you need to **react immediately** to each event (e.g., intercept a network request, log to a stream, abort on an error condition).

### Basic Usage

[!code-csharp[Basic Data Collector](../code/events-observables/EventObserverSamples.cs#BasicDataCollector)]

### Drain and Reset Pattern

`GetCollectedEventData()` drains the internal queue and returns the events that have arrived so far as a read-only list. An event that arrives during the call may be in that list or in the next one, but never in both:

[!code-csharp[Data Collector Drain Pattern](../code/events-observables/EventObserverSamples.cs#DataCollectorDrainPattern)]

A drain separates events by when they arrived, not by the step that caused them, so a late event from one step can appear in the drain for the next. To attribute events exactly, compare an ID they carry, such as `BrowsingContextId` when each page loads in its own browsing context.

### Filtering Collected Events

Pass a predicate to `AddDataCollector` to discard events at collection time rather than filtering the
drained list after the fact. Only events for which the predicate returns `true` are enqueued; all others
are silently dropped and never appear in `GetCollectedEventData()`.

[!code-csharp[Data Collector Filtering](../code/events-observables/EventObserverSamples.cs#DataCollectorFiltering)]

Filtering at the collector level keeps the queue small and eliminates the need for a post-drain `Where`
call on the result. If no filter is provided the collector behaves as before, accumulating every event.

### Cleanup

`EventDataCollector<T>` implements `IDisposable` and `IAsyncDisposable`. Use `await using` to ensure the collector is automatically removed from the event when the scope exits:

[!code-csharp[Data Collector Cleanup](../code/events-observables/EventObserverSamples.cs#DataCollectorCleanup)]

Always dispose the collector when you no longer need it. A collector that is never disposed continues to receive and queue events, which is a memory leak.

### Streaming Events

`EventDataCollector<T>` also exposes an `Events` property of type `IAsyncEnumerable<T>`. This lets you consume events one at a time via `await foreach` rather than draining the buffer in a single call:

[!code-csharp[Data Collector Streaming](../code/events-observables/EventObserverSamples.cs#DataCollectorStreaming)]

Use `break` to exit the loop early when a condition is met:

[!code-csharp[Data Collector Streaming With Break](../code/events-observables/EventObserverSamples.cs#DataCollectorStreamingWithBreak)]

A few things to be aware of when using `Events`:

- **`Events` and `GetCollectedEventData()` share the same buffer.** Consuming an item via one removes it from the other. Use one reading approach at a time per collector.
- **The sequence ends when the collector is disposed, or when the session is over.** An active `await foreach` drains any remaining buffered items and then exits cleanly. See [When the Session Ends](#when-the-session-ends).
- **The filter predicate applies to the stream.** Events that do not satisfy the predicate are never buffered, so they never appear in `Events` either.
- **`await foreach` blocks the current async method** while waiting for the next event. If you need to both stream events and do other work concurrently, drive the `await foreach` from a separate `Task`.

### Data Collector vs Observer

[!code-csharp[Data Collector vs Observer](../code/events-observables/EventObserverSamples.cs#DataCollectorVsObserver)]

| | Observer | Data Collector |
|---|---|---|
| **Runs code on each event** | Yes — your handler runs immediately | No — events are queued |
| **Access event data later** | Only if you capture it yourself | Yes — `GetCollectedEventData()` |
| **Per-step isolation** | Manual (clear a list yourself) | Built-in (each drain is independent) |
| **Built-in filtering** | Manual (if-check inside handler) | Yes — predicate passed to `AddDataCollector` |
| **Thread safety** | Handler options control execution | Channel-based; always safe |
| **Cleanup** | `Unobserve()` / `using` / `DisposeAsync()` | `using` / `await using` / `DisposeAsync()` |

## IObservable&lt;T&gt; Support

Any `ObservableEvent<T>` can be adapted to `IObservable<T>` via the `ToObservable()` extension method. This enables integration with [Reactive Extensions (Rx)](https://github.com/dotnet/reactive) operators and any code that consumes the standard BCL `IObservable<T>`/`IObserver<T>` interfaces.

### Basic Usage

[!code-csharp[ToObservable Basic](../code/events-observables/EventObserverSamples.cs#ToObservableBasic)]

The BCL `IObservable<T>.Subscribe` method requires an `IObserver<T>` implementation. If you add the `System.Reactive` NuGet package, convenient lambda overloads and the full suite of Rx operators (`.Where`, `.Take`, `.Buffer`, `.Throttle`, etc.) become available:

[!code-csharp[ToObservable With Rx](../code/events-observables/EventObserverSamples.cs#ToObservableWithRx)]

### How It Works

Each call to `Subscribe` creates an independent `EventDataCollector<T>` on the source event. A background task drains that collector's channel and calls `observer.OnNext` for each item. When you dispose the handle returned by `Subscribe`, the collector is removed from the event, the channel completes, and `observer.OnCompleted` is called once the drain loop exits.

The handle is an `ObservableEventSubscription<T>` (the BCL `Subscribe` signature types it as `IDisposable`, so cast it to reach the extra member). Its `CompletionTask` completes once delivery has ended — after `OnCompleted` has returned following disposal or the end of the session, or after `OnError` has returned when `OnNext` threw — so you can await it after disposing to be certain the observer will receive no further calls before tearing down anything the observer uses:

[!code-csharp[ToObservable CompletionTask](../code/events-observables/EventObserverSamples.cs#ToObservableCompletionTask)]

### Contract Notes

The adapter partially satisfies the Rx push-stream contract. Be aware of these differences from a fully conformant `IObservable<T>`:

- **`OnCompleted` is triggered by disposing the handle or by the end of the session.** The browser sends no signal that an event will not occur again, so nothing else ends the sequence. See [When the Session Ends](#when-the-session-ends).
- **`OnError` is called only if `OnNext` throws.** The subscription has ended by then. Exceptions thrown by other observers on the same `ObservableEvent<T>` do not flow through `OnError`.
- **An exception from `OnError` or `OnCompleted` is reported** as the failure of an event handler is: on `OnEventHandlerErrorOccurred`, and as `EventHandlerExceptionBehavior` says.
- **Each `Subscribe` call counts as one observer** against `ObservableEvent<T>.MaxObserverCount`.
- **`OnNext` is called on a background thread.** If your observer implementation is not thread-safe, synchronize access to shared state.

## Adding Observers

Observers are functions that get called when an event occurs.

### Simple Observer

[!code-csharp[Simple Observer](../code/events-observables/EventObserverSamples.cs#SimpleObserver)]

### Observer with Type Inference

[!code-csharp[Observer with Type Inference](../code/events-observables/EventObserverSamples.cs#ObserverwithTypeInference)]

### Async Observer

For long-running or async operations in handlers:

[!code-csharp[Async Observer](../code/events-observables/EventObserverSamples.cs#AsyncObserver)]

### EventObserver Cleanup Pattern

`AddObserver` returns an `EventObserver<T>` that you should store when you need to:

- **Remove the observer** when it is no longer needed (`Unobserve()`)
- **Use the capture API** for synchronization (`StartCapturingTasks()`, `WaitForCapturedTasksAsync()`, `WaitForCapturedTasksCompleteAsync()`)
- **Dispose resources** when the observer goes out of scope

Always store the observer reference when you intend to remove it or use the capture API. Failing to remove observers when done can lead to memory leaks and handlers continuing to run after they are no longer needed.

#### Basic Cleanup with try/finally

[!code-csharp[Basic Cleanup try/finally](../code/events-observables/EventObserverSamples.cs#BasicCleanuptry-finally)]

#### Using Statement for Automatic Cleanup

`EventObserver<T>` implements `IDisposable`, so you can use `using` for automatic cleanup:

[!code-csharp[Using Statement Cleanup](../code/events-observables/EventObserverSamples.cs#UsingStatementCleanup)]

#### Cleanup When Using the Capture API

When using the capture API, you must store the observer to call `StartCapturingTasks()`, `WaitForCapturedTasksAsync()`, or `WaitForCapturedTasksCompleteAsync()`. Clean up the observer when you are done:

[!code-csharp[Cleanup with Capture](../code/events-observables/EventObserverSamples.cs#CleanupwithCapture)]

#### Unobserve vs Dispose

`Unobserve()` removes the observer from the event. `Dispose()` (and `DisposeAsync()`) does the same and also releases internal resources. For most scenarios, either is sufficient. Use `Unobserve()` when you only need to stop receiving events; use `using` with `Dispose()` when you want automatic cleanup at scope exit.

## Subscribing to Events

Before events are sent by the browser, you must subscribe to them.

### Basic Subscription

Prefer the `EventName` property from observable events to avoid typos and stay in sync with the API:

[!code-csharp[Basic Subscription](../code/events-observables/SubscribeSamples.cs#BasicSubscription)]

### Single Event Subscription

For a single event, use the constructor that accepts one event name:

[!code-csharp[Single Event Subscription](../code/events-observables/SubscribeSamples.cs#SingleEventSubscription)]

### Subscription Scope

You can limit subscriptions to specific contexts:

[!code-csharp[Subscription with Context](../code/events-observables/SubscribeSamples.cs#SubscriptionwithContext)]

### Unsubscribing

[!code-csharp[Unsubscribe by ID](../code/events-observables/SubscribeSamples.cs#UnsubscribebyID)]

[!code-csharp[Unsubscribe by Event Names](../code/events-observables/SubscribeSamples.cs#UnsubscribebyEventNames)]

Unsubscribing by event name cancels only global subscriptions. Cancel a subscription limited to browsing contexts or user contexts by its ID; the browser rejects an event name that has no global subscription with an `invalid argument` error.

## Event Synchronization

The `EventObserver<T>` class provides a capture API for synchronizing with events.

### Waiting for a Single Event

[!code-csharp[Wait for Single Event](../code/events-observables/EventSynchronizationSamples.cs#WaitforSingleEvent)]

### Waiting for Multiple Events

[!code-csharp[Wait for Multiple Events](../code/events-observables/EventSynchronizationSamples.cs#WaitforMultipleEvents)]

### Restarting a Capture Session

[!code-csharp[Capture Session Restart](../code/events-observables/EventObserverSamples.cs#CaptureSessionRestart)]

### Capture API Thread Safety

Capture API methods are thread-safe. Concurrent calls to `WaitForCapturedTasksAsync` and
`WaitForCapturedTasksCompleteAsync` take turns — each caller gets a contiguous, non-interleaved slice of captured tasks.
`StartCapturingTasks`, `StopCapturingTasks`, and the observer's notification path are all safe to call from
any thread.

`GetCapturedTasks()` never waits. While another call is waiting for tasks, it returns none, because the tasks that
arrive belong to that call.

Every call of the handler that begins during the capture is captured, whether it succeeds or fails, and however the
handler is run. The task of a synchronously-run handler is captured once it has completed.

Only one capture session may be active at a time. Calling `StartCapturingTasks` when a session is already
active throws `WebDriverBiDiException`. `EventObserver<T>.IsCapturing` reports whether a session is open, so
helper code that may be called with or without one can check rather than catch.

Disposing the observer ends any active capture session. A `WaitForCapturedTasksAsync` or
`WaitForCapturedTasksCompleteAsync` call that is still waiting when the observer is disposed completes with
`ObjectDisposedException` rather than waiting out its timeout, and any capture method called after disposal
throws `ObjectDisposedException`. `Unobserve()`, `StopCapturingTasks()` and repeated disposal remain safe no-ops.

### When the Session Ends

Once the session is over, however it ended, the browser can send no more events. Whatever waits for one then stops waiting:

- `await foreach` over a collector's `Events` gives out what is stored, and ends.
- An `IObservable<T>` subscription delivers what is stored, and calls `OnCompleted`.
- `WaitForCapturedTasksAsync` returns the tasks it has, and `WaitForCapturedTasksCompleteAsync` returns `false` if too few
  arrived, as both do when their time is up. If all the tasks arrived, it still waits for their handlers.

A wait that begins after the end behaves in the same way, so none of them can hang. What was collected or captured before
the end can still be read, until you dispose the collector or the observer.

`OnTransportDisconnected` and `OnConnectionLost` are raised when the session is over, and waits for them end after that.
`OnLogMessage` and `OnEventHandlerErrorOccurred` can occur even later, so waits for them go on until their timeout, or until
you dispose the collector, subscription or observer.

## Async Event Handlers

When event handlers perform async operations or I/O, you must use asynchronous handler execution to avoid blocking the transport thread.

### Observable Event Handler Options

The `ObservableEventHandlerOptions` enum controls how event handlers execute:

<!-- inline-csharp: the library's own enum declaration, quoted for reference -->
```csharp
public enum ObservableEventHandlerOptions
{
    RunHandlerSynchronously = 0,  // Synchronous execution (default)
    RunHandlerAsynchronously = 1   // Asynchronous execution
}
```

### Synchronous Handlers (Default)

By default, event handlers run synchronously on the transport thread:

[!code-csharp[Synchronous Handlers](../code/events-observables/EventObserverSamples.cs#SynchronousHandlers)]

**Use When:**
- Handler completes quickly (<10ms)
- Performing simple, in-memory operations (counters, collections)
- No I/O operations
- Order of execution matters

### The Blocking Problem

[!code-csharp[Blocking Problem](../code/events-observables/EventObserverSamples.cs#BlockingProblem)]

### Asynchronous Handlers

Use `RunHandlerAsynchronously` for I/O operations or long-running work:

[!code-csharp[Asynchronous Handlers](../code/events-observables/EventObserverSamples.cs#AsynchronousHandlers)]

**Use When:**
- Handler performs I/O (file, network, database)
- Handler does CPU-intensive work
- You need to call driver commands from the handler
- Handler might take more than a few milliseconds

**What the option does — and does not — do:**

`RunHandlerAsynchronously` changes what the dispatcher does with the `Task` your handler *returns*: it stops awaiting it. It does not change where the handler *starts*. Every handler is invoked on the thread that is dispatching the event (the transport's message-processing thread), so:

- In an `async` lambda, everything up to the first `await` that does not complete synchronously still runs on the dispatching thread. Put the `await` before the heavy work (an `await Task.Yield();` as the first statement is the simplest way to guarantee it).
- A non-`async` `Task`-returning handler that does its work synchronously and then returns a completed task — `e => { DoSlowThing(); return Task.CompletedTask; }` — is **not** offloaded at all. The option cannot help it; make the handler `async` (and `await` first) or wrap the work in `Task.Run`.
- Handlers added with the `Action<T>` overload are the exception: with the option set, the whole action is queued to the thread pool, so none of it runs on the dispatching thread.

> **Warning:** With this option, one call to a handler does not wait for the previous one, so calls can overlap and finish out of order. Guard whatever they share: write to a file under a lock or from a single writer, create a `DbContext` for each call, and use a concurrent collection or a lock for a list. Otherwise entries are lost.

The BIDI007 and BIDI023 analyzers report handlers where the option is present but cannot help. That means every blocking operation or module command in a non-`async` `Task`-returning handler, and those an `async` one can reach before it has awaited anything (an `await` inside a branch that may be skipped does not count for the code after it). Their code fix converts a non-`async` lambda into an `async` one that awaits `Task.Yield()` first, and inserts `await Task.Yield();` at the top of an `async` lambda. BIDI023 does not report handlers of `OnLogMessage` and `OnEventHandlerErrorOccurred`, which [can wait for commands](#delivery-of-diagnostic-events).

### Practical Examples

#### Quick Operations (Synchronous)

[!code-csharp[Quick Operations](../code/events-observables/EventObserverSamples.cs#QuickOperations)]

#### I/O Operations (Asynchronous)

[!code-csharp[I/O Operations](../code/events-observables/EventObserverSamples.cs#IOOperations)]

### Synchronizing with Async Handlers

When handlers are async, you need to synchronize if you want to ensure they complete before continuing.

#### Using WaitForCapturedTasksCompleteAsync (Recommended)

The simplest way is to use the built-in helper method:

[!code-csharp[WaitForCapturedTasksCompleteAsync](../code/events-observables/EventObserverSamples.cs#WaitForCapturedTasksAsync)]

This method waits, in order, for:
1. The requested number of events to arrive (the capture phase)
2. All of the captured handler tasks to complete (the completion phase)

**Note**: The single `timeout` argument is a budget for *both* phases: whatever time remains after the
events arrive is the time allowed for the handlers to finish. A `false` return therefore means either that
fewer than the requested number of events arrived, or that all events arrived but one or more handlers had
not finished before the budget was exhausted, or that `StopCapturingTasks` ended the capture, or the [driver's session ended](#when-the-session-ends), while the method was waiting; if you need to tell these apart, use
`WaitForCapturedTasksAsync` and await the returned tasks with your own timeout handling. Pass
`Timeout.InfiniteTimeSpan` to wait indefinitely for both phases.

**Important**: When you use `WaitForCapturedTasksCompleteAsync()`, exceptions from the captured handler tasks are propagated through this method. An exception it throws is considered owned by the caller and is not surfaced again through transport-level `EventHandlerExceptionBehavior`. When more than one handler fails, the method throws the first failure, in the order the events arrived, whether an exception or a cancellation, and reports the others through `EventHandlerExceptionBehavior`; use `WaitForCapturedTasksAsync()` to receive them all.

Ownership passes to you only with tasks you receive. A captured task that never reaches you is handed back, and its failure is reported through `EventHandlerExceptionBehavior` as if no capture session existed. That covers every way a task can miss you: a wait that returns no tasks (`WaitForCapturedTasksCompleteAsync` returning `false`, whether too few events arrived or the handlers did not finish in time, or either method ending because it was cancelled or the observer was disposed), failures other than the one `WaitForCapturedTasksCompleteAsync` throws, and tasks still in the buffer when you call `StopCapturingTasks()` or dispose the observer. A later wait never counts a task that an earlier one took.

#### Manual Synchronization (For Fine-Grained Control)

For scenarios where you need to inspect or manipulate tasks before waiting:

[!code-csharp[Manual Synchronization](../code/events-observables/EventObserverSamples.cs#ManualSynchronization)]

When using `WaitForCapturedTasksAsync()` followed by `Task.WhenAll()`, you take ownership of those tasks and their exceptions. This lets you inspect or await handler failures directly without having those same failures also re-surfaced through the transport's event handler error behavior.

### Waiting for Async Handlers to Complete

For long-running async handlers, use `WaitForCapturedTasksCompleteAsync` or `WaitForCapturedTasksAsync` with `Task.WhenAll`:

[!code-csharp[Wait For Async Handlers](../code/events-observables/EventObserverSamples.cs#WaitForAsyncHandlers)]

**Why This Matters:**

Without synchronization, your main code might exit before async handlers complete:

[!code-csharp[Without Synchronization Problem](../code/events-observables/EventObserverSamples.cs#WithoutSynchronizationProblem)]

### Calling Commands in Event Handlers

Calling commands within event handlers **requires** async mode:

[!code-csharp[Calling Commands in Handlers](../code/events-observables/EventObserverSamples.cs#CallingCommandsinHandlers)]

## Event Filtering

You can filter events in your observer:

[!code-csharp[Event Filtering](../code/events-observables/EventObserverSamples.cs#EventFiltering)]

## Multiple Observers

You can add multiple observers for the same event:

[!code-csharp[Multiple Observers](../code/events-observables/EventObserverSamples.cs#MultipleObservers)]

## Common Patterns

### Pattern 1: Wait for Page Load

[!code-csharp[Pattern 1: Wait for Page Load](../code/events-observables/EventObserverSamples.cs#Pattern1-WaitforPageLoad)]

### Pattern 2: Collect Network Responses

With a data collector, response accumulation requires no manual list or lock:

[!code-csharp[Pattern 2: Collect Network Responses](../code/events-observables/EventObserverSamples.cs#Pattern2-CollectNetworkResponsesWithCollector)]

The original observer-based approach (manually appending to a `List<T>` in a handler) still works but requires you to manage the list and its thread safety yourself. The data collector is the simpler choice when immediate per-event reaction is not required.

### Pattern 3: Wait for Specific Condition

[!code-csharp[Pattern 3: Wait for Specific Condition](../code/events-observables/EventObserverSamples.cs#Pattern3-WaitforSpecificCondition)]

### Pattern 4: Temporary Observer

[!code-csharp[Pattern 4: Temporary Observer](../code/events-observables/EventObserverSamples.cs#Pattern4-TemporaryObserver)]

## Event Args Properties

Each event type has specific properties:

### NavigationEventArgs

[!code-csharp[NavigationEventArgs](../code/events-observables/EventObserverSamples.cs#NavigationEventArgs)]

### EntryAddedEventArgs

[!code-csharp[EntryAddedEventArgs](../code/events-observables/EventObserverSamples.cs#EntryAddedEventArgs)]

### BeforeRequestSentEventArgs

[!code-csharp[BeforeRequestSentEventArgs](../code/events-observables/EventObserverSamples.cs#BeforeRequestSentEventArgs)]

### ResponseCompletedEventArgs

[!code-csharp[ResponseCompletedEventArgs](../code/events-observables/EventObserverSamples.cs#ResponseCompletedEventArgs)]

### BrowsingContext Navigation and Download Events

The BrowsingContext module provides additional events for navigation lifecycle, history, and downloads:

[!code-csharp[BrowsingContext Navigation and Download Events](../code/events-observables/EventObserverSamples.cs#BrowsingContextNavigationAndDownloadEvents)]

## Best Practices

### 1. Add Observers Before Subscribing

The recommended order is to add observers first, then subscribe through the Session module:

[!code-csharp[Add Observers Before Subscribing](../code/events-observables/EventObserverSamples.cs#AddObserversBeforeSubscribing)]

**Why Add Observers First?**

Adding observers before subscribing ensures your handlers are ready before the browser starts sending events. In the other order, events that arrive before the observer is added are missed, and analyzer rule [BIDI044](advanced/analyzers.md#available-analyzers) warns about it. The order matters most when:
- Setting up multiple observers
- The browser might send events immediately after subscription
- You want predictable initialization order

The two-step design (add observer + subscribe) is intentional to prevent race conditions where events arrive before handlers are registered.

### 2. Remove Observers When Done

[!code-csharp[Remove Observers When Done](../code/events-observables/EventObserverSamples.cs#RemoveObserversWhenDone)]

### 3. Use Async Mode for Long Operations

[!code-csharp[Use Async Mode for Long Operations](../code/events-observables/EventObserverSamples.cs#UseAsyncModeforLongOperations)]

### 4. Handle Exceptions in Observers

[!code-csharp[Handle Exceptions in Observers](../code/events-observables/EventObserverSamples.cs#HandleExceptionsinObservers)]

## Next Steps

- [Common Pitfalls](common-pitfalls.md): Avoid common mistakes with event handling
- [Module Guides](modules/browser.md): Learn what events each module provides
- [Network Interception Example](examples/network-interception.md): Practical event usage
- [Preload Scripts Example](examples/preload-scripts.md): Using script.message events

## Summary

- Events require two steps: add an observer or data collector locally, then subscribe through the Session module
- Recommended order: add observers/collectors first, then subscribe (ensures handlers are ready before events arrive)
- Use **observers** (`AddObserver`) to react to each event immediately as it occurs
- Use **data collectors** (`AddDataCollector`) to accumulate events and inspect them on demand — `GetCollectedEventData()` returns the events that have arrived so far and removes them from the buffer; use `Events` (`IAsyncEnumerable<T>`) to stream items one at a time via `await foreach`; pass an optional filter predicate to `AddDataCollector` to discard unwanted events at collection time
- Store the observer returned by `AddObserver` when you need to remove it or use the capture API
- Use `await using` on `EventDataCollector<T>` for automatic cleanup; never leave a collector attached after you no longer need it
- Use `ToObservable()` to adapt any `ObservableEvent<T>` to `IObservable<T>` — each `Subscribe` call is independent and counts as one observer; dispose the returned handle to stop delivery and trigger `OnCompleted`, and await its `CompletionTask` when you need to know delivery has ended
- Use try/finally or `using` to ensure observers are removed when done (prevents memory leaks)
- Use `StartCapturingTasks()`/`WaitForCapturedTasksAsync()` to synchronize with events — when `WaitForCapturedTasksAsync` returns a full batch it automatically ends the capture session; an explicit `StopCapturingTasks()` call is a no-op and safe to include for clarity
- Use `WaitForCapturedTasksCompleteAsync()` to wait for async handlers to complete — it also ends the capture session when the requested number of tasks is collected
- Use `RunHandlerAsynchronously` option for long-running operations or I/O
- Multiple observers and data collectors can observe the same event simultaneously

