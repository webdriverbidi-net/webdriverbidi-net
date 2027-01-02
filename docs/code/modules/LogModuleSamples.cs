// <copyright file="LogModuleSamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/modules/log.md

namespace WebDriverBiDi.Docs.Code.Modules;

using System.Collections.Generic;
using System.Linq;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Log;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;

/// <summary>
/// Snippets for Log module documentation. Compiled at build time to prevent API drift.
/// </summary>
public static class LogModuleSamples
{
    /// <summary>
    /// Accessing the module.
    /// </summary>
    public static void AccessingModule(BiDiDriver driver)
    {
        #region AccessingModule
        LogModule log = driver.Log;
        #endregion
    }

    /// <summary>
    /// Basic log monitoring with subscribe.
    /// </summary>
    public static async Task BasicLogMonitoring(BiDiDriver driver, string contextId)
    {
        #region BasicLogMonitoring
        // Add observer
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            Console.WriteLine($"[{e.Level}] {e.Text}");
        });

        // Subscribe to events
        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Navigate - console logs will be captured
        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com"));
        #endregion
    }

    /// <summary>
    /// Log entry properties.
    /// </summary>
    public static void LogEntryProperties(BiDiDriver driver)
    {
        #region LogEntryProperties
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            Console.WriteLine($"Level: {e.Level}");          // Error, Warn, Info, Debug
            Console.WriteLine($"Text: {e.Text}");            // Log message
            Console.WriteLine($"Timestamp: {e.Timestamp}");  // When logged
            Console.WriteLine($"Type: {e.Type}");            // "console", "javascript"

            // Source is always present; its BrowsingContextId may be null for
            // realms not attached to a browsing context.
            Console.WriteLine($"Source: {e.Source.RealmId}");
            Console.WriteLine($"Context: {e.Source.BrowsingContextId}");

            if (e.StackTrace != null)
            {
                Console.WriteLine("Stack trace:");
                foreach (StackFrame frame in e.StackTrace.CallFrames)
                {
                    Console.WriteLine($"  {frame.FunctionName} at {frame.Url}:{frame.LineNumber}");
                }
            }
        });
        #endregion
    }

    /// <summary>
    /// Monitor only errors.
    /// </summary>
    public static void MonitorOnlyErrors(BiDiDriver driver)
    {
        #region MonitorOnlyErrors
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            if (e.Level == LogLevel.Error)
            {
                Console.WriteLine($"ERROR: {e.Text}");

                if (e.StackTrace != null)
                {
                    foreach (StackFrame frame in e.StackTrace.CallFrames)
                    {
                        Console.WriteLine($"  at {frame.Url}:{frame.LineNumber}:{frame.ColumnNumber}");
                    }
                }
            }
        });
        #endregion
    }

    /// <summary>
    /// Monitor warnings and errors.
    /// </summary>
    public static void MonitorWarningsAndErrors(BiDiDriver driver)
    {
        #region MonitorWarningsandErrors
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            if (e.Level == LogLevel.Error || e.Level == LogLevel.Warn)
            {
                Console.WriteLine($"[{e.Level}] {e.Text}");
            }
        });
        #endregion
    }

    /// <summary>
    /// Console logs from console.log, console.error, etc.
    /// </summary>
    public static void ConsoleLogs(BiDiDriver driver)
    {
        #region ConsoleLogs
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            if (e is ConsoleEntryAddedEventArgs consoleEntry)
            {
                Console.WriteLine($"Console method: {consoleEntry.Method}");  // log, error, warn, etc.
                Console.WriteLine($"Args: {consoleEntry.Arguments.Count}");

                foreach (RemoteValue arg in consoleEntry.Arguments)
                {
                    Console.WriteLine($"  Type: {arg.Type}");
                    Console.WriteLine($"  Value: {(arg as ValueHoldingRemoteValue)?.ValueObject ?? "null"}");
                }
            }
        });
        #endregion
    }

    /// <summary>
    /// JavaScript errors (uncaught exceptions).
    /// </summary>
    public static void JavaScriptErrors(BiDiDriver driver)
    {
        #region JavaScriptErrors
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            if (e is JavaScriptEntryAddedEventArgs && e.Level == LogLevel.Error)
            {
                Console.WriteLine($"JavaScript Error: {e.Text}");
            }
        });
        #endregion
    }

    /// <summary>
    /// Collect all logs.
    /// </summary>
    public static async Task CollectAllLogs(BiDiDriver driver)
    {
        #region CollectAllLogs
        using EventDataCollector<EntryAddedEventArgs> logCollector = driver.Log.OnEntryAdded.AddDataCollector();

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Perform actions...

        // Later, analyze the logs collected so far
        IReadOnlyList<EntryAddedEventArgs> logs = logCollector.TakeCollectedEventData();
        int errorCount = logs.Count(l => l.Level == LogLevel.Error);
        int warnCount = logs.Count(l => l.Level == LogLevel.Warn);

        Console.WriteLine($"Errors: {errorCount}, Warnings: {warnCount}");
        #endregion
    }

    /// <summary>
    /// Fail on JavaScript errors.
    /// </summary>
    public static async Task FailOnJavaScriptErrors(
        BiDiDriver driver,
        string contextId)
    {
        #region FailonJavaScriptErrors
        bool hasErrors = false;

        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            if (e is JavaScriptEntryAddedEventArgs && e.Level == LogLevel.Error)
            {
                hasErrors = true;
                Console.WriteLine($"JavaScript error detected: {e.Text}");
            }
        });

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Perform test actions. Without a wait, the navigation could end before the page's scripts have run.
        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com")
            { Wait = ReadinessState.Complete });

        if (hasErrors)
        {
            throw new Exception("Test failed due to JavaScript errors");
        }
        #endregion
    }

    /// <summary>
    /// Log to file.
    /// </summary>
    public static void LogToFile(BiDiDriver driver)
    {
        #region LogtoFile
        string logFilePath = "browser-console.log";

        // The handler's calls can overlap; without the lock, two of them could open the file at once and lose a line.
        SemaphoreSlim fileLock = new SemaphoreSlim(1, 1);

        driver.Log.OnEntryAdded.AddObserver(async (EntryAddedEventArgs e) =>
        {
            string logLine = $"{e.Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{e.Level}] {e.Text}\n";
            await fileLock.WaitAsync();
            try
            {
                await File.AppendAllTextAsync(logFilePath, logLine);
            }
            finally
            {
                fileLock.Release();
            }
        },
        ObservableEventHandlerOptions.RunHandlerAsynchronously);
        #endregion
    }
}
