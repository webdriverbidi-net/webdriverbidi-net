# WebDriverBiDi.Logging

Microsoft.Extensions.Logging integration for the WebDriver BiDi .NET client library.

## Overview

This package provides `ILogger` support for WebDriver BiDi diagnostic events, enabling you to capture WebDriver BiDi EventSource events through the standard .NET logging infrastructure.

## Installation

```bash
dotnet add package WebDriverBiDi.Logging
```

## Quick Start

<!-- readme-csharp: docs/code/PackageReadmeSamples.cs#LoggingQuickStart -->
```csharp
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using WebDriverBiDi;

// Configure logging with WebDriverBiDi events
var services = new ServiceCollection();
services.AddLogging(builder =>
{
    builder.AddConsole();
    builder.AddWebDriverBiDi(); // Add WebDriverBiDi event logging
});

await using var serviceProvider = services.BuildServiceProvider();

// The bridge starts listening when the logging pipeline is built, which happens the first time
// ILoggerFactory (or an ILogger) is resolved. A generic or web host does this at startup.
_ = serviceProvider.GetRequiredService<ILoggerFactory>();

// Use WebDriverBiDi normally - events will be logged
await using var driver = new BiDiDriver();
await driver.StartAsync("ws://localhost:9222/session");
```

A `ServiceProvider` that is built but never resolved from logs nothing. Disposing the provider stops
the bridge.

Activation rides on an `ILoggerProvider` that `AddWebDriverBiDi` registers, so two shapes start nothing
and report no error: calling `ClearProviders()` *after* `AddWebDriverBiDi()`, which removes that provider
along with the rest; and replacing `ILoggerFactory` (Serilog's `UseSerilog()`, or `AddSerilog()` called on the
`IServiceCollection` with the default `writeToProviders: false`), because only the default factory constructs
registered providers. `AddSerilog()` called on the `ILoggingBuilder` adds a provider instead, and works. Call
`AddWebDriverBiDi()` after any `ClearProviders()`, and with a replaced factory resolve
`WebDriverBiDiEventSourceLogger` from the provider once at startup.

### What the Bridge Does Not Forward

The bridge forwards `WebDriverBiDiEventSource` events only. The driver's `OnLogMessage` event is a
separate channel: the library's own log messages, including every message exchanged with the remote end
at `Trace`, filtered by `driver.TransportConfiguration.LogLevel` rather than by the `EventLevel` passed to
`AddWebDriverBiDi`. To send them to an `ILogger` as well, observe the event:

<!-- readme-csharp: docs/code/PackageReadmeSamples.cs#LoggingOnLogMessage -->
```csharp
driver.OnLogMessage.AddObserver((LogMessageEventArgs e) =>
{
    LogLevel level = e.Level switch
    {
        WebDriverBiDiLogLevel.Trace => LogLevel.Trace,
        WebDriverBiDiLogLevel.Debug => LogLevel.Debug,
        WebDriverBiDiLogLevel.Info => LogLevel.Information,
        WebDriverBiDiLogLevel.Warn => LogLevel.Warning,
        WebDriverBiDiLogLevel.Error => LogLevel.Error,
        _ => LogLevel.Critical,
    };
    logger.Log(level, "{Component}: {Message}", e.ComponentName, e.Message);
});
```

## Configuration

### Default Configuration

By default, events at `EventLevel.Informational` and above are captured:

<!-- readme-csharp: docs/code/PackageReadmeSamples.cs#LoggingDefaultConfiguration -->
```csharp
services.AddLogging(builder => builder.AddWebDriverBiDi());
```

### Custom Event Level

Specify a minimum event level to capture:

<!-- readme-csharp: docs/code/PackageReadmeSamples.cs#LoggingCustomEventLevel -->
```csharp
using System.Diagnostics.Tracing;
using Microsoft.Extensions.Logging;

services.AddLogging(builder =>
{
    builder.AddWebDriverBiDi(EventLevel.Verbose); // Raise verbose events as well...
    builder.SetMinimumLevel(LogLevel.Debug);      // ...and let them through: they are logged at Debug
});
```

Two filters apply, one after the other. The `EventLevel` decides which events are raised and forwarded at
all; the logger's own level for the category then decides which of those are written. Verbose events are
logged at `Debug`, which the default `Information` minimum filters out, so capturing them takes both
`EventLevel.Verbose` and a `Debug` (or lower) level for the category.

Call `AddWebDriverBiDi` once. The listener is registered with `TryAddSingleton`, so the first call on a
given service collection wins; a later call is silently ignored, and the level from the first call remains
in force. Pass the level you want on that first call.

## Event Level Mapping

WebDriver BiDi EventSource levels are mapped to ILogger levels as follows:

| EventSource Level | ILogger Level |
|-------------------|---------------|
| `LogAlways` | `Information` |
| `Verbose` | `Debug` |
| `Informational` | `Information` |
| `Warning` | `Warning` |
| `Error` | `Error` |
| `Critical` | `Critical` |
| anything else | `Trace` |

As the `minimumLevel` argument, `LogAlways` means "capture every event whatever its level"; as an event's own
level it maps to `Information`.

## Structured Logging

