# Connection Management

This guide provides an in-depth look at connection management in WebDriverBiDi.NET, covering connection lifecycle, diagnostics, error recovery, and advanced scenarios.

## Overview

WebDriverBiDi.NET uses an abstract `Connection` class as the foundation for browser communication. This abstraction allows the library to support multiple transport mechanisms while providing a consistent API.

**Important**: Most users will never need to create or manage connections directly. The `BiDiDriver` class handles connection management automatically. This document is for advanced users who need to understand the underlying architecture or implement custom transports.

## Architecture Layers

The library uses a three-layer architecture for browser communication:

1. **Connection** (Transport Layer): Manages the raw communication channel (WebSocket or Pipes)
2. **Transport** (Protocol Layer): Handles JSON serialization, command/response correlation, and event dispatching
3. **BiDiDriver** (API Layer): Provides the high-level WebDriver BiDi API

```
BiDiDriver (← Most users interact here)
    ↓
Transport (← Rarely customized)
    ↓
Connection (← Very rarely customized)
```

## Typical Usage (Recommended)

### Simple WebSocket Connection

Most users should use `BiDiDriver` directly without worrying about connections:

[!code-csharp[Simple WebSocket Connection](../../code/advanced/ConnectionManagementSamples.cs#SimpleWebSocketConnection)]

This is sufficient for 95% of use cases. The driver creates a WebSocket connection internally.

### Launching the Browser

The `WebDriverBiDi` package does not ship a browser launcher. Start the browser, or its driver executable, yourself and connect to the endpoint it reports (see [Browser Setup](../browser-setup.md)), or use the Dramaturge.Browsers package, which downloads and launches browsers and creates the transport for you.

## When You Might Need Connection Management

You only need to manage connections directly in these rare scenarios:

1. **Custom Transport Implementation**: Implementing a new transport mechanism (e.g., HTTP/2, gRPC)
2. **Connection Monitoring**: Deep diagnostics and monitoring of connection-level events
3. **Custom Timeout Configuration**: Fine-tuning connection-specific timeouts beyond driver defaults
4. **Connection Reuse**: Advanced connection pooling or sharing scenarios
5. **WebSocket Configuration**: Request headers, a proxy, a keep-alive interval, or certificate validation that the remote end requires (see [Configuring the Underlying WebSocket](#configuring-the-underlying-websocket))

**If none of these apply to you, use the simple patterns above and skip the rest of this document.**

## Connection Architecture (Advanced)

### The Connection Abstraction

For the rare cases where you need it, the `Connection` base class defines the transport contract. See the `Connection` class in the WebDriverBiDi.Protocol namespace for the full API.

### Available Implementations

**WebSocketConnection** (Primary)
- Uses `System.Net.WebSockets.ClientWebSocket`
- Requires WebSocket URL (`ws://` or `wss://`)
- Supported by all browsers with WebDriver BiDi
- Created automatically by `BiDiDriver` unless you specify a custom transport

**PipeConnection** (Specialized)
- Uses `System.IO.Pipes.AnonymousPipeServerStream`
- Requires browser process with `--remote-debugging-pipe` flag
- Currently limited to Chromium-based browsers
- Requires your own implementation of `IPipeServerProcessProvider` to manage the browser process

## Advanced Usage: Custom Connection Configuration

Only use this pattern if you need custom connection timeout configuration:

[!code-csharp[Custom Connection Configuration](../../code/advanced/ConnectionManagementSamples.cs#CustomConnectionConfiguration)]

**Note**: Most users should configure the driver timeout instead:

[!code-csharp[Driver timeout](../../code/advanced/ConnectionManagementSamples.cs#Drivertimeout)]

**Command timeouts vs. connection timeouts:** The settings above (StartupTimeout, DataTimeout, etc.) control connection-level behavior. For command execution timeouts (e.g., how long to wait for a navigation or script to complete), use the `timeoutOverride` parameter on module methods or `BiDiDriver`'s default command timeout. See [Error Handling - Timeout Handling](error-handling.md#timeout-handling).

## Connection Configuration

### Connection Timeout Settings

Connections have three timeout properties (default: 10 seconds each):

[!code-csharp[Timeout Settings](../../code/advanced/ConnectionManagementSamples.cs#TimeoutSettings)]

**StartupTimeout**: Connection establishment timeout. One budget covers every connect attempt and the pauses between them. WebSocket connections retry every 500ms until it is spent, so a host that never completes the handshake cannot hold `StartAsync` open past the timeout. When the budget is exhausted, `StartAsync` throws `WebDriverBiDiTimeoutException`, whose `InnerException` is the `WebSocketException` the last failed attempt raised, if any attempt failed.

**ShutdownTimeout**: Bounds each of the two parts of closing the connection, so that a stop takes at most twice this time. The first part closes by agreement with the remote end (e.g., the WebSocket close handshake), and lets a send in progress finish. The second cancels what is still running, and waits for the connection's receive loop to end. A wait that reaches its limit does not throw: it raises a `Warn` message on `OnLogMessage`, and the connection closes all the same. The same timeout bounds the wait for a start that was canceled, or that ran out of `StartupTimeout`, if the custom code that establishes the connection does not end promptly. Note that this is distinct from `Transport.ShutdownTimeout`, described below.

**DataTimeout**: How long a send waits for exclusive access to the connection while another send is in progress. It does not bound the send or the receive itself, so it is not a guard against a hung connection; a send that waits longer than this fails to acquire access and throws a `WebDriverBiDiTimeoutException` instead of queueing behind the send ahead of it. A zero value keeps its non-blocking meaning: access is taken only if it is free right now.

**Cancellation and sends:** A command's `CancellationToken` is honored while the send waits for exclusive access, and up to the moment the message begins to be written, but not after. Once writing has begun, the message is sent in full, and only stopping the connection interrupts it. Abandoning a message part-way would leave the connection unusable for every other command, not just the canceled one: a WebSocket is aborted when a send is canceled, and a pipe would be left out of step with its message framing. Canceling still returns control to the caller at once, while the message finishes sending in the background, and a response that arrives afterwards is discarded.

The command timeout works the same way. It covers sending the command as well as waiting for its response, so a command issued to a remote end that has stopped reading ends at its timeout. The unfinished send still occupies the connection, though, so later commands time out too until the remote end reads again. `StopAsync` and disposal end that state: they stop the connection first, which gives the send one `Connection.ShutdownTimeout` to finish and then interrupts it, and a command interrupted this way, or still waiting to be sent, fails with `WebDriverBiDiConnectionException`. These rules apply to commands executed through `BiDiDriver`. `Transport.SendCommandAsync`, called directly, returns only once the message is written or the connection is stopped.

Losing the connection interrupts a send in progress in the same way.

The base class cancels the token it passes to the `SendConnectionDataAsync` of a custom `Connection` when the connection is closed or lost. If the method ignores that token, the connection stops waiting for it after one more `ShutdownTimeout`, and the command fails all the same.

### Transport Shutdown Timeout

`ShutdownTimeout`, reached through `BiDiDriver.TransportConfiguration` (or on a `Transport` directly), is a separate, transport-level timeout (default: 10 seconds) that controls how long `Transport.DisconnectAsync` waits for its in-memory message-processing task to drain before proceeding. If the processing task does not finish within this window, `DisconnectAsync` logs a warning and proceeds, and any pending commands are canceled. Giving up on the wait does not stop the reader: messages already delivered to the queue go on being processed in the background, and their handlers go on running. What the timeout bounds is how long shutdown waits for them, not whether they run.

**Cancellation and shutdown:** The `CancellationToken` passed to `StartAsync` or `StopAsync` ends these waits early, those bounded by either `ShutdownTimeout`. A canceled `StartAsync` throws `OperationCanceledException` and leaves the driver stopped. A `StopAsync` canceled before it has begun to stop the driver leaves it started; canceled later, it still stops the driver, without waiting for the messages already received, and then throws. Errors collected during the session are kept, and a further `StopAsync` throws them.

**Delivery of log messages:** Once the session is over, `StopAsync` and `DisposeAsync` wait for the occurrences of `OnLogMessage` and `OnEventHandlerErrorOccurred` already raised to be delivered, for at most one more `ShutdownTimeout` between them. What is left then is still delivered in the background. See [Delivery of Diagnostic Events](../events-observables.md#delivery-of-diagnostic-events).

Most users never need to tune this. Consider adjusting it only in specialized scenarios:

- **Reduce** (e.g., to 1–2 seconds) for tests that want fail-fast behavior when a misbehaving handler would otherwise hold shutdown open.
- **Increase** when you expect legitimately long-running event handlers and want them to be given more time to finish during shutdown.

[!code-csharp[Transport Shutdown Timeout](../../code/advanced/ConnectionManagementSamples.cs#TransportShutdownTimeout)]

`Transport.ShutdownTimeout` governs the transport's own waits: the message-processing drain during `DisconnectAsync`, including one called after the connection has been lost and, during disposal, the wait for any connection operation in progress to finish before resources are released: a connect attempt, a disconnect, or the teardown after a connection loss. That last wait goes through the connection lock, so `ConnectionLockTimeout`, described below, bounds it as well; whichever elapses first ends it. Disposal then tears the session down without that operation, ending every pending command, even if the operation never finishes. A connect attempt still in progress when disposal begins fails with `ObjectDisposedException` rather than connecting the transport being disposed. It does not affect the underlying connection's close handshake, which is governed by `Connection.ShutdownTimeout`. Both timeouts may apply during `driver.StopAsync()`, at different stages of teardown.

An event handler that is still running while `StopAsync()` drains the queue may itself try to send a command. Such a command fails immediately with `WebDriverBiDiConnectionException` ("Transport must be connected to a remote end to execute commands") rather than waiting out the shutdown timeout, so a handler cannot deadlock shutdown by sending; it simply observes the exception. A command that such a handler was already waiting for is canceled as the stop begins, unless its reply has been received.

An event handler must not wait for the stop itself. `StopAsync()` and `DisposeAsync()` wait for the handlers of the messages already received, so a synchronously run handler that awaits either one is waiting for itself. The wait ends only when `Transport.ShutdownTimeout` elapses (10 seconds by default), with a `Warn` message on `OnLogMessage`. To stop the driver because of an event, have the handler signal the code that owns the driver, for example by completing a `TaskCompletionSource`, and stop it there. A handler can also start the stop without awaiting it, but then nothing observes the errors the stop throws. The same wait occurs if a synchronously run handler sends a command after an error was recorded under `TransportErrorBehavior.Terminate`, because that command ends the session before it throws.

### Transport Connection Lock Timeout

`ConnectionLockTimeout`, reached through `BiDiDriver.TransportConfiguration` (default: 60 seconds), bounds how long an operation waits for exclusive access to the connection while another operation holds it. `ConnectAsync`, `DisconnectAsync` and `SendCommandAsync` each take that access for the duration of their work, so one of them waits while another is in progress. Ordinary concurrent use never notices the bound: commands issued from several threads at once contend only for as long as a send takes.

The bound exists for one situation, which is otherwise unrecoverable. The transport calls the methods of its `Connection` while it holds the access, so a custom connection whose `StartConnectionAsync` or `SendConnectionDataAsync`, for example, waits for a command it sends through the driver asks for access its own caller holds, and the two would wait on each other indefinitely. Handlers of `OnLogMessage` and `OnEventHandlerErrorOccurred` cannot cause this: they run in the background, and no operation waits for them.

With the bound in place, the re-entrant operation fails with `WebDriverBiDiTimeoutException` naming the cause. A re-entrant command fails at its command timeout instead if that is no longer than this bound. What becomes of the operation it interrupted depends on what the connection does with that exception. This is a diagnosable failure rather than a hang, not a licence to re-enter: a custom connection must not use the driver or transport that is calling it.

[!code-csharp[Transport Connection Lock Timeout](../../code/advanced/ConnectionManagementSamples.cs#TransportConnectionLockTimeout)]

No throwing observer of any event fails the operation that raised the event. Its exception is reported, identifying the observer, and routed through [`EventHandlerExceptionBehavior`](error-handling.md#transport-error-behavior-configuration), whether the observer was added to an event of the driver, the transport or the connection. That holds for a connection used on its own, without a transport, too: having no error pipeline to route the failure to, it records it as the `EventHandlerError` EventSource event (see [Observability](observability.md)).

The default is deliberately longer than the longest legitimate hold, so that lowering it is a deliberate choice. A disconnect that exhausts every wait it is allowed holds the access for both parts of closing the connection (each bounded by `Connection.ShutdownTimeout`) and then for the message-queue drain (bounded by `Transport.ShutdownTimeout`), roughly 30 seconds at the default settings. Reduce it when you would rather find a re-entrant call quickly than wait a minute for it; set it to `Timeout.InfiniteTimeSpan` to restore an unbounded wait, and `TimeSpan.Zero` to never wait at all.

Handling a lost connection waits for the access as well, and it is the one waiter with no caller to report a failure to, because it runs on the connection's receive loop. A send in progress does not hold it up, because losing the connection interrupts the send. If that wait is abandoned all the same — for example, because `ConnectionLockTimeout` is shorter than an operation that holds the access — the loss is not applied to the session: the transport stays connected, its in-flight commands end at their own command timeouts rather than failing at once, and a `Warn` message naming the cause is raised on `OnLogMessage`. Call `StopAsync()` to tear the session down. Applying the loss without the access is the alternative, and a worse one: each step of that teardown is thread-safe on its own, but performing them outside the access could interleave with the operation that holds it.

### Canceled Command Tracking

`MaxTrackedCanceledCommands`, reached through `BiDiDriver.TransportConfiguration` (default: 1,024), sets how many of the most recent command cancellations the transport remembers. A command that times out or is canceled may still be answered by the browser; a response for a remembered command is discarded quietly, while a response for one that has been forgotten, because that many further commands were canceled after it, is treated as an unknown message or an unexpected error (see [Error Handling](error-handling.md#transport-error-behavior-configuration)). Raise it if a session cancels many commands whose responses may arrive long afterwards, particularly under `TransportErrorBehavior.Terminate`; `0` disables the tracking. Set it before `StartAsync`; a change made later has no effect on the session in progress.

### Buffer Size

Connection buffer size is fixed at 1 MB (2²⁰ bytes):

[!code-csharp[Buffer Size](../../code/advanced/ConnectionManagementSamples.cs#BufferSize)]

This is suitable for typical WebDriver BiDi messages. Larger payloads (screenshots, DOM snapshots) arrive as multiple WebSocket frames of a single message; the connection reassembles the frames and hands the complete message to the transport.

## Connection Diagnostics

Connections provide observable events for diagnostics. This is useful for monitoring and debugging.

### Log Level

`OnLogMessage` is filtered by a minimum level that defaults to `WebDriverBiDiLogLevel.Info`. The same
setting is exposed at all three layers — `BiDiDriver.TransportConfiguration.LogLevel`,
`Transport.LogLevel` and `Connection.LogLevel` — and they read and write one value, so setting it
anywhere sets it everywhere:

[!code-csharp[Set Log Level](../../code/advanced/ConnectionManagementSamples.cs#SetLogLevel)]

| Level | What it adds |
|-------|--------------|
| `Warn` and above | Errors discarded under `TransportErrorBehavior.Ignore`, shutdown timeouts, disposal problems, connection errors |
| `Info` (default) | Connection and transport lifecycle |
| `Debug` | A message per command sent, answered, or discarded as a late response, and one per event received, which dominates the volume on a subscribed session |
| `Trace` | Every message received from the remote end (`RECV <<<`), and every message about to be sent to it (`SEND >>>`). The latter is logged before the send, so it appears even if the send then fails or is canceled |
| `Off` | Nothing at all, including `Fatal` |

`Debug` and `Trace` are excluded by default because they are the voluminous ones, and because a `Trace`
traffic message is built by decoding the whole payload into a string. While `Trace` is disabled that
decode never happens, so the cost is paid only once you ask for it. If you need to know whether a level
is enabled before composing an expensive message of your own — in a custom `Connection` or `Transport`,
for instance — call `IsLogLevelEnabled`, which accounts for both the level and whether anything is
observing.

### Inspecting Protocol Traffic

To see the raw messages exchanged with the browser, set `LogLevel` to `Trace` and observe
`OnLogMessage`. Connections emit every message they send and receive at that level, prefixed
with `SEND >>>` or `RECV <<<`. The level must be raised explicitly: it defaults to `Info`, and a
traffic message is not composed at all — the payload is not even decoded from UTF-8 — while `Trace`
is disabled, so an observer alone will not show any traffic:

[!code-csharp[Protocol Traffic Logging](../../code/advanced/ConnectionManagementSamples.cs#ProtocolTrafficLogging)]

**Use cases:** Protocol debugging, traffic analysis, performance monitoring.

> [!IMPORTANT]
> Do not observe `OnDataReceived` for this purpose. That event hands over ownership of a
> pooled buffer rather than broadcasting a copy of the data, so it admits **one, and only one,
> observer** — the `Transport`, which claims it when constructed. A second observer would read
> a buffer the first one may already have released. The event enforces this: adding a second
> observer throws, and constructing a `Transport` over a connection that already has one throws
> `ArgumentException`. The [BIDI032](analyzers.md#bidi032) analyzer reports an observer added to a
> connection that the same method wraps in a `Transport`.

> [!NOTE]
> A received message is logged only when something is observing `OnDataReceived` to consume it.
> A `Connection` driven on its own, with no `Transport` wrapped around it, has no such observer:
> it discards each received message and returns the message's buffer to the pool without logging
> it, so only `SEND >>>` entries appear. Wrapping the connection in a `Transport` — the normal
> arrangement, and what `BiDiDriver` does for you — restores the `RECV <<<` entries.

### OnConnectionError Event

Monitors connection errors:

[!code-csharp[OnConnectionError Event](../../code/advanced/ConnectionManagementSamples.cs#OnConnectionErrorEvent)]

**Error scenarios:** Failures while receiving, such as a network failure or a connection the remote end drops without closing it. A normal close by the remote end raises `OnRemoteDisconnected` instead, and a failure or timeout while starting or sending is thrown to the caller.

### OnLogMessage Event

Internal connection logging, delivered in the background (see [Delivery of Diagnostic Events](../events-observables.md#delivery-of-diagnostic-events)):

[!code-csharp[OnLogMessage Event](../../code/advanced/ConnectionManagementSamples.cs#OnLogMessageEvent)]

**Levels:** `Info` (normal operations), `Warn` (non-critical issues), `Error` (connection errors); `Debug` and `Trace` carry per-message detail and are excluded by the default `LogLevel` of `Info`.

## Transport Diagnostics

In addition to the `Connection`-level observable events above, the transport exposes read-only diagnostic properties you can sample at any time. Reach them through `BiDiDriver.TransportDiagnostics`, which is an `ITransportDiagnostics` and needs no hand-built transport, so a driver created with `new BiDiDriver()` can be observed like any other. These are intended for operators and frameworks that want to understand lifecycle, backlog, and in-flight state without subscribing to an `EventSource`. All are safe to read concurrently with command send and response processing; none of them throws at any point of the lifecycle; and the returned values are snapshots that may be stale by the time the caller observes them.

### State

`TransportDiagnostics.State` reports where the transport is in its connection lifecycle as a `TransportState` value: `Disconnected` (the initial state, the state after a completed disconnect or the loss of an established connection, and the state a failed connection attempt rolls back to), `Connecting` (a connection attempt is in flight but not yet complete), or `Connected` (the transport can exchange messages with the remote end). `BiDiDriver.IsStarted` derives from it (it is `true` exactly when the state is `Connected`), and so does registration legality: `RegisterModule` and `RegisterEvent` are rejected once the transport has left `Disconnected`, and stay rejected after the session has ended, although the state is then `Disconnected` again. They are legal again only after a connection attempt that failed before the connection opened.

[!code-csharp[Transport State Diagnostic](../../code/advanced/ConnectionManagementSamples.cs#TransportStateDiagnostic)]

### IncomingQueueDepth

`TransportDiagnostics.IncomingQueueDepth` reports the number of raw messages received from the connection that are waiting to be processed by the transport's reader task. A persistently growing value indicates that event handlers are not keeping up with the incoming message rate; consider using `ObservableEventHandlerOptions.RunHandlerAsynchronously` for I/O-heavy handlers so that they do not block the reader.

Reading it before `ConnectAsync` has ever been called, or after `DisconnectAsync`, returns the depth of the remaining (possibly drained) queue rather than throwing.

A transport begins observing its connection as soon as it is constructed, so a connection that is already open when the transport adopts it can deliver messages before the first `ConnectAsync`. Those messages belong to no session the transport established, so replaying them into the session would deliver events and responses it never asked for. `ConnectAsync` therefore discards them, and logs a warning naming how many were discarded rather than dropping them silently; disposing a transport that never connected discards them the same way. A depth reported before the first `ConnectAsync` is the count of such messages, and it returns to zero once they are discarded.

[!code-csharp[Transport IncomingQueueDepth Diagnostic](../../code/advanced/ConnectionManagementSamples.cs#TransportIncomingQueueDepthDiagnostic)]

### PendingCommandCount

`TransportDiagnostics.PendingCommandCount` reports the number of commands that have been sent to the remote end and are still awaiting a response. A persistently high value suggests that the remote end is not responding promptly, or that a burst of commands is in flight without corresponding responses yet.

The pending-command collection is cleared during `DisconnectAsync`, so reads after a disconnect typically return zero. Like `IncomingQueueDepth`, this property may be safely read before `ConnectAsync` is called and after `DisconnectAsync`; it returns the current count rather than throwing.

[!code-csharp[Transport PendingCommandCount Diagnostic](../../code/advanced/ConnectionManagementSamples.cs#TransportPendingCommandCountDiagnostic)]

These properties pair well with the EventSource-based diagnostics described in [Observability](observability.md): the properties let you poll current state, while the `EventSource` stream gives you lifecycle events.

## WebSocket Connection Details

WebSocket connections are the standard transport mechanism.

### URL Requirements

Valid WebSocket URLs use `ws://` or `wss://` schemes. Any other connection string is rejected with
`ArgumentException` when `StartAsync` is called, and the [BIDI036](analyzers.md#bidi036) analyzer reports a
constant one passed to a driver that uses the default transport:

[!code-csharp[WebSocket URL Requirements](../../code/advanced/ConnectionManagementSamples.cs#WebSocketURLRequirements)]

### Automatic Retry

WebSocket connections retry during startup if the browser isn't ready:

[!code-csharp[Automatic Retry](../../code/advanced/ConnectionManagementSamples.cs#AutomaticRetry)]

This handles cases where the browser is still launching.

### Configuring the Underlying WebSocket

`WebSocketConnection` connects through a `System.Net.WebSockets.ClientWebSocket`, and some remote ends
need that socket configured first: a remote grid that authenticates the upgrade request with a header, a
network that routes traffic through a proxy, a `wss://` endpoint whose certificate the operating system
does not trust, or an intermediary that drops an idle connection unless keep-alive frames are sent. A
`ClientWebSocket` takes its options only before it connects, so the connection does not expose them as
properties. Derive from `WebSocketConnection` and override `CreateClientWebSocket` instead, calling the
base implementation to obtain the socket and configuring its `Options` before returning it:

[!code-csharp[Configuring the ClientWebSocket](../../code/advanced/ConnectionManagementSamples.cs#ConfiguringClientWebSocket)]

Hand the derived connection to a `Transport`, and the transport to the driver:

[!code-csharp[Using a Configured WebSocket Connection](../../code/advanced/ConnectionManagementSamples.cs#UsingConfiguredWebSocketConnection)]

The connection calls `CreateClientWebSocket` immediately before each attempt to connect, including each retry (see
[Automatic Retry](#automatic-retry)), because a socket whose connect did not succeed cannot be used again.
Two rules follow from that:

- **Return a new socket from every call.** The connection owns each socket it is given. It disposes a
  socket when it replaces it, and disposes the one it holds when the connection is disposed, so a socket
  kept and returned a second time would already be disposed.
- **Rely on your own state.** The method is never called while the connection is being constructed, so
  fields your constructor assigns and properties set in an object initializer are available to it. A value
  changed between attempts is picked up by the next attempt.

`Options.RemoteCertificateValidationCallback` replaces the operating system's certificate checks for the
connection. Validate what you expect, as the sample does by pinning one certificate's thumbprint, rather
than accepting every certificate, which would let any party on the network intercept the session.

### Connection State

Check if a connection is active:

[!code-csharp[Connection State](../../code/advanced/ConnectionManagementSamples.cs#ConnectionState)]

## Pipe Connection Details

Pipe connections are an advanced feature for specialized scenarios.

### When to Consider Pipes

Use pipes only when:
- Running extensive local test suites
- Absolute minimum latency is critical
- Using Chromium-based browsers exclusively

**For most users**: Use WebSocket connections. They're simpler, more flexible, and universally supported.

### Requirements

- Chromium-based browser (Chrome, Edge)
- Browser launched with `--remote-debugging-pipe` flag
- Process lifecycle management

### Using Pipes with a Custom Launcher

The sample below uses `MyChromiumPipeLauncher`, the launcher of your own sketched in [Browser Setup](../browser-setup.md#pipe-connection): it implements `IPipeServerProcessProvider` to launch the browser with `--remote-debugging-pipe`, and provides a `Transport` that installs a BiDi-over-CDP mapper:

[!code-csharp[Using Pipes with Launcher](../../code/advanced/ConnectionManagementSamples.cs#UsingPipeswithLauncher)]

### Protocol Details

Pipes use null-terminated JSON messages:
- Browser reads from file descriptor 3 (Unix) or pipe handle (Windows)
- Browser writes to file descriptor 4 (Unix) or pipe handle (Windows)
- Each message ends with `\0`

Because that terminator is the only frame boundary, a message and its terminator are written as one
operation. A send is never interrupted by canceling a command once it has begun (see
[Cancellation and sends](#connection-timeout-settings)), so canceling a command never leaves a partial message
in the pipe.

Stopping the connection does interrupt a send that is blocked, for example because the browser has stopped
reading. Part of a message may then be left in the pipe. This does no harm, because a pipe connection cannot be started
again: to connect again, launch a new browser with a new `PipeConnection`.

### Limitations

If the browser process exits, the connection is reported as lost, after the messages the browser had already sent
have been delivered. This is so even if another process your application started has inherited the pipe and still
holds it open, though it may then take a few seconds.

**Browser Support:** Only Chromium-based browsers support pipes.

**Deployment:** Browser and tests must be on the same machine. No remote debugging.

## Reconnection and Recovery

### One Session for Each Driver

A `BiDiDriver` serves one session, and so do its `Transport` and `Connection`. Once the session has ended, because you stopped the driver or because the connection was lost, `StartAsync` throws `WebDriverBiDiConnectionException`. This is the same for every kind of connection. To connect again, create a new driver:

[!code-csharp[Connect Again With a New Driver](../../code/advanced/ConnectionManagementSamples.cs#ConnectAgainWithNewDriver)]

Observers, data collectors, modules, custom events, type-info resolvers, settings and event subscriptions all belong to the old driver, so set the new one up in the same way. A method that creates, sets up and starts a driver, as in the sample, keeps the two alike. If you supply your own `Transport`, create a new one, over a new `Connection`, for each driver.

Over a WebSocket, the new driver can connect to the same running browser. A `PipeConnection` works only with the browser process it was created for, so launch a new browser with a new `PipeConnection`.

An attempt that fails before the connection opens, for example because the browser is not listening yet, does not use the driver up: call `StartAsync` again on the same driver.

### Recovering From a Remote Disconnect

When the browser closes the connection (or a read fails), the connection raises `OnRemoteDisconnected` (or `OnConnectionError`) and the transport immediately marks itself disconnected: every in-flight command fails with `WebDriverBiDiConnectionException`, except one whose reply was received before the loss, which completes with that reply; later commands throw the same exception without waiting, and `driver.IsStarted` becomes `false`. The driver then raises `OnConnectionLost` (the transport raises its own `OnConnectionLost` first), after the events received before the loss have been delivered, so an application learns of the loss without having to send a command; see [OnConnectionLost](../events-observables.md#onconnectionlost). The library does not reconnect automatically.

To recover, stop and dispose the old driver, then create and start a new one. Do this outside the observer of `OnConnectionLost`, or in one added with `ObservableEventHandlerOptions.RunHandlerAsynchronously`. `StopAsync()` waits (bounded by `Transport.ShutdownTimeout`) for the messages received before the loss to be processed, and then throws the `AggregateException` of any errors accumulated under `TransportErrorBehavior.Collect`. Called from a synchronously run observer that is handling one of those messages, or the loss itself, it waits for itself, until that timeout elapses.

If you use `Collect` mode, call `StopAsync()` rather than only disposing the driver: [`DisposeAsync()`](error-handling.md#collect-mode) logs the collected errors instead of throwing them.

[!code-csharp[Recover From Remote Disconnect](../../code/advanced/ConnectionManagementSamples.cs#RecoverFromRemoteDisconnect)]

### Losing the connection while connecting

A connection can also be lost during `StartAsync`, before the session is ever established. The connection's receive loop is already running by the time it reports that the connection is open, so a remote end that accepts the connection and then immediately closes it — a browser shutting down, an endpoint that rejects the session after the handshake, a Chromium process that exits just after inheriting the pipes — is reported while the transport is still connecting.

`StartAsync` fails in that case with `WebDriverBiDiConnectionException`, carrying whatever the connection reported as its inner exception, and `OnConnectionLost` is not raised. The connection had opened, so the driver cannot be started again: dispose it, and retry with a new one. This is deliberately a failure rather than a success followed by a disconnect, because a session that never started is not one a caller can use, and reporting it as started would leave `IsStarted` describing a connection that is already gone.

### Stopping while connecting

Calling `StopAsync` while `StartAsync` is still connecting ends the attempt: `StartAsync` throws `OperationCanceledException`, and `StopAsync` returns once the attempt has ended. Create a new driver to connect again. Disposing the driver ends the attempt in the same way.

## Error Handling

### Common Connection Errors

[!code-csharp[Connection Error Handling](../../code/advanced/ConnectionManagementSamples.cs#ConnectionErrorHandling)]

### Monitoring Connection Health

Monitor connection health with diagnostics:

[!code-csharp[Monitoring Connection Health](../../code/advanced/ConnectionManagementSamples.cs#MonitoringConnectionHealth)]

## Very Advanced: Custom Connection Implementations

**Warning**: This section is for extremely specialized scenarios. 99.9% of users will never need this.

You can create custom connection implementations for experimental transports.

`StartAsync`, `StopAsync`, `SendDataAsync` and `DisposeAsync` are implemented by `Connection` itself and cannot be
overridden: the sequence each performs is the same for every transport, and several of its steps are
required in a particular order, so the base class owns all of it. A custom connection supplies only
the transport-specific parts: the public abstract `ConnectionKind` property, which names the transport (the
library's own connections return `ConnectionKind.WebSocket` and `ConnectionKind.Pipes`), and these `protected`
overrides:

| Member | What it supplies |
| --- | --- |
| `ResolveConnectionString` | Interprets the connection string, rejecting a value this transport could never connect to. Optional; the default accepts every value. |
| `StartConnectionAsync` | Establishes the connection. Returns only once it is established, throws if it cannot be. The token passed in is canceled when the caller cancels, when `StartupTimeout` elapses, and when the connection is stopped or disposed while connecting, so it is the only one to observe. To have a timed-out start report the last failure, throw an `OperationCanceledException` with that failure as its inner exception. |
| `StopConnectionAsync` | Whatever this transport must exchange with the remote end to close by agreement. Called once, when the connection closes, including when it is not active or was never started. Its token is canceled when `ShutdownTimeout` elapses. An exception from it is logged, and the connection closes all the same. |
| `SendConnectionDataAsync` | Writes one message to the transport. Its cancellation token is canceled only when the connection stops or its receive loop reports its end; the caller's own token is honored only before the write begins, so an implementation never has to recover from a message abandoned part-way. |
| `ReceiveDataAsync` | The receive loop, started for you once the connection is established. The connection is active only until the task it returns completes, as described below. |
| `DisposeAsyncCore` | Releases the resources the custom connection owns. Called once, as the last step of closing, whether the connection was stopped or disposed. No other method is running by then. |
| `IsConnectionOpen` | Reports whether the transport-specific connection is open. `IsActive` combines it with the state of the receive loop, as described below. |

A custom connection also inherits members it does not have to supply, but will generally use:

| Member | Purpose |
| --- | --- |
| `NotifyDataReceivedObserverAsync` | `protected`. Call from the receive loop to deliver a completed message, transferring ownership of its pooled memory. Does nothing when the accumulator is empty, so it is safe to call at every point a message may have completed. An overload takes an `IMemoryOwner<byte>` and a length instead, for a connection that already holds the complete message in pooled memory; it rejects a length outside that memory. Either way it is the only way to raise `OnDataReceived`. |
| `LogAsync` | `protected`. Queues a message for `OnLogMessage` at the given level, or at `Info` when no level is given, discarding a message that `LogLevel` excludes. It returns a completed task without waiting for the observers, and is the only way to raise that event. |
| `NotifyConnectionErrorObserversAsync` | `protected`. Call after the last message, when a failure ends the connection, usually as the last act of the receive loop. Logs the message at `Error` and raises `OnConnectionError`. A receive loop that ends outside a stop without reporting anything, by returning or by throwing, is reported through this method on its behalf. Only the first report of either kind is passed on, and none is once the connection is being closed. |
| `NotifyRemoteDisconnectedObserversAsync` | `protected`. Call after the last message, when the remote end closes the connection, usually as the last act of the receive loop. Raises `OnRemoteDisconnected`, and is the only way to raise that event. |
| `ConnectionCancellationToken` | `protected`, read-only. The token that ends the receive loop. It is canceled once the connection has been closed by agreement, or that has reached its time limit. It is the same token for the life of the connection, and stays safe to use after disposal. |
| `DataReceiveTask` | `protected`, read-only. The task the receive loop runs on, for a shutdown that needs to observe it. |
| `IsLogLevelEnabled` | `public`. Test before composing any log message that is not free to build; the `SEND` and `RECV` traffic messages decode the whole payload, so they are guarded by it. |
| `TimeProvider` | `protected`, settable. The clock `StartupTimeout`, `ShutdownTimeout` and `DataTimeout` are measured on. Substitute one to drive them with virtual time in a test. |
| `DataSendSemaphore` | `protected`, read-only. Serializes sends: `SendDataAsync` holds it around `SendConnectionDataAsync`. A connection that writes to its transport from anywhere else must take it too, or the two writes can interleave. |

`IsActive` is implemented by `Connection` itself. A connection is active while `IsConnectionOpen` reports it
open and its receive loop is still running. Both notification methods mark the connection inactive before
they notify anyone, a loop that has returned or thrown leaves it inactive whether or not it reported
anything, and it stays inactive, even though the underlying channel may still be open. That ordering lets a
`Transport` reacting to the loss see that the connection is over. A lost connection is still closed by `StopAsync`
or `DisposeAsync`, which releases its resources.

The connection limits how long it waits for each of these methods: see **ShutdownTimeout** under
[Connection Timeout Settings](#connection-timeout-settings). A method that has not returned by then is given up. A
warning that names it is raised on `OnLogMessage`, and `DisposeAsyncCore` is called only when it does end. The one case
this cannot cover is a `SendConnectionDataAsync` that blocks its thread rather than returning a task, because it holds
the thread of whoever is sending.

This applies even to a transport that needs no loop because it delivers messages to you, such as through an event or
a callback. Do not return `Task.CompletedTask` from `ReceiveDataAsync` in that case: the connection becomes inactive
at once, and sending the first command fails with `WebDriverBiDiConnectionException`. Return a task that stays
incomplete while the connection is in use, and complete it in two cases: when the remote end closes the connection,
after calling `NotifyRemoteDisconnectedObserversAsync`, and when `ConnectionCancellationToken` is canceled. Without
the second, `StopAsync` waits for a whole `ShutdownTimeout`, and then gives the loop up.

The public `MessageBuffer` class is the pooled accumulator for a message that arrives in more than one
read. `Append` adds a piece, `TakeOwnership` hands the completed block to the consumer and leaves the
buffer ready for the next message, and `Discard` returns a partial message to the pool. Both shipped
connections own one for the life of their receive loop.

`WebSocketConnection` and `PipeConnection` each expose further seams of their own. On the first,
`CreateClientWebSocket` supplies the socket each connection attempt uses, and is where its options are
configured (see [Configuring the Underlying WebSocket](#configuring-the-underlying-websocket)), while
`ConnectWebSocketAsync`, `WriteWebSocketDataAsync`, `ReadWebSocketDataAsync` and
`SendWebSocketCloseFrameAsync` each perform a single operation on the wire. The last sends the Close frame that
begins the close handshake; the connection then waits, bounded by `ShutdownTimeout`, for the receive loop to
observe the remote end's answer, and that wait is not itself replaceable. On the second, `WritePipeDataAsync`,
`WriteToPipeAsync` and `ReadPipeDataAsync` do the same. A derived connection can therefore configure or
substitute a single step rather than reimplement the loop around it.

`ResolveConnectionString` is the only place the connection string is interpreted — the base class
carries the value but never reads it, because what counts as a usable connection string is exactly
what a transport knows and nothing above it does. It rejects a value it could never connect to by
throwing `ArgumentException`, and that exception type is the distinction a caller acts on: an
`ArgumentException` out of `StartAsync` means the connection string must be corrected, where any other
failure means the attempt did not succeed.

Validating a connection string and deriving what a connect needs from it are usually the same act —
parsing a URL both proves it is one and produces the value to connect with — so `ResolveConnectionString`
does both, and a transport that must parse keeps the result for `StartConnectionAsync` instead of
parsing again there. That is safe to rely on because `StartAsync` is not overridable: it calls
`ResolveConnectionString` on every path that reaches `StartConnectionAsync`, and nothing in between can
invalidate what was resolved. The reverse does not hold — a start can still be canceled between
the two — so what is kept is good for the next connect rather than a promise that one follows. It is also why `StartConnectionAsync` takes no
connection string: by the time it runs, the string has already been interpreted, and a transport that
wants the raw value reads `ConnectionString`.

The split exists for a second reason: `ResolveConnectionString` runs before `StartAsync` does anything
that can take time, so a malformed connection string is reported at once.

[!code-csharp[Custom Connection Implementation](../../code/advanced/ConnectionManagementSamples.cs#CustomConnectionImplementation)]

Usage: create the custom connection, wrap in transport, and pass to BiDiDriver:

[!code-csharp[Custom Connection Usage](../../code/advanced/ConnectionManagementSamples.cs#CustomConnectionUsage)]

### Updating Custom Implementations for One Session

Earlier versions let a `Connection` and a `Transport` be started again after a stop or a loss. Each now serves one session:
once the connection has opened, a further `Connection.StartAsync` or `Transport.ConnectAsync` throws
`WebDriverBiDiConnectionException`. If you maintain a custom implementation, or code that drives one:

- **Code that reconnects:** create a new connection, transport and driver instead of starting the old ones again.

  <!-- inline-csharp: a before-and-after comparison whose first half shows a pattern that no longer works -->
  ```csharp
  // Before
  await driver.StopAsync();
  await driver.StartAsync(url);

  // After
  await driver.DisposeAsync();
  driver = new BiDiDriver(commandTimeout, new Transport(new CustomConnection()));
  await driver.StartAsync(url);
  ```

- **A custom `Connection`:** you can remove code in `StartConnectionAsync` that prepares for a second session. Keep code
  that cleans up after an attempt that failed, because such an attempt may still be repeated.
- **A custom `Transport`:** `PendingCommands`, `UnhandledErrors` and command IDs belong to the one session, so an override no
  longer has to tell one session's messages from another's. `RegisterEventMessage<T>`,
  `RegisterEventMessagePrefix<T>` and `RegisterTypeInfoResolver` throw `InvalidOperationException` after the session has
  ended as well as during it.
- **A transport passed to a `BiDiDriver`:** it must never have been connected or disposed, or the constructor throws
  `ArgumentException`.

### Updating Custom Implementations for Queued Log Messages

Earlier versions called the observers of `OnLogMessage` and `OnEventHandlerErrorOccurred` from inside the operation that
logged, which waited for them. They are now called in the background; see
[Delivery of Diagnostic Events](../events-observables.md#delivery-of-diagnostic-events). Custom implementations need no change to compile,
but check for these:

- **Code after `await this.LogAsync(...)`:** the call no longer waits for the observers, so the code cannot rely on their
  having run. An observer can't delay or interrupt the operation from there either.
- **Code or tests that read what an observer recorded:** wait for the message to arrive, or stop the transport or driver
  first, which waits for delivery. Stopping a `Connection` used on its own does not wait.
- **Observers that used `RunHandlerAsynchronously` only to be able to send commands:** they no longer need it. Without it,
  they are called one at a time and in order.

### Updating Custom Implementations for Closing a Connection

Earlier versions released a connection's resources only when it was disposed, called `StopConnectionAsync` on every stop, and
waited for a custom method for as long as it took. A connection now closes once. Every stop and every disposal joins that close,
which limits its waits and ends by releasing the resources. If you maintain a custom `Connection`, or code that drives one:

- **An override of `SendDataAsync`:** it no longer compiles. Override `SendConnectionDataAsync`, which the base class calls for one
  message at a time.

  <!-- inline-csharp: a before-and-after comparison whose first half shows an override that no longer compiles -->
  ```csharp
  // Before
  public override Task SendDataAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)

  // After
  protected override Task SendConnectionDataAsync(ReadOnlyMemory<byte> messageBuffer, CancellationToken cancellationToken = default)
  ```

- **`StartConnectionAsync`:** you can remove time limits of your own, and any use of `ConnectionCancellationToken`, because the
  token passed in covers both. The base class limits the wait for the method, and runs it on the thread pool.
- **`StopConnectionAsync`:** it is called once rather than on every stop, and after a start in progress has ended. An exception
  from it is logged rather than thrown by `StopAsync`.
- **`DisposeAsyncCore`:** it is called once, when the connection is stopped as well as when it is disposed. Nothing in it may be needed
  by code that runs after a stop.
- **The receive loop:** report its end once. A second report is ignored, as is one during a stop, and a message delivered after either
  is discarded with a warning. A loop that returns without reporting anything is now reported as a connection error.
- **Code that stops a connection:** a canceled `StopAsync` throws `OperationCanceledException`, and the connection closes in the background.
  A connection that was stopped while it was starting, or before, cannot be started again.
- **Code that stops or disposes the connection of a `Transport`:** the transport's session now ends, as when the connection is lost.

**Use cases for custom connections:**
- Research into new transport protocols
- Integration with non-standard browser implementations
- Proxy or tunnel scenarios

**If you're not sure you need this, you don't need it.**

## Platform-Specific Considerations

### Windows

**WebSocket:** Full support, no special considerations. Firewall may prompt.

**Pipes:** Uses anonymous pipes whose handles the browser process inherits. Process must have matching user privileges.

### macOS / Linux

**WebSocket:** Full support, no special considerations.

**Pipes:** Uses file descriptors 3 and 4. Process must have file permissions.

### Docker / Containers

**WebSocket:** Recommended. Expose port and connect via container IP.

**Pipes:** Not recommended. Requires shared process namespace and complex orchestration.

[!code-csharp[Docker WebSocket Connection](../../code/advanced/ConnectionManagementSamples.cs#DockerWebSocketConnection)]

## Best Practices

### 1. Use the Simplest Pattern That Works

[!code-csharp[Best Practice Simplest](../../code/advanced/ConnectionManagementSamples.cs#BestPracticeSimplest)]

### 2. Use a Browser Launcher for Local Automation

Let a launcher manage the browser process and connection. One of your own starts a driver executable such as chromedriver, creates a session with the `webSocketUrl: true` capability, and connects to the returned URL; see the [WebSocket Launcher Pattern](../browser-setup.md#websocket-launcher-pattern). The Dramaturge.Browsers package does this for you.

### 3. Always Clean Up

[!code-csharp[Best Practice Cleanup](../../code/advanced/ConnectionManagementSamples.cs#BestPracticeCleanup)]

### 4. Prefer WebSocket Unless You Have a Specific Reason

WebSocket connections are:
- Universally supported
- Simpler to set up
- More flexible
- Better for debugging

### 5. Configure Timeouts at the Driver Level

[!code-csharp[Best Practice Timeouts](../../code/advanced/ConnectionManagementSamples.cs#BestPracticeTimeouts)]

## Summary

- **Most users**: Use `new BiDiDriver()` and call `StartAsync()`. That's it.
- **Local automation**: Implement a launcher to manage the browser process and connection
- **Advanced users only**: Manage connections directly for custom timeouts or diagnostics
- **Very advanced users only**: Implement custom connections for experimental transports
- WebSocket connections are standard and recommended for all scenarios
- Pipe connections are specialized for high-performance local Chromium automation
- Always clean up connections properly

## See Also

- [Getting Started](../getting-started.md): Simple usage patterns
- [Architecture](../architecture.md): Connection abstraction design
- [Browser Setup](../browser-setup.md): Launching browsers
- [Error Handling](error-handling.md): Handling connection errors
- [Performance](performance.md): Connection performance characteristics
