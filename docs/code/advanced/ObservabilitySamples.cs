// <copyright file="ObservabilitySamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/advanced/observability.md

#pragma warning disable CS1591, CS0169, CS0649

namespace WebDriverBiDi.Docs.Code.Advanced;

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Trace;
using WebDriverBiDi;

/// <summary>
/// Snippets for observability documentation. Compiled at build time to prevent API drift.
/// </summary>
public static class ObservabilitySamples
{
    /// <summary>
    /// Console logging with EventListener.
    /// </summary>
    public static async Task ConsoleLogging()
    {
        #region ConsoleLogging
        // Create a simple console event listener (see ObservabilityConsoleEventListener above)
        using var listener = new ObservabilityConsoleEventListener();

        // Use WebDriverBiDi normally - events will be logged to console
        await using var driver = new BiDiDriver();
        await driver.StartAsync("ws://localhost:9515/session/YOUR-SESSION-ID");
        #endregion
    }

    /// <summary>
    /// Custom EventListener implementation.
    /// </summary>
    public static void CustomEventListenerUsage()
    {
        #region CustomEventListenerUsage
        // Usage
        using var listener = new MyEventListener();
        #endregion
    }

    /// <summary>
    /// Performance monitor - track command execution times.
    /// </summary>
    public static void PerformanceMonitorUsage()
    {
        using var monitor = new PerformanceMonitor();
        monitor.PrintStatistics();
    }

    /// <summary>
    /// Error tracker - monitor errors.
    /// </summary>
    public static void ErrorTrackerUsage()
    {
        using var tracker = new ErrorTracker();
    }

    /// <summary>
    /// Filter by event name - handle only CommandError.
    /// </summary>
    public static void FilterByEventName(EventWrittenEventArgs eventData)
    {
        #region FilterbyEventName
        if (eventData.EventName == "CommandError")
        {
            // Handle only command errors
        }
        #endregion
    }

    /// <summary>
    /// Resource management - dispose listener.
    /// </summary>
    public static void ResourceManagement()
    {
        #region ResourceManagement
        using var listener = new MyEventListener();
        #endregion
    }

    /// <summary>
    /// Resource management - try/finally.
    /// </summary>
    public static void ResourceManagementTryFinally()
    {
        #region ResourceManagementTryFinally
        // or
        var listener = new MyEventListener();
        try
        {
            // use listener
        }
        finally
        {
            listener?.Dispose();
        }
        #endregion
    }

    /// <summary>
    /// Verify EventSource is enabled.
    /// </summary>
    public static void VerifyEventSourceEnabled()
    {
        #region VerifyEventSourceEnabled
        if (WebDriverBiDiEventSource.RaiseEvent.IsEnabled())
        {
            Console.WriteLine("EventSource is enabled");
        }
        #endregion
    }

    /// <summary>
    /// Check Verbose level enabled.
    /// </summary>
    public static void CheckVerboseEnabled()
    {
        #region CheckVerboseEnabled
        if (WebDriverBiDiEventSource.RaiseEvent.IsEnabled(EventLevel.Verbose, EventKeywords.None))
        {
            Console.WriteLine("Verbose events are enabled");
        }
        #endregion
    }

    /// <summary>
    /// Listener created before driver - correct order.
    /// </summary>
    public static async Task ListenerBeforeDriver()
    {
        #region ListenerBeforeDriver
        // CORRECT: Listener created first
        using var listener1 = new MyEventListener();
        await using var driver1 = new BiDiDriver();

        // INCORRECT: Listener created after driver
        await using var driver2 = new BiDiDriver();
        using var listener2 = new MyEventListener(); // May miss early events
        #endregion
    }

    /// <summary>
    /// Minimal registration of the WebDriverBiDi.Logging bridge.
    /// </summary>
    public static async Task LoggingQuickStart()
    {
        #region LoggingQuickStart
        var services = new ServiceCollection();
        services.AddLogging(builder =>
        {
            builder.AddConsole();
            builder.AddWebDriverBiDi();
        });

        await using var serviceProvider = services.BuildServiceProvider();

        // The bridge starts listening when the logging pipeline is built, which happens the first time
        // ILoggerFactory (or an ILogger) is resolved. A generic or web host does this at startup.
        _ = serviceProvider.GetRequiredService<ILoggerFactory>();

        await using var driver = new BiDiDriver();
        await driver.StartAsync("ws://localhost:9515/session/YOUR-SESSION-ID");
        #endregion
    }

    /// <summary>
    /// Forward the driver's OnLogMessage channel, which the logging bridge does not carry, to an ILogger.
    /// </summary>
    public static void ForwardLogMessagesToILogger(BiDiDriver driver, ILogger logger)
    {
        #region ForwardLogMessagesToILogger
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
        #endregion
    }