Events are logged with structured properties, enabling rich filtering and querying:

<!-- inline-csharp: an annotated illustration of one logged event's message, format string and properties; it is comments only and compiles to nothing -->
```csharp
// A CommandCompleted event is logged with:
//   message:          [7f3a.../b21c...] Command 1 (session.status) completed in 42ms
//   {OriginalFormat}: [{connectionId}/{sessionId}] Command {commandId} ({method}) completed in {elapsedMilliseconds}ms
//   properties:       EventId=7, EventName=CommandCompleted, EventSource=WebDriverBiDi,
//                     connectionId=7f3a..., sessionId=b21c..., commandId=1,
//                     method=session.status, elapsedMilliseconds=42
//
// Every event except AsyncHandlerTaskCount begins with connectionId and sessionId, so two drivers
// running in one process can be told apart.
```

Structured logging providers (Application Insights, Serilog, etc.) can capture these properties for powerful diagnostics.

## Filtering

Use standard ILogger filtering to control which events are logged:

<!-- readme-csharp: docs/code/PackageReadmeSamples.cs#LoggingFiltering -->
```csharp
services.AddLogging(builder =>
{
    builder.AddConsole();
    builder.AddWebDriverBiDi();
    builder.AddFilter("WebDriverBiDi.Logging.WebDriverBiDiEventSourceLogger", LogLevel.Information); // Only Info and above
});
```

Or use configuration:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "WebDriverBiDi.Logging.WebDriverBiDiEventSourceLogger": "Debug"
    }
  }
}
```

A category level can only narrow what the `EventLevel` raised: `"Debug"` shows verbose events only when the
bridge was registered with `AddWebDriverBiDi(EventLevel.Verbose)`.

## Usage Examples

### ASP.NET Core

<!-- readme-csharp: docs/code/PackageReadmeSamples.cs#LoggingAspNetCore -->
```csharp
var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddWebDriverBiDi();
var app = builder.Build();
```

### Console Application

<!-- readme-csharp: docs/code/PackageReadmeSamples.cs#LoggingConsoleApplication -->
```csharp
using System.Diagnostics.Tracing;
using Microsoft.Extensions.Logging;

using ILoggerFactory factory = LoggerFactory.Create(builder =>
{
    builder.AddConsole();
    builder.AddWebDriverBiDi(EventLevel.Verbose);
    builder.SetMinimumLevel(LogLevel.Debug);
});
```

For comprehensive examples including Serilog, Application Insights, custom filtering, and performance monitoring, see the [Observability Documentation](https://github.com/webdriverbidi-net/webdriverbidi-net/blob/main/docs/articles/advanced/observability.md#integration-with-microsoftextensionslogging).

## Available Events

WebDriverBiDi emits 22 events:
- **Connection lifecycle**: `ConnectionOpening`, `ConnectionOpened`, `ConnectionClosing`, `ConnectionClosed`, `ConnectionError`
- **Command execution**: `CommandSending`, `CommandSendFailed`, `CommandCompleted`, `CommandTimeout`, `CommandError`, `CanceledCommandResponseDiscarded`
- **Event handling**: `EventReceived`, `EventHandlerError`, `AsyncHandlerTaskCount`
- **Protocol processing**: `UnknownMessageReceived`, `ProtocolError`
- **Transport lifecycle**: `TransportStarted`, `TransportStopped`
- **Registration**: `CustomModuleRegistered`, `CustomEventRegistered`
- **Counters**: `PendingCommandCount`, `MessageStatistics`

See the [observability documentation](https://github.com/webdriverbidi-net/webdriverbidi-net/blob/main/docs/articles/advanced/observability.md) for complete event reference.

## Native AOT

When publishing with `PublishAot`, the ILCompiler sets `EventSourceSupport` to `false` by default. That
makes `EventSource.IsEnabled()` permanently false, so the library raises no diagnostic events and this
bridge forwards nothing to `ILogger`. Nothing throws and nothing is written to explain the silence.
The Web SDK (`Microsoft.NET.Sdk.Web`) sets it to `true` when the property is empty, so an ASP.NET Core application already has it; every other SDK needs the opt-in. Opt back in from your project file:

```xml
<PropertyGroup>
  <PublishAot>true</PublishAot>
  <EventSourceSupport>true</EventSourceSupport>
</PropertyGroup>
```

This affects Native AOT publishing only; a normal build, including a trimmed one, is unaffected.

## Performance

The EventSource bridge has minimal overhead:
- Events are only processed when logging is enabled
- Structured properties are created on-demand
- The bridge allocates nothing for an event the target logger has filtered off; the EventSource's own
  per-event cost still applies at the subscribed level, because the listener is subscribed at that
  level and the `ILogger.IsEnabled` check runs after the event has been raised
- Thread-safe and async-friendly

## See Also

- [WebDriverBiDi Package](https://www.nuget.org/packages/WebDriverBiDi)
- [Observability Documentation](https://github.com/webdriverbidi-net/webdriverbidi-net/blob/main/docs/articles/advanced/observability.md)
- [Microsoft.Extensions.Logging Documentation](https://docs.microsoft.com/en-us/dotnet/core/extensions/logging)
