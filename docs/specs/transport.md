# Transport Specification

**Status:** draft. The code does not meet all of it yet.

This document covers the session, commands, the processing of received messages, and session errors. How bytes are exchanged
belongs to the [connection specification](connection.md), and how handlers are run belongs to the [events specification](events.md).

## Terms

- **Session:** the period from a successful start to the end of everything that start set in motion. A transport, and so a
  driver, serves one session.
- **Start, stop:** `ConnectAsync` and `DisconnectAsync` on the transport, `StartAsync` and `StopAsync` on the driver. The driver adds
  nothing to these rules, except the time limit of a command. It raises the transport's `OnDisconnected` as
  `OnTransportDisconnected`.
- **Accepted message:** one that the connection has handed to the transport during the session.
- **Ending:** the single operation that takes the session from started to over, whatever caused it.
- **Over:** the ending has completed, as [T-22](#ending-the-session) defines.
- **Handler:** user code run by an event. Unless stated otherwise, one that the library waits for.

## States

A transport is in exactly one state.

| State | Meaning | `Transport.State` |
|---|---|---|
| New | No start has opened a channel yet | `Disconnected` |
| Starting | A start is in progress | `Connecting` |
| Started | There is a session, and commands can be sent | `Connected` |
| Ending | The session is ending | `Disconnecting` |
| Ended | Final. Nothing can be started or sent | `Disconnected` |

These are the only transitions:

| From | To | Cause |
|---|---|---|
| New | Starting | `ConnectAsync` |
| New | Ended | A stop or a disposal |
| Starting | Started | The connection is open |
| Starting | New | The start failed or was canceled before the channel opened |
| Starting | Ended | A stop or a disposal, a start that failed after the channel opened, or one whose connection call was given up |
| Started | Ending | A stop, a disposal, a lost connection, or a `Terminate` error met by a command |
| Ending | Ended | The session is over |

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| T-1 | Each transition happens once, for one cause, however many callers or events compete for it. | G3, G6 | Test, review |
| T-2 | A transport serves at most one session, whatever kind of connection it uses. | G6 | Test |
| T-3 | Two transports share no state that could let one affect the other. | G6 | Review |
| T-4 | Reading `State`, or any other diagnostic property, never waits and never throws, in any state. | G1 | Test |
| T-5 | Modules, events and type resolvers can be registered only while the transport is New. | G6 | Test |

## Starting

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| T-6 | A start while Starting or Started fails at once and disturbs nothing. | G1 | Test |
| T-7 | A start while Ending or Ended fails at once, with an error that says to create a new driver. | G1, G6 | Test |
| T-8 | A start that fails or is canceled before the channel opens, or is refused by [C-5](connection.md#states), leaves the transport New, and can be tried again. This is the same for every kind of connection. | G3 | Test |
| T-9 | A start that doesn't succeed leaves no open connection, apart from one left open by C-5, and nothing running on its behalf. If a connection call ignores its token and has to be given up, the transport is Ended. | G6 | Test, review |
| T-10 | A start ended by a stop throws `OperationCanceledException`. One ended by disposal throws `ObjectDisposedException`. One whose connection is lost throws `WebDriverBiDiConnectionException` with the loss as its inner exception. | G3 | Test |
| T-11 | A start that doesn't succeed creates no session, so it raises neither `OnDisconnected` nor `OnConnectionLost`. | G3 | Test |
| T-12 | Messages that arrive before the session starts are discarded, and reported as in [T-29](#received-messages). | G4 | Test |

## Ending the session

There is one ending, whatever the cause. These steps happen in this order:

1. The cause is fixed, and `State` becomes `Disconnecting`. New commands are refused from here on.
2. Every command whose reply has not been received ends.
3. The connection is stopped. A send in progress may finish while the connection closes, and is interrupted after that. Messages
   that arrive until the connection has stopped are still accepted.
4. The accepted messages are processed, in the order they were received.
5. Any command still pending ends, and any message still unprocessed is discarded and reported.
6. The resources of the transport and its connection are released.
7. The session's errors are reported, or held for a later stop or disposal. The session is over, and `State` becomes `Disconnected`. Callers waiting for it return
   once the log has been delivered, as [E-50](events.md#diagnostic-events) says.
8. `OnDisconnected` is raised and then, for a lost connection, `OnConnectionLost`.

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| T-13 | Every ending runs all eight steps in order. A failure or a time limit in one step is logged, and doesn't skip the steps after it. | G3 to G6 | Test, review |
| T-14 | Disposal is a stop that logs errors instead of throwing them, and can't be canceled. It has no other way to end a session. | G5 | Test, review |
| T-15 | Every ending releases resources, so a stop or a lost connection leaves nothing for a later disposal to release. `DisposeAsyncCore` runs once. Resources that a given-up call may still use are released when that call ends. | G2 | Test |
| T-16 | A stop or a disposal while Starting cancels the start, and returns once the start has ended. | G1 | Test |
| T-17 | A stop or a disposal while Ending joins that ending, whatever its cause. It returns when the session is over. | G1 | Test |
| T-18 | A stop or a disposal while New or Ended returns without waiting, except that a stop or a disposal while New closes a connection that was already open. It makes the transport Ended. | G1 | Test |
| T-19 | If several causes coincide, the one that began the ending is the reason reported. | G3 | Test |
| T-20 | A stop whose token is canceled before it begins changes nothing. | G3 | Test |
| T-21 | Once an ending has begun, no cancellation stops or shortens it. A canceled caller stops waiting, throws `OperationCanceledException`, and affects no other caller. | G3 | Test |
| T-22 | The session is over when its commands have ended, its messages have been processed or discarded, its connection has stopped or been given up, and its errors have been reported or are held under [T-31](#errors). | G3 to G5 | Test, review |
| T-23 | `OnDisconnected` is raised exactly once for the session, with the reason: stopped, disposed, connection lost or terminated. `OnConnectionLost` is raised only for a lost connection, and doesn't wait for the handlers of `OnDisconnected`. | G3 | Test |
| T-24 | Nothing waits for the handlers of these two events, so a handler can stop or dispose the transport, or create and start another driver. Their failures are reported as [E-20](events.md#failures-of-handlers) says, and are never collected or treated as `Terminate` errors. | G1, G5 | Test |

Step 2 comes before step 4 because a handler may be waiting for one of those commands, against the rule for handlers, and would
otherwise hold up the messages behind it.

## Received messages

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| T-25 | Accepted messages are processed one at a time, in the order they were received. The next one waits for the handlers of the one before. | G4 | Test |
| T-26 | A reply is processed in its turn like any other message, and never ahead of the messages before it. A handler that waits for the result of a command therefore waits until the command times out, or the session ends. It never hangs. | G1 | Test |
| T-27 | Receiving never waits for processing. | G1 | Test |
| T-28 | A message that can't be processed, for any reason, is reported as an error of its kind, and the next one is processed. If it was the reply to a command, that command ends with an error. | G2, G3 | Test |
| T-29 | A message that is discarded is reported in the log at `Warn` level. Several discarded together can share one report that gives their number. The exception is the late reply to a command that has already ended, which is routine and is logged at `Debug` level. | G4 | Test |
| T-30 | When processing reaches its time limit during the ending, the handler that is still running is left to finish. The messages behind it are discarded, and the observers not yet called for its own message are not called. Both are reported. Nothing is processed after the session is over. | G4 | Test, review |

## Errors

The transport records four kinds of error: protocol errors, unknown messages, unexpected errors and handler exceptions. The
user chooses `Ignore`, `Collect` or `Terminate` for each.

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| T-31 | Each collected error is reported exactly once. When the session is over, the first stop that is still waiting for it throws them together, whatever began the ending. If no stop or disposal began or joined the ending, they are held for the first one that follows. | G5 | Test |
| T-32 | Collected errors are logged at `Warn` level instead if only disposals or canceled stops began or joined the ending, if a disposal is the first to follow it, or if they arise after the session has reported. | G5 | Test |
| T-33 | A `Terminate` error ends the session at the next command. That command waits for the session to end, within its own command timeout, and then throws the error. So does every later command, until the transport is disposed. | G3 | Test |
| T-34 | If no command has thrown a `Terminate` error, the first stop throws it. If a disposal comes before both, it logs the error at `Warn` level, as happens to one that arises after the session is over. | G3 | Test |
| T-54 | Each error whose behavior is `Ignore` is logged at `Warn` level when it occurs, and has no other effect on the session. E-17 limits this for the handlers of diagnostic events. | G4 | Test |

## Commands

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| T-35 | A command ends exactly once, with a result, an error, a timeout or a cancellation. The first outcome stands. | G3 | Test, review |
| T-36 | A command is refused at once in any state but Started. Once the transport has been disposed, it throws `ObjectDisposedException`; otherwise `WebDriverBiDiConnectionException`, unless T-33 applies. | G1 | Test |
| T-37 | A command is serialized completely before any of it is sent. If that fails, nothing is sent, the command fails, and the session carries on. | G2, G7 | Test |
| T-38 | Once the first byte of a message has been written, only the end of the session interrupts it. Canceling the command, or its timeout, ends the caller's wait and nothing else. | G3 | Test |
| T-39 | Command identifiers are never reused by a transport. | G3 | Test |
| T-40 | A command that ends because the session ended says so, and says whether its reply had been received but not processed. | G3 | Test |

## Limits

| Rule | Step | Limit |
|---|---|---|
| T-41 | The whole ending, for a caller waiting for it | The sum of the next three rows: about 40 seconds by default |
| T-42 | Stopping the connection (step 3) | Two `Connection.ShutdownTimeout` periods |
| T-43 | Processing accepted messages (step 4) | `ShutdownTimeout` |
| T-53 | Delivering the log (E-50) | `ShutdownTimeout` |
| T-44 | Opening the connection | `Connection.StartupTimeout`, and one `Connection.ShutdownTimeout` more if a connection call ignores its token |
| T-45 | A command, from the call to its outcome | Its command timeout. `Transport.SendCommandAsync`, called directly, has none while the message is being written: only the end of the session interrupts that |

Each of these supports G1, and is checked by a test on a virtual clock.

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| T-46 | Every wait has a limit in this table, unless it is for the caller's own token. No limit starts again because of a retry or another caller. | G1 | Test, review |
| T-47 | With a zero limit, the step doesn't wait, and the ending still runs every step. With an infinite one, only that step may wait for ever. | G1 | Test |
| T-48 | A wait that reaches its limit is logged at `Warn` level, naming what it waited for. | G1 | Test |

## User code

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| T-49 | The transport never runs user code while it holds something that another operation needs. Its turn in the processing of messages (T-25) is not such a thing. | G1 | Review |
| T-50 | A handler that waits for its own session to end waits until the limit of the ending, and then goes on. It never hangs. | G1 | Test |
| T-51 | An exception from an override or a callback has the result given in [When your code throws](supported-use.md#when-your-code-throws). | G2 | Test |
| T-52 | The transport does not behave differently according to who calls it. In particular, it doesn't detect that a call comes from a handler. | G8 | Review |
