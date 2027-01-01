# Common Pitfalls

This guide covers frequently encountered issues and misunderstandings when working with WebDriverBiDi.NET. Understanding these pitfalls will help you avoid common mistakes and build more robust automation.

## Event Handler Execution

### Pitfall: Blocking the Transport Thread with Synchronous Handlers

**The Problem:**

By default, event handlers run **synchronously on the transport thread**, which blocks all message processing until the handler completes. This can cause serious performance issues.

[!code-csharp[Blocking Handler](../code/common-pitfalls/CommonPitfallsSamples.cs#BlockingHandler)]

**Why This Happens:**

WebDriverBiDi.NET processes all incoming messages from the browser on a single reader task, which runs on the thread pool. When your handler blocks it, nothing else can be processed.

**The Solution:**

Use `ObservableEventHandlerOptions.RunHandlerAsynchronously` for any handler that:
- Performs I/O operations (file, network, database)
- Does CPU-intensive work
- Calls other async APIs
- Takes more than a few milliseconds

[!code-csharp[Non-Blocking Handler](../code/common-pitfalls/CommonPitfallsSamples.cs#Non-BlockingHandler)]

**One Caveat:** the option detaches the `Task` the handler *returns*; it does not move where the handler *starts*. The handler is still invoked on the transport thread, so in an `async` lambda the code before the first real `await` runs there, and a non-`async` handler that does its work and then returns `Task.CompletedTask` is not offloaded at all. Write the handler as `async` and `await` before the heavy work (an `await Task.Yield();` first statement guarantees it), or wrap the work in `Task.Run`. `Action<T>` handlers are queued to the thread pool as a whole and need no such care. The BIDI007/BIDI023 analyzers flag handlers where the option cannot help, including blocking work or a module command an `async` handler can reach before it has awaited anything.

**When Synchronous is OK:**

Synchronous handlers are fine for quick operations:

[!code-csharp[Quick Synchronous Handler](../code/common-pitfalls/CommonPitfallsSamples.cs#QuickSynchronousHandler)]

**Key Takeaway:** If your handler does anything more than updating in-memory state or simple console output, use `RunHandlerAsynchronously`.

---

## Event Subscription

### Pitfall: Forgetting the Two-Step Subscription Process

**The Problem:**

Many developers expect that adding an observer is sufficient to receive events. It's not.

[!code-csharp[Incomplete Subscription](../code/common-pitfalls/CommonPitfallsSamples.cs#IncompleteSubscription)]

**Why This Design:**

The two-step process (add observer + subscribe) is **intentional** and prevents race conditions. It ensures:
1. Your handlers are in place before events start flowing
2. You have explicit control over which events are subscribed
3. You can scope subscriptions to specific browsing contexts

**The Solution:**

Always add observer first, then subscribe through the Session module:

[!code-csharp[Two-Step Subscription](../code/common-pitfalls/CommonPitfallsSamples.cs#Two-StepSubscription)]

**Best Practice - Subscribe Multiple Events at Once:**

[!code-csharp[Subscribe Multiple Events](../code/common-pitfalls/CommonPitfallsSamples.cs#SubscribeMultipleEvents)]

**Key Takeaway:** Adding an observer only registers your handler locally. You must explicitly subscribe through `Session.SubscribeAsync()` to tell the browser to send events. Subscribe after the observer is added, not before: the [BIDI044](advanced/analyzers.md#bidi044) analyzer reports a subscription written ahead of the first observer for its event.

---

## Module Registration Timing

### Pitfall: Registering Modules After StartAsync()

**The Problem:**

Attempting to register custom modules (`RegisterModule`), custom events (`RegisterEvent`,
`RegisterEventPrefix`), or JSON type info resolvers (`RegisterTypeInfoResolver`) after calling `StartAsync()` throws an
`InvalidOperationException`.

[!code-csharp[Wrong Registration Order](../code/common-pitfalls/CommonPitfallsSamples.cs#WrongRegistrationOrder)]

**Why This Restriction:**

This timing restriction ensures:
1. Every event the transport can receive has a registered deserializer before messages start flowing
2. No race conditions between module registration and event dispatch
3. Predictable initialization order
4. Thread-safe module setup

**What is *not* restricted:** adding observers with `AddObserver` (or data collectors with
`AddDataCollector`) is allowed at any time, before or after `StartAsync()`, and is thread-safe with
respect to event dispatch. The ordering that matters for observers is relative to
`Session.SubscribeAsync()`: add the observer first so that no events are missed once the browser
starts sending them (see [Event Subscription](#event-subscription)). Adding observers before
`StartAsync()` is simply the most convenient place to do it.

**The Solution:**

Register modules, custom events, and type resolvers BEFORE calling `StartAsync()`; add observers before
subscribing:

[!code-csharp[Correct Registration Order](../code/common-pitfalls/CommonPitfallsSamples.cs#CorrectRegistrationOrder)]

**Correct Initialization Order:**

```
1. Create BiDiDriver
2. Register custom modules (if needed)
3. Add event observers (recommended here, but permitted at any time)
4. Call StartAsync()
5. Subscribe to events via Session.SubscribeAsync()
6. Execute commands
```

**Key Takeaway:** Think of module, custom event, and type resolver registration as "configuration" that must happen before "connection" (StartAsync). Observers are not part of that restriction; just make sure they are in place before you subscribe.

---

## Null vs Empty Collections

### Pitfall: Not Knowing Which Shape an Optional List Has

**The Problem:**

Sent types — the `CommandParameters` classes and the objects nested inside them — expose optional lists in two shapes, and the way you add items differs:

- **Read-only, always initialized** — `List<string> BrowsingContextIds { get; }`, `UserContextIds`, `StartNodes`, `Arguments`, `UrlPatterns`, `PageRanges`, and every other optional list. Add items with a collection initializer or `.Add()`. An empty list means "not specified": the property is omitted from the payload, and an empty array is never sent (for lists the protocol requires to be non-empty, the browser would reject it; for the rest, omission and `[]` mean the same thing). The one exception is `Data` on the Bluetooth `SimulateCharacteristicResponseCommandParameters` and `SimulateDescriptorResponseCommandParameters`: a successful read needs data, so a zero-length value cannot be sent.
- **Nullable and settable** — `Headers` and `Cookies` on `ContinueRequestCommandParameters`, `ContinueResponseCommandParameters` and `ProvideResponseCommandParameters`, plus `Brands` and `FullVersionList` on `ClientHintsMetadata`. Here the protocol gives a present-but-empty array its own meaning — `[]` replaces the headers or cookies with none, or overrides the browser's own client hint with an empty value, while omission keeps the originals — so `null` omits the property and an empty list sends `[]`. Cookies are headers, though, so sending `Headers` without `Cookies` replaces the original cookies too.

[!code-csharp[Nullable Collection Example](../code/common-pitfalls/CommonPitfallsSamples.cs#NullableCollectionExample)]

**Example Protocol Difference:**

[!code-csharp[Null vs Empty vs Items](../code/common-pitfalls/CommonPitfallsSamples.cs#NullvsEmptyvsItems)]

**The Solution:**

Read-only lists need no initialization. For nullable lists, initialize before adding items (analyzer BIDI017 flags a missing `??=`), or assign the whole list:

[!code-csharp[Handle Nullable Collections](../code/common-pitfalls/CommonPitfallsSamples.cs#HandleNullableCollections)]

**Key Takeaway:** Optional lists are read-only and omitted while empty. The six network `Headers`/`Cookies` lists and the `Brands` and `FullVersionList` lists of `ClientHintsMetadata` are the exceptions, nullable so that "omit" (`null`) and "send `[]`" (empty list) stay distinguishable where the protocol tells them apart.

---

## Command Timeouts

### Pitfall: Not Understanding the Default Timeout

**The Problem:**

Developers are sometimes surprised that the default command timeout is **60 seconds**. That is `BiDiDriver.DefaultCommandWaitTimeout`, which a driver uses when it is constructed without a timeout.

[!code-csharp[Default Timeout](../code/common-pitfalls/CommonPitfallsSamples.cs#DefaultTimeout)]

**Why 60 Seconds:**

The high default timeout is **intentional** because:
1. Browser automation can involve genuinely slow operations
2. Page loads can take a long time (slow networks, heavy pages)
3. Script execution might be CPU-intensive
4. Network requests in tests might be slow
5. Better to have a long default than frequent timeouts

**The Solution:**

Set appropriate timeouts for your use case. **Prefer the `timeoutOverride` parameter on module methods** (e.g., `NavigateAsync(parameters, TimeSpan.FromSeconds(60))`) over `ExecuteCommandAsync` when you need per-command overrides:

[!code-csharp[Configure Timeouts](../code/common-pitfalls/CommonPitfallsSamples.cs#ConfigureTimeouts)]

**Key Takeaway:** The 60-second default is intentionally set to accommodate slow operations. Choose a timeout that matches your typical use case, and use the `timeoutOverride` parameter on module methods when only specific commands need a different timeout.

---

## Event Handler Synchronization

### Pitfall: Not Waiting for Async Handlers to Complete

**The Problem:**

When using `RunHandlerAsynchronously`, the handler runs on a background task. Your main code might continue before the handler finishes.

[!code-csharp[Async Handler Problem](../code/common-pitfalls/CommonPitfallsSamples.cs#AsyncHandlerProblem)]

**Why This Happens:**

- `NavigateAsync()` completes when the browser responds to the command
- Async event handlers run independently on background tasks
- There's no automatic synchronization between command completion and handler completion

**The Solution - Option 1: Use WaitForCapturedTasksCompleteAsync (Recommended):**

[!code-csharp[Wait For Captured Tasks](../code/common-pitfalls/CommonPitfallsSamples.cs#WaitForCapturedTasks)]

**The Solution - Option 2: Manual Synchronization:**

[!code-csharp[Manual Synchronization](../code/common-pitfalls/CommonPitfallsSamples.cs#ManualSynchronization)]

**The Solution - Option 3: GetCapturedTasks for Custom Control:**

[!code-csharp[Get Captured Tasks](../code/common-pitfalls/CommonPitfallsSamples.cs#GetCapturedTasksExample)]

> **Note:** `GetCapturedTasks()` blocks the calling thread to acquire an internal reader lock. If a concurrent `WaitForCapturedTasksAsync()` call holds the lock, `GetCapturedTasks()` will block the calling thread until that wait completes, times out, or the observer is disposed. In environments with a single-threaded `SynchronizationContext` (such as WPF or legacy ASP.NET), that block ties up the only thread available to the context, so prefer `WaitForCapturedTasksAsync()` there.

**Key Takeaway:** With async handlers, use `WaitForCapturedTasksCompleteAsync()` or `WaitForCapturedTasksAsync()` with manual task management to ensure handlers complete before your code continues.

---

## Transport Error Behavior

### Pitfall: Not Understanding Default Error Handling

**The Problem:**

By default, transport-level errors (invalid protocol messages, event handler exceptions) are **ignored**. This can hide bugs in your event handlers.

[!code-csharp[Handler Exceptions Ignored](../code/common-pitfalls/CommonPitfallsSamples.cs#HandlerExceptionsIgnored)]

**Why Default is Ignore:**

The library defaults to `TransportErrorBehavior.Ignore` to prevent event handler exceptions from disrupting automation. However, this can mask bugs during development. Each ignored error is logged on the driver's `OnLogMessage` event at `Warn`, so observe that event even if you keep the default.

**The Solution - For Development: Use Terminate or Collect:**

[!code-csharp[Terminate Error Behavior](../code/common-pitfalls/CommonPitfallsSamples.cs#TerminateErrorBehavior)]

This also applies to exceptions from handlers using `ObservableEventHandlerOptions.RunHandlerAsynchronously` when those tasks are not captured by a capture session. If you instead capture handler tasks using `WaitForCapturedTasksAsync()` or `WaitForCapturedTasksCompleteAsync()`, those exceptions are owned by the returned tasks and should be observed there.

[!code-csharp[Collect Error Behavior](../code/common-pitfalls/CommonPitfallsSamples.cs#CollectErrorBehavior)]

> **Note:** With `Collect`, the errors are thrown only by `StopAsync()`. `DisposeAsync()` catches them, logs them at
> `Warn` level, and discards them—so `await using var driver = ...` on its own never surfaces collected errors. Call
> `StopAsync()` explicitly (as above) before disposal. The [BIDI043](advanced/analyzers.md#available-analyzers)
> analyzer warns when it sees a `Collect` behavior set in a method that disposes the driver without stopping it.

**The Solution - For Production: Handle Exceptions in Handlers:**

[!code-csharp[Handle Exceptions In Handlers](../code/common-pitfalls/CommonPitfallsSamples.cs#HandleExceptionsInHandlers)]

**Error Behavior Modes:**

| Mode | Behavior | Best For |
|------|----------|----------|
| **Ignore** (default) | Errors neither collected nor thrown; still reported through the diagnostic events (see [Ignore Mode](advanced/error-handling.md#ignore-mode-default)) | Production (with try-catch in handlers) |
| **Collect** | Errors stored in list; thrown by `StopAsync()` only (discarded by `DisposeAsync()`) | Development, diagnostics |
| **Terminate** | Throws on next command | Development, fast failure |

**Key Takeaway:** Default error behavior is Ignore. During development, use Terminate or Collect mode to catch handler bugs. In production, handle exceptions within your handlers.

---

## Thread Safety

### Pitfall: Assuming All Operations Are Thread-Safe

**The Problem:**

While many operations in WebDriverBiDi.NET are thread-safe, not all concurrent scenarios are supported.

**What IS Thread-Safe:**

- `BiDiDriver.RegisterModule()`
- Command execution (`ExecuteCommandAsync`)
- Event observer notification
- Adding and removing observers (`AddObserver`, `RemoveObserver`, `Unobserve`) on the same event
- Transport message processing
- EventObserver capture API (`StartCapturingTasks`, `StopCapturingTasks`, `WaitForCapturedTasksAsync`,
`WaitForCapturedTasksCompleteAsync`, `GetCapturedTasks`) - individually thread-safe; only one
capture session per observer at a time; the channel queues captured tasks so that no events
are missed even if they arrive before the consumer is ready

**What to Be Careful With:**

- Modifying shared state from multiple event handlers
- Concurrent access to command parameter objects

**The Solution:**

[!code-csharp[Thread Safety Example](../code/common-pitfalls/CommonPitfallsSamples.cs#ThreadSafetyExample)]

**Key Takeaway:** Transport processing, command execution, and observer registration/removal are thread-safe. You can parallelize those operations, but still protect any shared mutable application state used by handlers. The [BIDI045](advanced/analyzers.md#bidi045) analyzer reports the commonest case: a `List<T>` or `Dictionary<TKey, TValue>` mutated by a handler registered with `RunHandlerAsynchronously`.

---

## Resource Cleanup

### Pitfall: Not Disposing Observers and Driver

**The Problem:**

Event observers and the driver hold resources that should be properly disposed.

[!code-csharp[Bad Cleanup](../code/common-pitfalls/CommonPitfallsSamples.cs#BadCleanup)]

**The Solution:**

Always clean up resources:

[!code-csharp[Good Cleanup](../code/common-pitfalls/CommonPitfallsSamples.cs#GoodCleanup)]

[!code-csharp[Better Cleanup](../code/common-pitfalls/CommonPitfallsSamples.cs#BetterCleanup)]

**Key Takeaway:** Use `try-finally` blocks or `using`/`await using` statements to ensure proper cleanup of observers and the driver.

---

## Summary Checklist

Before running your WebDriverBiDi.NET code, verify:

> **Tip:** Add the [WebDriverBiDi.Analyzers](advanced/analyzers.md) package to get compile-time diagnostics for many of these pitfalls.

- [ ] Event handlers use `RunHandlerAsynchronously` for I/O operations
- [ ] You've called both `AddObserver()` AND `Session.SubscribeAsync()`
- [ ] Modules, custom events, and type resolvers registered BEFORE `StartAsync()`; observers added BEFORE `Session.SubscribeAsync()`
- [ ] Nullable collections (`Headers`/`Cookies` on the network continue/provide commands, and the `ClientHintsMetadata` `Brands` and `FullVersionList` lists) checked for null before adding items; every other list populated with `.Add()` or a collection initializer
- [ ] Timeout configured appropriately for your use case
- [ ] Async handlers synchronized with capture API if needed
- [ ] Transport error behavior set for development/production
- [ ] Using correct WebSocket URL format (`ws://`)
- [ ] Thread safety considered for concurrent operations
- [ ] Resources properly cleaned up with try-finally or using statements

---

## See Also

- [Roslyn Analyzers](advanced/analyzers.md): Compile-time diagnostics for common pitfalls
- [Error Handling](advanced/error-handling.md): Troubleshooting, timeout patterns, TransportErrorBehavior
- [API Design Guide](advanced/api-design.md): Timeout and cancellation patterns

## Next Steps

- [Events and Observables](events-observables.md): Deep dive into event handling
- [Error Handling](advanced/error-handling.md): Comprehensive error management strategies
- [Core Concepts](core-concepts.md): Understanding the fundamentals
- [Architecture](architecture.md): System design and patterns