    /// <summary>
    /// Basic console application with Microsoft.Extensions.Logging and AddWebDriverBiDi.
    /// </summary>
    public static async Task LoggingBasicConsoleApplication()
    {
        #region BasicConsoleApplication
        // Setup dependency injection
        var services = new ServiceCollection();

        // Configure logging with WebDriverBiDi events
        services.AddLogging(builder =>
        {
            builder.AddConsole()
                .SetMinimumLevel(LogLevel.Debug);

            // Add WebDriverBiDi diagnostic event logging
            builder.AddWebDriverBiDi(EventLevel.Informational);
        });

        await using var serviceProvider = services.BuildServiceProvider();

        // The bridge starts listening when the logging pipeline is built, which happens the first time
        // ILoggerFactory (or an ILogger) is resolved. A generic or web host does this at startup.
        _ = serviceProvider.GetRequiredService<ILoggerFactory>();

        // Use WebDriverBiDi - events will be automatically logged
        await using var driver = new BiDiDriver();
        await driver.StartAsync("ws://localhost:9515/session/YOUR-SESSION-ID");

        // Logs will show:
        // Every message is prefixed with [connectionId/sessionId]. connectionId is Connection.Id, a GUID
        // assigned when the connection is created; sessionId identifies the transport session, a new GUID
        // for each connect, left empty on ConnectionOpening, which is raised before that session exists.
        // info: WebDriverBiDi.Logging.WebDriverBiDiEventSourceLogger[1]
        //       [3f2a9c81-5d64-4b0e-9a77-1c8e6b2d4f05/] Opening connection to ws://localhost:9515/session/YOUR-SESSION-ID
        // info: WebDriverBiDi.Logging.WebDriverBiDiEventSourceLogger[2]
        //       [3f2a9c81-5d64-4b0e-9a77-1c8e6b2d4f05/7b41e0d2-9c35-4a18-8f60-2d7e1b9a3c44] Connection opened to ws://localhost:9515/session/YOUR-SESSION-ID
        // info: WebDriverBiDi.Logging.WebDriverBiDiEventSourceLogger[17]
        //       [3f2a9c81-5d64-4b0e-9a77-1c8e6b2d4f05/7b41e0d2-9c35-4a18-8f60-2d7e1b9a3c44] Transport started

        await driver.Session.StatusAsync();

        // Logs will show:
        // info: WebDriverBiDi.Logging.WebDriverBiDiEventSourceLogger[7]
        //       [3f2a9c81-5d64-4b0e-9a77-1c8e6b2d4f05/7b41e0d2-9c35-4a18-8f60-2d7e1b9a3c44] Command 1 (session.status) completed in 42ms
        // (CommandSending is a Verbose-level event and is not emitted at EventLevel.Informational;
        //  TransportStarted is raised once, when the transport connects, and is already shown above)
        #endregion
    }

    /// <summary>
    /// ASP.NET Core web application with WebDriverBiDi logging.
    /// </summary>
    public static WebApplication LoggingAspNetCoreWebApplication(string[] args)
    {
        #region ASPNETCoreWebApplication
        var builder = WebApplication.CreateBuilder(args);

        // Add WebDriverBiDi event logging to the ASP.NET Core logging pipeline
        builder.Logging.AddWebDriverBiDi(EventLevel.Informational);

        // Configure services
        builder.Services.AddScoped<IBrowserAutomationService, BrowserAutomationService>();

        var app = builder.Build();

        app.MapGet("/test", async (IBrowserAutomationService automation) =>
        {
            // WebDriverBiDi events will be logged through the ASP.NET Core logging infrastructure
            var result = await automation.RunTestAsync();
            return Results.Ok(result);
        });

        app.Run();
        #endregion
        return app;
    }

    /// <summary>
    /// Application Insights with AddWebDriverBiDi.
    /// </summary>
    public static void LoggingWithApplicationInsights()
    {
        #region ApplicationInsights
        var services = new ServiceCollection();

        // Add Application Insights, which also registers itself as a logging provider
        services.AddApplicationInsightsTelemetry(options =>
            options.ConnectionString = "InstrumentationKey=00000000-0000-0000-0000-000000000000");

        // Configure logging with WebDriverBiDi events
        services.AddLogging(builder =>
        {
            builder.AddWebDriverBiDi(EventLevel.Informational);
        });

        using var serviceProvider = services.BuildServiceProvider();

        // The bridge starts listening when the logging pipeline is built, which happens the first time
        // ILoggerFactory (or an ILogger) is resolved. A generic or web host does this at startup.
        _ = serviceProvider.GetRequiredService<ILoggerFactory>();

        // WebDriverBiDi events will be sent to Application Insights with structured properties
        // allowing you to query and analyze automation telemetry
        #endregion
    }

