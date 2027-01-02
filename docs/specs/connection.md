# Connection Specification

**Status:** draft. The code does not meet all of it yet.

This document covers the exchange of messages with the remote end: opening and closing a connection, sending, receiving, and
what a custom connection must do. What the messages mean, and what a session is, belong to the
[transport specification](transport.md).

## Terms

- **Connection session:** the period from the channel opening to the end of the receive loop. A connection serves one.
- **Channel:** the means of exchange: a WebSocket, a pair of pipes, or whatever a custom connection uses.
- **Receive loop:** the single task that reads the channel, or that stands for it when messages are pushed to the connection.
- **Lost:** the connection session ended without a stop or a disposal.
- **Author:** whoever writes a class derived from `Connection`.

## States

| State | Meaning | `IsActive` |
|---|---|---|
| New | No channel has opened yet | `false` |
| Opening | A start is in progress | `false` |
| Active | The channel is open and the receive loop is running | `true` |
| Lost | The receive loop has ended, or has reported its end, and nobody has stopped the connection | `false` |
| Closing | A stop or a disposal is in progress | `false` |
| Closed | Final | `false` |

| From | To | Cause |
|---|---|---|
| New | Opening | `StartAsync` |
| Opening | Active | The channel is open |
| Opening | New | The start failed or was canceled before the channel opened |
| Opening | Closed | The connection was stopped or disposed, the start failed after the channel opened, or a call was given up |
| Active | Lost | The remote end closed the channel, or reading it failed |
| New, Active, Lost | Closing | `StopAsync` or `DisposeAsync` |
| Closing | Closed | The channel is closed, the receive loop has ended or been given up, and resources are released |

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| C-1 | A connection serves one session, whatever its kind. Once its channel has opened, a later start fails at once with `WebDriverBiDiConnectionException`. | G6 | Test |
| C-2 | `IsActive` is `true` only while a reply to what is sent could still be received. It becomes `false` before anyone is told that the connection was lost. | G3 | Test |
| C-3 | Reading `IsActive`, or any other diagnostic property, never waits and never throws. | G1 | Test |
| C-4 | A connection serves one transport. Only that transport starts, stops, sends and disposes, except as C-5 and C-6 allow. | G6 | Review |
| C-5 | A connection that is already active when its transport starts is used as it is. A start that names a different remote end fails with `ArgumentException`, and leaves the connection open. | G3 | Test |
| C-6 | If anyone other than the transport stops or disposes its connection, the transport's session ends at once, as one whose connection was lost. | G3 | Test |

## Opening

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| C-7 | The connection string is checked before anything that takes time. One that could never work throws `ArgumentException`. | G1 | Test |
| C-8 | `StartupTimeout` limits the whole opening: name lookup, every attempt, and the pauses between attempts. When it passes, the start throws `WebDriverBiDiTimeoutException`, with the last failure as its inner exception. | G1 | Test |
| C-9 | A start that fails or is canceled before the channel opens leaves the connection New, and can be tried again, unless a call had to be given up. This is the same for every kind of connection. | G3 | Test |
| C-10 | A start that doesn't succeed leaves no channel open, except as C-5 says. | G6 | Test |
| C-11 | A stop or a disposal while Opening cancels the start, and returns once the start has ended, within its own limits. The connection is then Closed. A channel that opens in the meantime is closed, and never becomes active. | G1, G6 | Test |

## Sending

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| C-12 | Messages are sent whole, one at a time. Two sends never interleave. | G7 | Test |
| C-13 | A send waits for the one ahead of it for at most `DataTimeout`, then throws `WebDriverBiDiTimeoutException`, and none of its message has been sent. | G1 | Test |
| C-14 | The caller's token is honored until the first byte is written, and not after. From then on, only the end of the connection session interrupts the send. | G7 | Test |
| C-15 | A send interrupted by the end of the session, or refused because the connection isn't active, throws `WebDriverBiDiConnectionException`. | G3 | Test |
| C-16 | A message is sent exactly as it was given, byte for byte. | G7 | Test |

## Receiving

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| C-17 | Each complete message is delivered once, exactly as it was sent, in the order it arrived. How it was split into frames or reads makes no difference. | G4, G7 | Test |
| C-18 | Delivering a message doesn't wait for it to be processed. Handlers of `OnLogMessage` don't hold up the receive loop either (E-46). | G1 | Test |
| C-19 | A message that is incomplete when the session ends is never delivered. It was never received whole, so it isn't reported as discarded either. | G4 | Test |
| C-20 | An empty message carries nothing, and is skipped. | G4 | Test |
| C-21 | A message of any supported size costs time and memory in proportion to its size. Tests measure the memory and the bytes copied, not the time. | G1 | Test |
| C-22 | A message too large to be held in memory ends the connection as lost, with an error that says so, because the next message can't be found without it. | G2 | Review |
| C-23 | The memory of a message has one owner at a time. Whoever receives the message releases it, and it is released even if nobody takes the message. | G6 | Test, review |
| C-24 | No message is delivered after a stop has returned or after the session has been reported lost. | G6 | Test |

## Closing and loss

A stop has two parts, each with its own limit of one `ShutdownTimeout`:

