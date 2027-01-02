# Events Specification

**Status:** draft. The code does not meet all of it yet.

This document covers how events reach user code: observers and their handlers, what becomes of a handler's failure, captured
tasks, data collectors, and the `IObservable<T>` adapter. Which messages become events, and in what order, belongs to the
[transport specification](transport.md).

## Terms

- **Event:** an `ObservableEvent<T>`, a source of notifications of one kind.
- **Observer:** one registration of a handler with an event.
- **Handler:** the user's function. A **waited-for** handler is one added with `RunHandlerSynchronously`, the default. A
  **detached** one is added with `RunHandlerAsynchronously`.
- **Call:** one run of a handler for one occurrence of an event.
- **Collector:** an `EventDataCollector<T>`, which stores occurrences instead of running a handler.
- **Error path:** the way a handler's failure is reported, as [Failures of handlers](#failures-of-handlers) defines.

## Kinds of event

| Kind | Events | Raised by |
|---|---|---|
| Message events | The events of modules, `OnEventReceived`, `OnUnexpectedErrorReceived`, `OnUnknownMessageReceived` | The processing of a received message |
| End events | `OnDisconnected` (`OnTransportDisconnected` on the driver), `OnConnectionLost` | The end of the session |
| Diagnostic events | `OnLogMessage`, `OnEventHandlerErrorOccurred` | The diagnostic queue, to which any operation can add |

## Adding and removing observers

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| E-1 | Observers and collectors can be added and removed at any time, from any thread, including from a handler. Doing so never waits for a handler. | G1 | Test |
| E-2 | An observer added or removed while an event is being raised takes effect from the next occurrence. Once a removal has returned, no later occurrence reaches the handler. | G4 | Test |
| E-3 | Removing or disposing an observer or a collector more than once does nothing. | G2 | Test |
| E-4 | An event that limits its observers rejects one too many with `WebDriverBiDiException`, and keeps those it has. | G3 | Test |
| E-5 | An event without observers is raised to nobody. Its message has been processed, and isn't reported as discarded. | G4 | Test |

## Calling handlers

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| E-6 | Each occurrence is passed first to the collectors and then to the observers, in each case in the order they were added. | G8 | Test |
| E-7 | The library waits for each waited-for handler, including the task it returns, before it calls the next one or processes the next message. T-30 sets the limit when the session ends. | G4 | Test |
| E-8 | The library doesn't wait for the task of a detached handler. Calls of it can overlap, and can finish in any order. | G1 | Test |
| E-9 | A detached `Func<T, Task>` handler starts where the event is raised, so its calls begin in order, and whatever it does before its first incomplete `await` holds up the library. A detached `Action<T>` handler runs entirely on the thread pool. | G1 | Test |
| E-10 | For a message event, the observers of the module's event are called before those of `OnEventReceived`. A failure of the first doesn't prevent the second. | G4 | Test |
| E-11 | Occurrences of a message event are raised one at a time, in the order of their messages (T-25). Those of diagnostic events follow E-46 to E-50. | G4 | Test |
| E-12 | Every observer of an occurrence receives the same arguments object. It is safe to read from any thread, and nothing a handler can do to it affects the library. | G7 | Test, review |
| E-13 | No handler is called while the library holds something that another operation needs (T-49). | G1 | Review |