    /// <summary>
    /// Filtering by event level - Warning and Error only.
    /// </summary>
    public static void LoggingFilterByEventLevel(ServiceCollection services, ILoggingBuilder builder)
    {
        #region FilterbyEventLevel
        services.AddLogging(builder =>
        {
            builder.AddConsole();

            // Only capture Warning and Error events
            builder.AddWebDriverBiDi(EventLevel.Warning);

            // Or use ILogger filtering
            builder.AddFilter("WebDriverBiDi.Logging", LogLevel.Warning);
        });
        #endregion
    }

    /// <summary>
    /// Configuration-based setup - AddWebDriverBiDi respects appsettings.json.
    /// </summary>
    public static WebApplication LoggingConfigurationBasedSetup(string[] args)
    {
        #region Configuration-basedSetup
        var builder = WebApplication.CreateBuilder(args);

        // Configuration is loaded from appsettings.json
        // Verbose events are raised so that the Debug level appsettings.json sets for the category can show them
        builder.Logging.AddWebDriverBiDi(EventLevel.Verbose);

        var app = builder.Build();
        #endregion
        return app;
    }

    /// <summary>
    /// Custom event processing - register CustomWebDriverEventListener.
    /// </summary>
    public static WebApplication LoggingCustomEventProcessingRegistration(string[] args)
    {
        #region RegisterCustomEventListener
        var builder = WebApplication.CreateBuilder(args);

        // Register as singleton
        builder.Services.AddSingleton(sp =>
        {
            var logger = sp.GetRequiredService<ILogger<CustomWebDriverEventListener>>();
            return new CustomWebDriverEventListener(logger);
        });

        var app = builder.Build();

        // Nothing else asks for the listener, so create it now; it receives no events until it exists
        app.Services.GetRequiredService<CustomWebDriverEventListener>();
        #endregion
        return app;
    }

    /// <summary>
    /// OpenTelemetry integration for distributed tracing.
    /// </summary>
    public static void OpenTelemetryIntegration()
    {
        #region OpenTelemetryIntegration
        // WebDriverBiDi emits EventSource events, not System.Diagnostics activities, so there is
        // nothing for AddSource("WebDriverBiDi") to collect. Bridge the events into an
        // ActivitySource owned by your application with an EventListener, and subscribe to that.
        ActivitySource activitySource = new ActivitySource("MyApp.WebDriverBiDi");
        using ObservabilityActivityBridge bridge = new ObservabilityActivityBridge(activitySource);

        var tracerProvider = Sdk.CreateTracerProviderBuilder()
            .AddSource("MyApp.WebDriverBiDi")
            .AddConsoleExporter()
            .Build();

        // Now use WebDriverBiDi - each diagnostic event is recorded as an activity
        #endregion
    }
}

internal class BrowserAutomationService : IBrowserAutomationService
{
    public Task<bool> RunTestAsync()
    {
        throw new NotImplementedException();
    }
}

internal interface IBrowserAutomationService
{
    Task<bool> RunTestAsync();
}


/// <summary>
/// Simple console event listener for WebDriverBiDi.
/// </summary>
#region ConsoleEventListener
public class ObservabilityConsoleEventListener : EventListener
{
    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "WebDriverBiDi")
        {
            EnableEvents(source, EventLevel.Informational);
        }
    }

    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        Console.WriteLine($"[{eventData.Level}] {eventData.EventName}");
    }
}
#endregion

/// <summary>
/// Custom EventListener with structured payload logging.
/// </summary>
#region CustomEventListener
public class MyEventListener : EventListener
{
    protected override void OnEventSourceCreated(EventSource source)
    {
        // Enable WebDriverBiDi events at Informational level
        if (source.Name == "WebDriverBiDi")
        {
            EnableEvents(source, EventLevel.Informational);
        }
    }

    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        Console.WriteLine($"[{eventData.Level}] {eventData.EventName}");

        // Access structured payload
        if (eventData.PayloadNames != null)
        {
            for (int i = 0; i < eventData.PayloadNames.Count; i++)
            {
                Console.WriteLine($"  {eventData.PayloadNames[i]}: {eventData.Payload?[i]}");
            }
        }
    }
}
#endregion

