# Supported Use and Guarantees

<!-- Draft. It describes behavior that the library does not fully have yet. When it does, this file moves to
     docs/articles/advanced and is published. -->

This article says what you can rely on when you use WebDriverBiDi.NET, and what the library relies on you to do. If the
library breaks a guarantee while you use it as described here, that is a bug; please report it.

The [guarantees](#guarantees) apply everywhere. The later sections give the rules for sessions, event handlers, timeouts,
data, threads and extensions, and say what happens when a rule is broken.

## Guarantees

1. **Waits are limited.** No call waits longer than its documented limit, unless you chose an infinite one.
2. **Bad input doesn't stop the library.** Nothing the browser sends, and no exception from code of yours that the library
   calls, ends the process or stops later messages from being processed. The one exception is an error that you have set to
   `TransportErrorBehavior.Terminate`, which ends the session at the next command.
3. **Every command ends once, and truthfully.** It ends with a result, an error, a timeout or a cancellation, and what you
   are told about it is true.
4. **Messages don't vanish.** Every message received is either delivered or reported as discarded, in the log at `Warn`
   level. The one exception is a reply that arrives after its command has ended, which is logged at `Debug` level.
5. **Collected errors are reported once.** Under `TransportErrorBehavior.Collect`, every error is reported exactly once,
   either by an exception or in the log at `Warn` level.
6. **Sessions are separate.** Each driver serves one session, and no message, error, reply or late operation of one affects
   another.
7. **Data isn't silently altered.** Data that can't be represented produces an error, never a changed or missing value.
8. **Results don't depend on the machine.** The same call gives the same result on every supported platform, culture and
   time zone, apart from the [differences on .NET Framework](#net-framework).

"The log" means the driver's `OnLogMessage` event. See [Connection Diagnostics](../articles/advanced/connection-management.md#connection-diagnostics)
for how to observe it and set its level.

## Sessions

A session begins when `StartAsync` connects to the browser. It ends when you stop or dispose the driver, when the connection
is lost, or at the first command after an error that you have set to `Terminate`.

### One session for each driver

A driver serves one session. Once that session has ended, for any reason, `StartAsync` fails with an error that tells you to
create a new driver. This is the same for every kind of connection.

- **Reconnecting:** create a new `BiDiDriver`, set it up as you did the first, and start it. Observers, data collectors,
  modules, settings and event subscriptions all belong to the old driver. Over a WebSocket, the new driver can connect to the
  same running browser. With pipes, launch the browser again.
- **Setting up:** register modules, custom events and type resolvers before you start the driver. Observers and data collectors can
  be added at any time.
- **Trying again:** if `StartAsync` fails before the connection opens, for example because the browser isn't listening yet, you
  can call it again on the same driver.

### Stopping and disposing

`StopAsync` and `DisposeAsync` do the same thing: they end the session and release its resources. They differ in two ways:

| | Errors | Cancellation |
|---|---|---|
| `StopAsync` | Throws the session's errors | Takes a token |
| `DisposeAsync` | Logs them | Can't be canceled |

For most programs, `await using` is enough. Call `StopAsync` when you want the errors, or want the session to end earlier.
Calling both is harmless. Diagnostic properties can still be read afterwards.

### Overlapping calls

You can call `StartAsync`, `StopAsync` and `DisposeAsync` from any thread at any time. Ending a session takes priority over
starting one.

| You call | While | Result |
|---|---|---|
| `StartAsync` | The driver is started, or another start is running | Fails at once |
| `StartAsync` | The session is ending or has ended | Fails at once; create a new driver |
| `StopAsync` or `DisposeAsync` | The driver has never been started | Returns, and the driver can no longer be started |
| `StopAsync` or `DisposeAsync` | A start is running | Cancels the start, and returns once it has ended |
| `StopAsync` or `DisposeAsync` | The session is ending, for any reason | Joins it; all return when the session has ended |
| `StopAsync` or `DisposeAsync` | The session has ended | Returns at once. After a lost connection, the first call reports the session's errors |
| Any command | The driver is starting, or the session is ending or has ended | Fails at once, because the driver is not connected, or with the `Terminate` error that ended the session |
| `StartAsync` or any command | `DisposeAsync` has been called | Throws `ObjectDisposedException` |

Canceling one of these calls affects only its own caller. Others that joined the same operation go on waiting for its normal
result.

### Canceling a stop

- **Canceled before the stop begins:** nothing changes.
- **Canceled after it begins:** your call ends at once with the cancellation, but the session still ends in the background,
  within its time limits. Call `StopAsync` again to wait for it.

A command whose reply had arrived but had not been processed when the session ended may end as canceled. Its message says so.

### Learning that a session ended

| Event | Raised |
|---|---|
| `OnTransportDisconnected` | Once for every session, however it ended, with the reason |
| `OnConnectionLost` | When the connection ends without a stop or a disposal |

On a `Transport`, the first is called `OnDisconnected`. Both are raised after the messages already received have been dispatched, once the session is completely over. Their handlers
can therefore stop or dispose the driver, or create and start a new one. If an earlier handler never returns, they are raised
when the time limit passes. Nothing waits for these handlers, so they may still be running when `StopAsync` returns. An exception from one is logged.

### Collected errors

Under `TransportErrorBehavior.Collect`, each session reports its errors exactly once.

| Situation | The errors are |
|---|---|
| The first `StopAsync` for the session, including after a lost connection | Thrown together |
| Overlapping calls of `StopAsync` and `DisposeAsync` | Thrown by the first `StopAsync` that is still waiting; the other calls return normally |
| `StopAsync` is canceled after it has begun, and no other is waiting | Logged; the call throws the cancellation |
| Only `DisposeAsync` ends the session, or it is the first call after a lost connection | Logged |
| An error arises after the session has reported | Logged at once |

An error set to `TransportErrorBehavior.Ignore`, the default, is logged at `Warn` level when it occurs, and the session carries on. The one exception
is a handler that fails while it is being told of another log handler's failure: that second failure isn't logged, so that
failing log handlers can't set each other off.

An error set to `TransportErrorBehavior.Terminate` is thrown by the next command. If you stop the driver first, `StopAsync`
throws it; if you dispose the driver first, it is logged.

See [Error Handling](../articles/advanced/error-handling.md) for choosing an error behavior.

### Waiting for events when a session ends

After the session has ended, no more events can come from the browser, so code that waits for them stops waiting: `await foreach`
over a data collector's `Events` finishes, an `IObservable<T>` subscription gets `OnCompleted`, and a wait for captured tasks
returns what it has. What has been collected can still be read.

## Event handlers

The library delivers messages one at a time, and waits for each handler before it takes the next message. These rules are for
the handlers it waits for. A handler added with `RunHandlerAsynchronously` isn't restricted by them.

- **Commands:** a handler must not wait for the result of a command. The reply is a message too, so it can't be processed until
  the handler returns. Add a handler that needs the result of a command with `RunHandlerAsynchronously`.
- **Stopping:** a handler can begin a stop, but must not wait for its own session to end, because the session can't end until
  the handler returns. Have it signal the code that owns the driver instead.

Handlers of `OnLogMessage` and `OnEventHandlerErrorOccurred` are called from a separate queue, in order, and nothing waits for
them except a stop or a disposal, which gives them limited time to receive the last messages. So a slow log handler delays only
later log messages, and the first rule doesn't apply to it. A log message can arrive shortly after the operation that logged it.
Sending a command logs messages of its own, so a log handler that sends one for every message it receives never finishes.

Breaking one of these rules costs a limited wait, never a permanent hang. A handler that waits for a command holds up every
later message until the command times out. One that waits for its session to end waits for the time limit of the stop, and a
warning is logged. The handlers of `OnTransportDisconnected` and `OnConnectionLost` are free of the first two rules, because their
session is already over and nothing waits for them.

## Timeouts

Each timeout limits one step, and has the same special values:

- **Zero** means "don't wait". A session still ends and its resources are still released, but work in progress may be
  abandoned, and a command whose reply has not been processed may end as canceled.
- **`Timeout.InfiniteTimeSpan`** means that you accept an unlimited wait for that step. If a handler or a custom connection
  then never returns, neither does the call that waits for it. `Connection.StartupTimeout` can't be infinite.

See [Connection Configuration](../articles/advanced/connection-management.md#connection-configuration) for each timeout and its default.

## Data

### Size and depth of messages

| | Supported | Beyond that |
|---|---|---|
| Size | 256 MB for each message, in each direction | May work, may fail with an exception, or may end the session with an error if it can't be held in memory. Other data is never altered |
| Depth | 512 levels of JSON, in each direction | A command whose parameters or result are too deep fails with an exception; such parameters are never sent. An event that is too deep is reported as a protocol error. The session carries on |

<!-- 256 MB is provisional until it has been measured. -->

A value that contains itself has no end, so it fails as one that is too deep. 512 levels of JSON is about 170 levels of nested
objects, or 250 of nested arrays, in a script result; use `SerializationOptions` to limit how deep a result goes. Time and
memory grow in proportion to the size of a message.

### Your own types

The types you define for commands, results and events can have any shape that `System.Text.Json` source generation supports,
including dictionaries with string keys. They behave the same whether they are handled by reflection or by a serializer
context registered with `RegisterTypeInfoResolver`.

The library's own options always decide how its own types are written. Of the options set on a context that you register, the
following take effect for your types, and all others are ignored:

<!-- List to be established by tests, with any type shape that cannot be supported. -->

Under trimming or native AOT, each value in an `AdditionalData` dictionary must have a type that the library or a registered
context knows; see [AOT Compatibility](../articles/advanced/aot-compatibility.md).

## Threads

| Object | Use from several threads |
|---|---|
| Driver, transport, connection, modules, events, observers, data collectors | Safe |
| Received objects: results, event arguments and everything in them | Safe to read |
| Sent objects: command parameters and everything in them; builders | One thread at a time. Don't change an object until the command that uses it has completed |
| Configuration properties | Safe to read at any time. Set them before the session starts, unless their documentation says otherwise |

## .NET Framework

The `netstandard2.0` build behaves as the newer builds do, apart from this list:

- Emoji and other characters that are newer than the runtime's Unicode tables may be split differently when typed.

The library is tested on .NET Framework 4.8. Support for other versions from 4.6.2 on relies on Microsoft's compatibility
between them.

## Extending the library

### Overriding `Transport` members

You can override the members of `Transport` that change what is sent or received, observe failures, or wrap a public
operation:

| Purpose | Members |
|---|---|
| Change what is sent or received | `CreateCommand`, `SerializeCommand`, `CreateIncomingMessage`, `ProcessMessageAsync` |
| Observe failures | `CaptureUnhandledError` |
| Wrap a public operation | `ConnectAsync`, `DisconnectAsync`, `SendCommandAsync`, `CancelCommand`, `RegisterTypeInfoResolver`, `RegisterEventMessage`, `RegisterEventMessagePrefix`, `DisposeAsyncCore` |

An override must call the base member, unless that member's documentation says otherwise. It must not start, stop or dispose
its own transport in any other way. To learn that a session has ended, use the transport's `OnDisconnected` event
rather than an override.

An override runs as part of the operation that calls it, so the library can't limit how long it takes. One that never returns
holds up that operation for ever.

### When your code throws

| Where | Result |
|---|---|
| An event handler | Handled as `EventHandlerExceptionBehavior` says, or logged once the session is over. The operation that raised the event doesn't fail |
| An override, while one message is received or processed | That message fails and is reported as a protocol error. The next one is processed |
| An override or a type resolver, while one command is created or serialized | That command fails, and nothing is sent |
| An override of `CaptureUnhandledError` | The library records the original error itself, and logs the failure of the override |
| An override that wraps a public operation | The caller sees the exception. The member's documentation says what state the session is in |
| A callback on a cancellation token that the library cancels | Logged, and the operation continues |

### Custom connections

A class derived from `Connection` must follow two rules:

- Each method finishes promptly once the token it was given is canceled, or the connection is stopped.
- The receive loop ends when `ConnectionCancellationToken` is canceled.

The built-in connections follow them. If a method of a custom connection has not returned at its time limit, the library
signals it to stop and waits a limited time more. If it still has not returned:

- The library stops waiting, and logs a warning that names the method.
- The session ends normally: its commands fail, its errors are reported, and `OnTransportDisconnected` is raised.
- `StopAsync` and `DisposeAsync` complete. The connection's resources are released once the stuck call ends.

Stopping a connection takes at most two `Connection.ShutdownTimeout` periods: one to close it, and one for its receive loop to
finish. See [Custom Connection Implementations](../articles/advanced/connection-management.md#very-advanced-custom-connection-implementations).