1. **Closing by agreement:** for a WebSocket, exchanging Close frames. A send in progress may finish in this time.
2. **Ending the session:** canceling `ConnectionCancellationToken`, which interrupts a send still in progress, and waiting for the
   receive loop.

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| C-25 | Every stop runs both parts, even if the first fails, and then releases resources. A failure of the first part is logged. | G1, G3 | Test |
| C-26 | A stop takes at most two `ShutdownTimeout` periods, whatever the remote end or a custom connection does. | G1 | Test |
| C-27 | A call of the first part still running at the end of that part is canceled, and has the second part to end. A call still running at the end of the second part is given up: the connection stops waiting, and logs a warning that names the call. | G1 | Test |
| C-28 | Several stops, or a stop and a disposal, join each other. Each returns when the connection is closed. | G1 | Test |
| C-29 | `StopAsync` and `DisposeAsync` do the same, except that only the first can be canceled, with the effect that [T-21](transport.md#ending-the-session) describes. Resources that a given-up call may still use are released when that call ends. | G2 | Test |
| C-30 | A session that ends without a stop or a disposal is reported exactly once: by `OnRemoteDisconnected` if the remote end closed it, otherwise by `OnConnectionError` with the cause. If the receive loop ends without reporting anything, the library reports it. | G3 | Test |
| C-31 | The connection raises neither event for a session that was stopped or disposed, however its last read ended. C-6 concerns only the transport. If both happen together, whichever began first decides. | G3 | Test |
| C-32 | The loss is reported after every complete message received before it. | G4 | Test |
| C-33 | A loss that the operating system reports is passed on at once. One that nothing reports, such as an unplugged network, can't be noticed at once; commands then end at their timeouts. | G1, G3 | Test |

## WebSocket connections

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| C-34 | The address must be an absolute `ws` or `wss` URI. | G3 | Test |
| C-35 | If the remote end refuses a connection, the attempt is repeated every 500 milliseconds within `StartupTimeout`. | G1 | Test |
| C-36 | Every attempt uses a new socket from `CreateClientWebSocket`, so an override's settings apply to each one. | G6 | Test |
| C-37 | Exactly one Close frame is sent, whichever end begins the close. A close begun by the remote end is answered, and then reported. | G3 | Test |
| C-38 | If a close is not completed in its period, the socket is aborted, and the stop still succeeds. | G1 | Test |

## Pipe connections

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| C-39 | Each message ends with one zero byte, which is never part of a delivered message. | G7 | Test |
| C-40 | The connection is lost when the pipe ends. If the browser process has exited but another process holds the pipe open, it is lost once the pipe has been quiet for 2 seconds, after what the browser wrote has been delivered. | G1, G4 | Test |
| C-41 | The connection neither starts nor ends the browser process. | G3 | Test |

## Custom connections

What the author must do:

| Rule | Statement | Supports |
|---|---|---|
| C-42 | Every method finishes promptly once the token it was given, or `ConnectionCancellationToken`, is canceled. | G1 |
| C-43 | `StartConnectionAsync` returns only when the channel is open, and throws if it can't be opened. | G3 |
| C-44 | `SendConnectionDataAsync` writes the whole message, or throws. | G7 |
| C-45 | The task from `ReceiveDataAsync` stays incomplete while messages can arrive, and completes when the channel has ended or `ConnectionCancellationToken` is canceled. | G3 |
| C-46 | Messages are delivered one at a time, in the order they arrived, and only through `NotifyDataReceivedObserverAsync`. They may be delivered from outside the receive loop. | G4, G6 |
| C-47 | The end of the channel is reported through `NotifyRemoteDisconnectedObserversAsync` or `NotifyConnectionErrorObserversAsync`, after the last message. It may be reported from outside the receive loop. | G3 |
| C-48 | `IsConnectionOpen` returns at once and doesn't throw. | G1 |
| C-49 | `DisposeAsyncCore` releases what the class owns, and nothing else. | G6 |

Tests prove that the built-in connections follow these rules. What the library does for any connection:

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| C-50 | It calls `StartConnectionAsync` and `StopConnectionAsync` one at a time, never two at once, unless an earlier call has been given up. It never calls `StartConnectionAsync` again once the channel has opened. | G6 | Test |
| C-51 | It never calls `SendConnectionDataAsync` twice at once, nor for a connection that isn't active. | G6 | Test |
| C-52 | It calls `DisposeAsyncCore` once, and no other member after it. | G2 | Test |
| C-53 | An exception from any of these methods fails only the operation that called it. One from the receive loop is a loss. | G2 | Test |
| C-54 | If the author breaks a rule, no call hangs, and disposal still completes. | G1, G2 | Test |
| C-55 | `SendDataAsync` can't be overridden, like `StartAsync`, `StopAsync` and `DisposeAsync`. Its order of checks is what makes C-12 to C-15 true. `SendConnectionDataAsync` is the member to override. | G7 | Review |

## Limits

| Rule | Step | Limit |
|---|---|---|
| C-56 | Opening the channel | `StartupTimeout`, which can't be infinite |
| C-57 | A send waiting for its turn | `DataTimeout`, 60 seconds by default |
| C-58 | A send being written | None of its own: the end of the connection session. Its command's caller stops waiting at the command timeout |
| C-64 | A start that has timed out or been canceled, waiting for a call that ignores its token | `ShutdownTimeout`, after which the call is given up |
| C-59 | Closing by agreement | `ShutdownTimeout` |
| C-60 | Waiting for the receive loop | `ShutdownTimeout` |

Each of these supports G1, and is checked by a test on a virtual clock. Zero, infinite and logged limits follow
[T-47 and T-48](transport.md#limits).

## User code

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| C-61 | The connection never runs user code while it holds something that another operation needs, such as the right to send. The receive loop's own turn is not such a thing. | G1 | Review |
| C-62 | An exception from a handler of the connection's events never fails the operation that raised the event. It is reported through the transport, or as the `EventHandlerError` diagnostic event if there is none. | G2 | Test |
| C-63 | The content of messages is turned into text for the log only when `Trace` messages are wanted. | G1 | Test |