/// <summary>
/// Performance monitor - track command execution times.
/// </summary>
#region PerformanceMonitor
public class PerformanceMonitor : EventListener
{
    // OnEventWritten runs on whichever thread raises the event, so calls can overlap.
    private readonly object timingsLock = new();
    private readonly Dictionary<string, List<long>> timings = new();

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "WebDriverBiDi")
        {
            EnableEvents(source, EventLevel.Informational);
        }
    }

    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        if (eventData.EventName == "CommandCompleted")
        {
            // Payload is [connectionId, sessionId, commandId, method, elapsedMilliseconds].
            string method = eventData.Payload?[3]?.ToString() ?? "unknown";
            long elapsed = Convert.ToInt64(eventData.Payload?[4]);

            lock (timingsLock)
            {
                if (!timings.ContainsKey(method))
                {
                    timings[method] = new List<long>();
                }

                timings[method].Add(elapsed);
            }

            // Alert on slow commands
            if (elapsed > 1000)
            {
                Console.WriteLine($"SLOW: {method} took {elapsed}ms");
            }
        }
    }

    public void PrintStatistics()
    {
        lock (timingsLock)
        {
            foreach (var kvp in timings.OrderByDescending(x => x.Value.Average()))
            {
                Console.WriteLine($"{kvp.Key}: avg={kvp.Value.Average():F2}ms, max={kvp.Value.Max()}ms");
            }
        }
    }
}
#endregion

/// <summary>
/// Error tracker - monitor errors for debugging.
/// </summary>
#region ErrorTracker
public class ErrorTracker : EventListener
{
    // OnEventWritten runs on whichever thread raises the event, so calls can overlap.
    private readonly object errorsLock = new();
    private readonly List<string> recentErrors = new();
    private int errorCount = 0;

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "WebDriverBiDi")
        {
            EnableEvents(source, EventLevel.Warning); // Warning and above
        }
    }

    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        if (eventData.Level == EventLevel.Error)
        {
            // Pair each payload name with its value; joining PayloadNames alone records the shape of
            // the event and none of its detail, so every error of a given kind looks identical.
            ReadOnlyCollection<string>? names = eventData.PayloadNames;
            ReadOnlyCollection<object?>? values = eventData.Payload;
            IEnumerable<string> payload = Enumerable.Range(0, Math.Min(names?.Count ?? 0, values?.Count ?? 0))
                .Select(index => $"{names![index]}={values![index]}");
            string error = $"{eventData.EventName}: {string.Join(", ", payload)}";
            int currentCount;
            lock (errorsLock)
            {
                currentCount = ++errorCount;
                recentErrors.Add(error);

                // Keep only last 100 errors
                if (recentErrors.Count > 100)
                {
                    recentErrors.RemoveAt(0);
                }
            }

            // Send to monitoring service
            if (currentCount % 10 == 0)
            {
                Console.WriteLine($"ALERT: {currentCount} errors occurred!");
            }
        }
    }
}
#endregion

/// <summary>
/// Custom EventListener with ILogger for custom event processing.
/// </summary>
#region CustomEventListenerwithILogger
public class CustomWebDriverEventListener : EventListener
{
    private readonly ILogger logger;

    public CustomWebDriverEventListener(ILogger logger)
    {
        this.logger = logger;
    }

    protected override void OnEventSourceCreated(EventSource eventSource)
    {
        if (eventSource.Name == "WebDriverBiDi")
        {
            EnableEvents(eventSource, EventLevel.Informational);
        }
    }

    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        // Custom processing here
        if (eventData.EventName == "CommandCompleted")
        {
            // Payload is [connectionId, sessionId, commandId, method, elapsedMilliseconds].
            long elapsedMs = Convert.ToInt64(eventData.Payload?[4]);
            if (elapsedMs > 1000)
            {
                logger.LogWarning("Slow command detected: {Method} took {ElapsedMs}ms",
                    eventData.Payload?[3], elapsedMs);
            }
        }
    }
}
#endregion

/// <summary>
/// Bridges WebDriverBiDi EventSource events into an ActivitySource so that OpenTelemetry can collect them.
/// </summary>
public class ObservabilityActivityBridge : EventListener
{
    private readonly ActivitySource activitySource;

    public ObservabilityActivityBridge(ActivitySource activitySource)
    {
        this.activitySource = activitySource;
    }

    protected override void OnEventSourceCreated(EventSource source)
    {
        if (source.Name == "WebDriverBiDi")
        {
            EnableEvents(source, EventLevel.Informational);
        }
    }

    protected override void OnEventWritten(EventWrittenEventArgs eventData)
    {
        using Activity? activity = this.activitySource.StartActivity(eventData.EventName ?? "WebDriverBiDi");
        if (activity is not null && eventData.PayloadNames is not null && eventData.Payload is not null)
        {
            for (int i = 0; i < eventData.PayloadNames.Count; i++)
            {
                activity.SetTag(eventData.PayloadNames[i], eventData.Payload[i]);
            }
        }
    }
}