What a handler may wait for is set out in [Event handlers](supported-use.md#event-handlers), and enforced by T-26 and
T-50.

### Diagnostic events

Handlers of diagnostic events are called from a queue of their own, so that no operation ever depends on them.

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| E-46 | An operation that logs, or that reports a handler's failure, adds to the queue and goes on. It never waits for the handlers, and any number of occurrences can be waiting. | G1 | Test, review |
| E-47 | The queue delivers one occurrence at a time, in the order they were added, whichever diagnostic event or component they come from. A waited-for handler holds up only the queue. | G8 | Test |
| E-48 | A handler of a diagnostic event can send commands and wait for their results. If it waits for the end of its own session, it waits until the limit of E-50. | G1 | Test |
| E-49 | A log message below the chosen level is never built or added. One that is added carries the time at which it was logged, not delivered. | G8 | Test |
| E-50 | A stop or a disposal waits for what was added before the session was over to be delivered, for at most one more `ShutdownTimeout`. What is left then, or is added later, is still delivered, but nobody waits for it. | G1, G5 | Test |

## Failures of handlers

A handler fails if it throws, if the task it returns fails or is canceled, or if it returns no task at all.

The error path is the same for every handler: the failure is added to the queue as an `OnEventHandlerErrorOccurred`, with the event, the
observer and the exception, and is then treated as `EventHandlerExceptionBehavior` says.

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| E-14 | A failure never reaches the operation that raised the event, and never prevents other observers from being called. | G2 | Test |
| E-15 | Every failure takes the error path exactly once, unless a caller has received it through a captured task. | G5 | Test |
| E-16 | It makes no difference to E-15 how soon a detached handler fails, or whether it throws before it returns a task. | G5 | Test |
| E-17 | A failure of a handler of a diagnostic event is never raised or logged to that handler. If another handler fails while being told of it, that second failure is treated as `EventHandlerExceptionBehavior` says, but is neither raised nor logged, so failures can't set each other off. | G2 | Test |
| E-18 | No failure ends as an unobserved task exception. | G2 | Test |
| E-19 | A collector's filter that throws fails like a waited-for handler, and the occurrence isn't collected. | G2 | Test |
| E-20 | Once the session is over, a failure is still raised as `OnEventHandlerErrorOccurred`, and is then logged at `Warn` level, whatever `EventHandlerExceptionBehavior` says. This always applies to the handlers of end events. | G5 | Test |

## Captured tasks

Between `StartCapturingTasks` and the end of the capture, an observer keeps the task of each call, for a caller to wait for.

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| E-21 | A call is captured if it begins during the capture. It belongs to that capture, even if it ends after another one has started. | G4 | Test |
| E-22 | The call of a waited-for handler is captured whether it succeeds or fails. | G3, G5 | Test |
| E-23 | An observer has one capture at a time. Starting another throws `WebDriverBiDiException`. | G3 | Test |
| E-24 | Whoever receives a captured task owns its failure. A captured task that reaches nobody is given back, and its failure takes the error path. | G5 | Test |
| E-25 | A wait returns as soon as it has the number of tasks it asked for, and ends the capture if no other wait is using it. Otherwise it returns what it has when its time is up. | G1 | Test |
| E-26 | Concurrent waits take turns. No task is given to two callers, and none is skipped. | G4 | Test |
| E-27 | `WaitForCapturedTasksCompleteAsync` has one time limit for the arrival of the tasks and their completion. It throws the first failure in the order of arrival, and the others take the error path. | G1, G5 | Test |
| E-28 | A wait that is canceled throws `OperationCanceledException`. One whose observer is disposed throws `ObjectDisposedException`. Both end at once, and give back the tasks they had taken. | G1, G5 | Test |
| E-29 | `TakeCapturedTasks` never waits. If another call is waiting for tasks, it returns none, because they belong to that call. | G1 | Test |

## Collectors

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| E-30 | A collector stores every occurrence raised while it is attached that its filter accepts, in order, without a limit on their number. | G4 | Test |
| E-31 | Each stored occurrence is given out once, by `TakeCollectedEventData` or by `Events`. | G4 | Test |
| E-32 | `TakeCollectedEventData` never waits. It returns what has been stored so far. | G1 | Test |
| E-33 | `Events` gives out occurrences as they arrive. Once the collector is disposed, it gives out those still stored, and ends. | G4 | Test |
| E-34 | An occurrence is stored before any handler of the same event is called, so a handler can signal that it has arrived. | G4 | Test |

## `IObservable<T>`

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| E-35 | Each subscription has its own collector. `OnNext` is called for one occurrence at a time, in order, away from the processing of messages, so a slow subscriber holds up nobody. | G1 | Test |
| E-36 | After `OnCompleted` or `OnError`, nothing more is called, and only one of them is ever called. | G3 | Test |
| E-37 | If `OnNext` throws, the subscription ends, and `OnError` is called with the exception. | G2 | Test |
| E-38 | An exception from `OnError` or `OnCompleted` takes the error path. | G2, G5 | Test |
| E-39 | `CompletionTask` completes once the last call to the subscriber has returned, and never fails. | G3 | Test |

## The end of the session

A driver serves one session, so once it is over, no message event can occur again.

| Rule | Statement | Supports | Checked by |
|---|---|---|---|
| E-40 | Once the session is over and its last message event has been raised, every wait for more message events ends. `Events` gives out what is stored and ends, a subscription calls `OnCompleted`, and a wait for captured tasks returns what it has, as it does when its time is up. | G1 | Test |
| E-41 | The same applies to end events once they have been raised. Diagnostic events can still occur, so waits for them go on until they are disposed. | G1 | Test |
| E-42 | What was collected or captured before the end can still be read after it, until the collector or observer is disposed. | G4 | Test |
| E-43 | An observer added after the end is accepted, and is never called. A collector or subscription added to a message event then ends at once. | G1 | Test |
| E-44 | The end of the session doesn't cancel or wait for detached handlers. Their failures are reported as E-20 says. | G5 | Test |
| E-45 | The rules for message events apply equally to the events of custom modules. | G8 | Test |

Every wait here has a limit given by its caller, or ends with the session or by disposal. Zero and infinite limits follow
[T-47](transport.md#limits).
