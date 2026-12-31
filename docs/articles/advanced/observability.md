# Observability and Diagnostics

WebDriverBiDi.NET provides comprehensive observability through `System.Diagnostics.Tracing.EventSource`, enabling you to monitor, troubleshoot, and optimize your WebDriver BiDi automation.

## Overview

The library emits structured diagnostic events that can be consumed by:

- **EventListener** - Custom in-process listeners for real-time monitoring
- **ETW (Event Tracing for Windows)** - Windows performance monitoring
- **EventPipe** - Cross-platform event collection and analysis
- **dotnet-trace** - CLI diagnostics tool for production troubleshooting
- **OpenTelemetry** - Distributed tracing and metrics collection
- **APM Tools** - Application Insights, Dynatrace, New Relic (via bridges)

**Key Benefits:**
- ✅ **Zero dependencies** - Uses only core .NET APIs
- ✅ **Low overhead** - Minimal performance impact when not actively listening
- ✅ **Production-ready** - Designed for high-throughput scenarios
- ✅ **Extensible** - Easy to integrate with existing logging infrastructure

## Quick Start

### Console Logging

The simplest way to see diagnostic events is a small `EventListener` that enables the `WebDriverBiDi` source and writes each event to the console:

[!code-csharp[Console Event Listener](../../code/advanced/ObservabilitySamples.cs#ConsoleEventListener)]

Create it before the driver so that it sees the source as soon as the library touches it:

[!code-csharp[Console Logging](../../code/advanced/ObservabilitySamples.cs#ConsoleLogging)]

### Custom EventListener

Create a custom listener for more control:

[!code-csharp[Custom EventListener](../../code/advanced/ObservabilitySamples.cs#CustomEventListener)]

[!code-csharp[Custom EventListener Usage](../../code/advanced/ObservabilitySamples.cs#CustomEventListenerUsage)]

## Event Levels

Choose the appropriate level based on your needs:

| Level | Use Case | Events Included |
|-------|----------|-----------------|
| **Critical** | Production alerts | Critical failures (none currently emitted) |
| **Error** | Error tracking | Command errors, protocol errors, connection errors |
| **Warning** | Operational monitoring | Command timeouts, commands that failed before transmission, event handler errors, unknown messages |
| **Informational** | General monitoring | Connection lifecycle, command completion, responses discarded for canceled commands, transport start/stop, custom registrations |
| **Verbose** | Development/debugging | All events including command sending, event receipt, statistics |

**Recommendation for Production:** Use `EventLevel.Informational` or `EventLevel.Warning` to balance observability with overhead.

## Available Events

The **ID** column is the numeric EventSource event ID, which the
[Microsoft.Extensions.Logging bridge](webdriverbidi-logging.md) surfaces as `EventId` on every forwarded
entry. IDs are stable; gaps in the sequence are events that existed in an earlier version and have since
been retired.

### Connection Lifecycle

| Event | ID | Level | Description | Payload |
|-------|---:|-------|-------------|---------|
| `ConnectionOpening` | 1 | Info | Connection is being established | `connectionId`, `sessionId`, `url` |
| `ConnectionOpened` | 2 | Info | Connection successfully established | `connectionId`, `sessionId`, `url` |
| `ConnectionClosing` | 3 | Info | Connection is being closed | `connectionId`, `sessionId`, `reason` |
| `ConnectionClosed` | 4 | Info | Connection fully closed | `connectionId`, `sessionId` |
| `ConnectionError` | 5 | Error | Connection error occurred | `connectionId`, `sessionId`, `errorMessage` |

Every session the transport opens is closed out the same way, however it ends: a session that raised
`ConnectionOpened` and `TransportStarted` always ends with exactly one `ConnectionClosed` and one
`TransportStopped`. A local stop raises `ConnectionClosing` first, with the termination reason, and raises the
closing pair even if the connection's own stop fails. A session the remote end closes, or that ends in a
connection error, raises no `ConnectionClosing`; its `TransportStopped` reason names the cause
(`"Remote end closed the connection"`, or `"Connection error: "` followed by the error). Application code that
needs to react to such a loss observes `driver.OnConnectionLost` (see
[OnConnectionLost](../events-observables.md#onconnectionlost)). A connect attempt that
fails after `ConnectionOpening` raises `ConnectionError` with the failure, and no `ConnectionOpened`.

Every event except `AsyncHandlerTaskCount` begins its payload with `connectionId` and `sessionId`, and its
rendered message with `[connectionId/sessionId]`, so a line identifies the driver it came from without
cross-referencing anything.

`connectionId` is `Connection.Id`, a GUID string assigned when the `Connection` is constructed and stable for
its lifetime, including across reconnects; read it from the connection object to correlate your own logging.
`sessionId` is a GUID assigned to each session the transport opens, so it changes on every reconnect and
distinguishes the work of one session from the next on the same connection. It is empty on `ConnectionOpening`,
which precedes the session it opens, on the module and event registration events, which are only legal while
the transport is disconnected, on the `ConnectionError` a `Connection` raises when an exception escapes its
receive loop, which the connection reports itself, and on events raised by a `Connection` used without a
`Transport`, which has no sessions. `AsyncHandlerTaskCount` carries neither: it is a process-wide counter shared
by every driver.

### Command Execution

| Event | ID | Level | Description | Payload |
|-------|---:|-------|-------------|---------|
| `CommandSending` | 6 | Verbose | Command being sent to remote end | `connectionId`, `sessionId`, `commandId`, `method` |
| `CommandCompleted` | 7 | Info | Command completed successfully | `connectionId`, `sessionId`, `commandId`, `method`, `elapsedMilliseconds` |
| `CommandTimeout` | 8 | Warning | Command timed out waiting for its response. A command that times out while still being sent raises this once the send finishes, unless its response has been processed by then, or `CommandSendFailed` if it never does. One that times out while waiting its turn, behind another send, a connect or a disconnect, raises neither, and only the caller sees the exception | `connectionId`, `sessionId`, `commandId`, `method`, `timeoutMilliseconds` |
| `CommandError` | 9 | Error | Command failed with an error response, or its response could not be deserialized. In the second case `errorCode` is `UnsetErrorCode` and `errorType` is `invalid response json`, or `invalid error json` for an error response | `connectionId`, `sessionId`, `commandId`, `method`, `errorCode`, `errorType`, `errorMessage` |
| `CommandSendFailed` | 22 | Warning | Command could not be transmitted to the remote end | `connectionId`, `sessionId`, `commandId`, `method`, `failureType`, `failureMessage`, `elapsedMilliseconds` |
| `CanceledCommandResponseDiscarded` | 24 | Info | A response arrived for a command the local end had already stopped waiting for (timed out, canceled, or pending at connection close) and was discarded | `connectionId`, `sessionId`, `commandId`, `method`, `reason`, `millisecondsSinceCancellation` |

### Event Handling

| Event | ID | Level | Description | Payload |
|-------|---:|-------|-------------|---------|
| `EventReceived` | 10 | Verbose | Protocol event received | `connectionId`, `sessionId`, `eventMethod` |
| `EventHandlerError` | 15 | Warning | User event handler threw exception | `connectionId`, `sessionId`, `eventMethod`, `errorMessage` |

### Protocol Processing

| Event | ID | Level | Description | Payload |
|-------|---:|-------|-------------|---------|
| `UnknownMessageReceived` | 13 | Warning | Message that is not valid JSON, or not a command response, error response or registered event | `connectionId`, `sessionId`, `messageType`, `messageLength` |
| `ProtocolError` | 14 | Error | Error response matching no pending command, or registered event, whose payload could not be deserialized, or a fault in the message processing loop | `connectionId`, `sessionId`, `errorMessage`, `messageSnippet` |

### Transport & Statistics

| Event | ID | Level | Description | Payload |
|-------|---:|-------|-------------|---------|
| `TransportStarted` | 17 | Info | Transport message processing started | `connectionId`, `sessionId` |
| `TransportStopped` | 18 | Info | Transport message processing stopped | `connectionId`, `sessionId`, `reason` |
| `PendingCommandCount` | 16 | Verbose | Current pending command count | `connectionId`, `sessionId`, `pendingCount` |
| `AsyncHandlerTaskCount` | 23 | Verbose | Number of in-flight asynchronous event handler tasks (see [Performance](performance.md#in-flight-async-handler-tasks-asynchandlertaskcount-eventsource-event)) | `inFlightCount` |
| `MessageStatistics` | 21 | Verbose | Message statistics for a session, raised when the session ends; `messagesSent` counts commands and `messagesReceived` command responses | `connectionId`, `sessionId`, `messagesSent`, `messagesReceived`, `eventsReceived`, `errorsReceived` |

### Module & Extensibility

| Event | ID | Level | Description | Payload |
|-------|---:|-------|-------------|---------|
| `CustomModuleRegistered` | 19 | Info | Custom module registered | `connectionId`, `sessionId`, `moduleName` |
| `CustomEventRegistered` | 20 | Info | Custom event type registered; for a registration by prefix, `eventName` is the prefix | `connectionId`, `sessionId`, `eventName`, `eventType` |

## Common Scenarios

### Performance Monitoring

Track command execution times to identify bottlenecks:

[!code-csharp[Performance Monitor](../../code/advanced/ObservabilitySamples.cs#PerformanceMonitor)]

### Error Tracking

Monitor errors for debugging and alerting:

[!code-csharp[Error Tracker](../../code/advanced/ObservabilitySamples.cs#ErrorTracker)]

### Integration with Microsoft.Extensions.Logging

For `ILogger` integration, use the **WebDriverBiDi.Logging** NuGet package:

```bash
dotnet add package WebDriverBiDi.Logging
```

This package bridges WebDriverBiDi EventSource events (not the driver's `OnLogMessage` messages; see [What the Bridge Does Not Forward](webdriverbidi-logging.md#what-the-bridge-does-not-forward)) to the standard .NET logging infrastructure, enabling integration with Application Insights, Serilog, and other logging providers. The `AddWebDriverBiDi()` extension method is available on `ILoggingBuilder` (in the `Microsoft.Extensions.Logging` namespace) once the package is referenced.

#### Basic Console Application

[!code-csharp[Basic Console Application](../../code/advanced/ObservabilitySamples.cs#BasicConsoleApplication)]

Logs will show connection lifecycle and command completion events (e.g., `ConnectionOpening`, `ConnectionOpened`, `CommandCompleted`); `CommandSending` is a Verbose-level event and appears only if you raise the minimum level to `EventLevel.Verbose`.

#### ASP.NET Core Web Application

[!code-csharp[ASP.NET Core Web Application](../../code/advanced/ObservabilitySamples.cs#ASPNETCoreWebApplication)]

Add your services (e.g., `IBrowserAutomationService`) and endpoints as needed. WebDriverBiDi events will be logged through the ASP.NET Core logging infrastructure.

#### With Serilog Structured Logging

[!code-csharp[Serilog Structured Logging](../../code/advanced/SerilogObservabilitySamples.cs#SerilogStructuredLogging)]

Serilog receives each event's message template, so it renders the message from the template and captures the payload values (e.g., `commandId`, `method`, `elapsedMilliseconds`) as structured properties.

#### With Application Insights

[!code-csharp[Application Insights](../../code/advanced/ObservabilitySamples.cs#ApplicationInsights)]

The sample uses the `Microsoft.ApplicationInsights.AspNetCore` package, version 3 or later; use the connection string of your own resource. Do not add the older `Microsoft.Extensions.Logging.ApplicationInsights` 2.x package or its `AddApplicationInsights()` call: it does not work with version 3, and the logger factory fails with a `TypeLoadException`.

WebDriverBiDi events will be sent to Application Insights with structured properties for querying and analysis.

#### Filtering by Event Level

[!code-csharp[Filter by Event Level](../../code/advanced/ObservabilitySamples.cs#FilterbyEventLevel)]

#### Configuration-based Setup

**appsettings.json:**
```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft": "Warning",
      "WebDriverBiDi.Logging.WebDriverBiDiEventSourceLogger": "Debug"
    },
    "Console": {
      "IncludeScopes": true
    }
  }
}
```

**Program.cs:**

[!code-csharp[Configuration-based Setup](../../code/advanced/ObservabilitySamples.cs#Configuration-basedSetup)]

#### Custom Event Processing

For scenarios requiring custom processing beyond standard logging:

[!code-csharp[Custom EventListener with ILogger](../../code/advanced/ObservabilitySamples.cs#CustomEventListenerwithILogger)]

The container creates a singleton only when something asks for it, so resolve the listener once at startup:

[!code-csharp[Register Custom EventListener](../../code/advanced/ObservabilitySamples.cs#RegisterCustomEventListener)]

See the [WebDriverBiDi.Logging package](webdriverbidi-logging.md) for details.

## CLI Tools

### Using dotnet-trace

Collect events from a running process without code changes:

```bash
# List running .NET processes
dotnet-trace ps

# Collect WebDriverBiDi events
dotnet-trace collect --process-id <pid> --providers WebDriverBiDi

# Collect at a specific event level (5=Verbose, 4=Info, 3=Warning, 2=Error). The provider format is
# name[:keywords[:level]], so the level comes after a keyword mask; every mask matches these events.
dotnet-trace collect --process-id <pid> --providers WebDriverBiDi:0xFFFFFFFFFFFFFFFF:4

# Convert to other formats
dotnet-trace convert trace.nettrace --format speedscope
```

### Using PerfView (Windows)

For Windows-specific ETW collection:

```bash
# Collect ETW events
PerfView.exe /OnlyProviders=*WebDriverBiDi collect

# Stop collection
# (Press 's' in PerfView window)

# View events
# Open .etl file in PerfView and navigate to Events view
```

## OpenTelemetry Integration

The library emits `EventSource` events only; it does not define a `System.Diagnostics.ActivitySource`, so subscribing OpenTelemetry to a source named `WebDriverBiDi` collects nothing. Bridge the events into an `ActivitySource` your application owns with an `EventListener`, and subscribe to that:

[!code-csharp[OpenTelemetry Integration](../../code/advanced/ObservabilitySamples.cs#OpenTelemetryIntegration)]

Requires: `OpenTelemetry`, `OpenTelemetry.Exporter.Console`.

## Best Practices

### Production Environments

1. **Use Informational or Warning Level**
   See `MyEventListener` and `PerformanceMonitor` in the samples—they use `EnableEvents(source, EventLevel.Informational)` in `OnEventSourceCreated`.

2. **Process Events Quickly**
   - `OnEventWritten` is called synchronously, on the thread that raises the event
   - Calls can overlap, so guard any state the listener keeps
   - Avoid blocking operations
   - Queue events for async processing if needed

3. **Filter by Event Name**

   [!code-csharp[Filter by Event Name](../../code/advanced/ObservabilitySamples.cs#FilterbyEventName)]

4. **Monitor Key Metrics**
   - Command latency (`CommandCompleted`)
   - Error rate (`CommandError`, `ProtocolError`)
   - Connection stability (`ConnectionError`)

### Development Environments

1. **Use Verbose Level**
   Use `EventLevel.Verbose` in `EnableEvents(source, EventLevel.Verbose)` within your EventListener's `OnEventSourceCreated`.

2. **Enable Detailed Payload Logging**
   - Log full payload for debugging
   - Use `eventData.PayloadNames` and `eventData.Payload`

3. **Combine with Existing Logging**
   - Bridge to your preferred logging framework
   - Maintain consistent log format

### Resource Management

Always dispose EventListener instances:

[!code-csharp[Resource Management](../../code/advanced/ObservabilitySamples.cs#ResourceManagement)]

[!code-csharp[Resource Management Try Finally](../../code/advanced/ObservabilitySamples.cs#ResourceManagementTryFinally)]

## Performance Considerations

- **Cheap when not enabled** - each event method checks `IsEnabled` before writing, so nothing is emitted without a listener. It is not allocation-free: a few call sites build their arguments first, such as the exception type name in `CommandSendFailed`
- **Low overhead** - Minimal impact even with Verbose logging
- **ETW optimized** - On Windows, uses highly optimized ETW infrastructure
- **Works with the standard logging pipeline** - the `WebDriverBiDi.Logging` bridge forwards events to `ILogger`, whose `Log` method is synchronous

**Overhead:**
- With no listener attached, event emission costs almost nothing: each event method returns before formatting or writing anything, and only the few call sites mentioned above build an argument first.
- With a listener attached, the per-event cost scales with the configured level and the amount of data captured, and is small relative to the network round-trips the events describe.

> The repository does not include a benchmark for EventSource emission, so specific per-event timings are intentionally not quoted here.

## Troubleshooting

### Events Not Appearing

1. Verify EventSource is enabled:

   [!code-csharp[Verify EventSource Enabled](../../code/advanced/ObservabilitySamples.cs#VerifyEventSourceEnabled)]

2. Check event level:

   [!code-csharp[Check Verbose Enabled](../../code/advanced/ObservabilitySamples.cs#CheckVerboseEnabled)]

3. Ensure listener is created before WebDriverBiDi use:

   [!code-csharp[Listener Before Driver](../../code/advanced/ObservabilitySamples.cs#ListenerBeforeDriver)]

4. If the application is published with Native AOT, enable EventSource support. The ILCompiler sets
   `EventSourceSupport` to `false` by default, which makes `EventSource.IsEnabled()` return false
   permanently: no events are emitted, no listener is ever called, and the
   [Microsoft.Extensions.Logging bridge](webdriverbidi-logging.md) produces nothing. Nothing throws and
   nothing is logged about it, so it presents exactly as "no events". The Web SDK (`Microsoft.NET.Sdk.Web`) sets it to `true` when the property is empty, so an ASP.NET Core application already has it; every other SDK needs the opt-in. Opt back in from
   the project file:

   ```xml
   <PropertyGroup>
     <PublishAot>true</PublishAot>
     <EventSourceSupport>true</EventSourceSupport>
   </PropertyGroup>
   ```

   This applies only to Native AOT publishing; a normal build, including a trimmed one, is unaffected.

### High Event Volume

If experiencing performance issues:

1. **Increase event level** (Info instead of Verbose)
2. **Filter specific events** in `OnEventWritten`
3. **Async processing** - Queue events for background processing
4. **Sampling** - Process only 1 in N events for high-frequency events

## See Also

- [Getting Started](../getting-started.md) - Basic library usage
- [Common Pitfalls](../common-pitfalls.md) - Avoiding common mistakes
- [Architecture](../architecture.md) - Understanding library structure
- [Microsoft EventSource Documentation](https://docs.microsoft.com/en-us/dotnet/api/system.diagnostics.tracing.eventsource)
- [OpenTelemetry .NET](https://opentelemetry.io/docs/instrumentation/net/)
