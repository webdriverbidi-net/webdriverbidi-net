// <copyright file="ConsoleMonitoringSamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/examples/console-monitoring.md

namespace WebDriverBiDi.Docs.Code.Examples;

using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Channels;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Log;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;

/// <summary>
/// Snippets for console monitoring documentation. Compiled at build time to prevent API drift.
/// </summary>
public static class ConsoleMonitoringSamples
{
    /// <summary>
    /// Basic console monitoring - trigger logs via Script.
    /// </summary>
    public static async Task BasicConsoleMonitoring()
    {
        #region BasicConsoleMonitoring
        string webSocketUrl = "ws://localhost:9515/session/YOUR-SESSION-ID";
        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

        try
        {
            await driver.StartAsync(webSocketUrl);
            Console.WriteLine("Connected to browser");

            // Set up console monitoring, and note when the last message has arrived
            TaskCompletionSource lastMessageReceived =
                new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
            {
                string timestamp = e.Timestamp.ToString("HH:mm:ss.fff");
                Console.WriteLine($"[{timestamp}] [{e.Level}] {e.Text}");
                if (e.Text == "Debug message")
                {
                    lastMessageReceived.TrySetResult();
                }
            });

            // Subscribe to log events
            SubscribeCommandParameters subscribe =
                new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
            await driver.Session.SubscribeAsync(subscribe);

            Console.WriteLine("Console monitoring enabled\n");

            // Get browsing context
            GetTreeCommandResult tree = await driver.BrowsingContext.GetTreeAsync(
                new GetTreeCommandParameters());
            string contextId = tree.ContextTree[0].BrowsingContextId;

            // Navigate to a page that has console logs
            Console.WriteLine("Navigating to page with console output...\n");
            await driver.BrowsingContext.NavigateAsync(
                new NavigateCommandParameters(contextId, "https://example.com")
                { Wait = ReadinessState.Complete });

            // Trigger some console logs via JavaScript
            Console.WriteLine("\nGenerating console messages...\n");

            await driver.Script.EvaluateAsync(
                new EvaluateCommandParameters(
                    "console.log('Info message')",
                    new ContextTarget(contextId),
                    false));

            await driver.Script.EvaluateAsync(
                new EvaluateCommandParameters(
                    "console.warn('Warning message')",
                    new ContextTarget(contextId),
                    false));

            await driver.Script.EvaluateAsync(
                new EvaluateCommandParameters(
                    "console.error('Error message')",
                    new ContextTarget(contextId),
                    false));

            await driver.Script.EvaluateAsync(
                new EvaluateCommandParameters(
                    "console.debug('Debug message')",
                    new ContextTarget(contextId),
                    false));

            // Wait for the last message to arrive
            await lastMessageReceived.Task.WaitAsync(TimeSpan.FromSeconds(10));

            Console.WriteLine("\n✓ Console monitoring complete");
            Console.WriteLine("\nPress any key to exit...");
            Console.ReadKey();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error: {ex.Message}");
        }
        finally
        {
            await driver.StopAsync();
        }
        #endregion
    }

    /// <summary>
    /// Error detection and reporting.
    /// </summary>
    public static async Task ErrorDetectionAndReporting(BiDiDriver driver)
    {
        #region ErrorDetectionandReporting
        // Track JavaScript errors. The handler runs on the thread that delivers messages, and may still
        // run while the results are read, so the collections must be thread-safe.
        ConcurrentQueue<EntryAddedEventArgs> errors = new ConcurrentQueue<EntryAddedEventArgs>();
        ConcurrentQueue<EntryAddedEventArgs> warnings = new ConcurrentQueue<EntryAddedEventArgs>();

        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            if (e.Level == LogLevel.Error)
            {
                errors.Enqueue(e);
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine($"❌ ERROR: {e.Text}");
                Console.ResetColor();

                if (e.StackTrace != null)
                {
                    Console.WriteLine("Stack trace:");
                    foreach (var frame in e.StackTrace.CallFrames)
                    {
                        Console.WriteLine($"  at {frame.FunctionName} ({frame.Url}:{frame.LineNumber}:{frame.ColumnNumber})");
                    }
                }
            }
            else if (e.Level == LogLevel.Warn)
            {
                warnings.Enqueue(e);
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"⚠️ WARNING: {e.Text}");
                Console.ResetColor();
            }
        });

        // Subscribe
        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Navigate and perform actions...

        // Report summary
        Console.WriteLine($"\n📊 Summary:");
        Console.WriteLine($"   Errors: {errors.Count}");
        Console.WriteLine($"   Warnings: {warnings.Count}");

        // Fail if there were errors
        if (errors.Count > 0)
        {
            Console.WriteLine("\n❌ Test failed due to JavaScript errors");
            Environment.Exit(1);
        }
        else
        {
            Console.WriteLine("\n✅ No JavaScript errors detected");
        }
        #endregion
    }

    /// <summary>
    /// Filter console logs by level.
    /// </summary>
    public static void FilterConsoleLogs(BiDiDriver driver)
    {
        #region FilterConsoleLogs
        // Only capture errors and warnings
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            if (e.Level == LogLevel.Error || e.Level == LogLevel.Warn)
            {
                Console.WriteLine($"[{e.Level}] {e.Text}");

                // Additional processing for errors/warnings. Source is always present;
                // the browsing context it names is not.
                if (e.Source.BrowsingContextId != null)
                {
                    Console.WriteLine($"  Context: {e.Source.BrowsingContextId}");
                }
            }
        });
        #endregion
    }

    /// <summary>
    /// Filter by console API calls using Method property.
    /// </summary>
    public static void FilterByConsoleApiCalls(BiDiDriver driver)
    {
        #region FilterbyConsoleAPICalls
        // Only capture console API calls (not JavaScript errors)
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            // Only a console API entry has Method and Arguments
            if (e is ConsoleEntryAddedEventArgs consoleEntry)
            {
                Console.WriteLine($"console.{consoleEntry.Method}() called");
                Console.WriteLine($"  Arguments: {consoleEntry.Arguments.Count}");

                foreach (var arg in consoleEntry.Arguments)
                {
                    // console.log() takes arguments of any type, so test the type instead of
                    // asserting it. As<StringRemoteValue>() throws on the first number,
                    // and under the default Ignore behavior the handler's output would vanish.
                    string value = arg switch
                    {
                        StringRemoteValue stringArg => stringArg.Value,
                        ValueHoldingRemoteValue holder => $"{holder.ValueObject}",
                        _ => $"({arg.Type})",
                    };
                    Console.WriteLine($"    Type: {arg.Type}, Value: {value}");
                }
            }
        });
        #endregion
    }

    /// <summary>
    /// Filter JavaScript exceptions.
    /// </summary>
    public static void FilterJavaScriptExceptions(BiDiDriver driver)
    {
        #region FilterJavaScriptExceptions
        // Only capture JavaScript exceptions
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            if (e is JavaScriptEntryAddedEventArgs && e.Level == LogLevel.Error)
            {
                Console.WriteLine($"JavaScript Exception: {e.Text}");
            }
        });
        #endregion
    }

    /// <summary>
    /// Logging to file through a single writer.
    /// </summary>
    public static async Task LoggingToFile(BiDiDriver driver)
    {
        #region LoggingtoFile
        string logFilePath = $"browser-console-{DateTime.Now:yyyyMMdd-HHmmss}.log";

        // The handler only queues each entry (System.Threading.Channels), and one task does all the writing,
        // so that no entry is lost and they keep their order.
        Channel<string> entries = Channel.CreateUnbounded<string>();
        Task writer = Task.Run(async () =>
        {
            await using StreamWriter file = new StreamWriter(logFilePath);
            await foreach (string entry in entries.Reader.ReadAllAsync())
            {
                await file.WriteAsync(entry);
            }
        });

        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            string logLine = $"{e.Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{e.Level,-5}] [{e.Type}] {e.Text}";

            logLine += $" (Source: {e.Source.RealmId})";
            logLine += Environment.NewLine;

            if (e.StackTrace != null)
            {
                logLine += "Stack Trace:" + Environment.NewLine;
                foreach (var frame in e.StackTrace.CallFrames)
                {
                    logLine += $"  at {frame.FunctionName} ({frame.Url}:{frame.LineNumber}:{frame.ColumnNumber})"
                        + Environment.NewLine;
                }
            }

            entries.Writer.TryWrite(logLine);
        });

        Console.WriteLine($"Logging to file: {logFilePath}");

        // ... perform test ...

        // Stop observing, then wait until everything queued has been written
        observer.Unobserve();
        entries.Writer.Complete();
        await writer;

        Console.WriteLine($"\n✓ Complete log saved to {logFilePath}");
        #endregion
    }

    /// <summary>
    /// Real-time console display with color coding.
    /// </summary>
    public static void RealTimeConsoleDisplay(BiDiDriver driver)
    {
        #region Real-TimeConsoleDisplay
        // Display console logs with color coding
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            // Color code by level
            ConsoleColor color = e.Level switch
            {
                LogLevel.Error => ConsoleColor.Red,
                LogLevel.Warn => ConsoleColor.Yellow,
                LogLevel.Info => ConsoleColor.Cyan,
                LogLevel.Debug => ConsoleColor.Gray,
                _ => ConsoleColor.White
            };

            Console.ForegroundColor = color;

            string icon = e.Level switch
            {
                LogLevel.Error => "❌",
                LogLevel.Warn => "⚠️",
                LogLevel.Info => "ℹ️",
                LogLevel.Debug => "🔍",
                _ => "📝"
            };

            Console.Write($"{icon} ");
            Console.ResetColor();

            Console.Write($"[{e.Timestamp:HH:mm:ss.fff}] ");

            Console.ForegroundColor = color;
            Console.WriteLine(e.Text);
            Console.ResetColor();

            // Show source for errors
            if (e.Level == LogLevel.Error)
            {
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.WriteLine($"    Source: {e.Source.RealmId}");
                Console.ResetColor();
            }
        });
        #endregion
    }

    /// <summary>
    /// LogAnalyzer usage - add observer and print summary after actions.
    /// </summary>
    public static async Task LogAnalyzerUsage(BiDiDriver driver)
    {
        #region LogAnalyzerusage
        // Usage
        LogAnalyzer analyzer = new LogAnalyzer();

        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            analyzer.AddLog(e);
            Console.WriteLine($"[{e.Level}] {e.Text}");
        });

        // The browser sends only the events that have been subscribed to
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName));

        // ... navigate and perform actions ...

        analyzer.PrintSummary();
        #endregion
    }
    /// <summary>
    /// ConsoleAsserter usage - add observer, perform actions, verify expectations.
    /// </summary>
    public static async Task ConsoleAsserterUsage(BiDiDriver driver)
    {
        #region ConsoleAsserterusage
        // Usage
        ConsoleAsserter asserter = new ConsoleAsserter();

        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            asserter.AddLog(e);
        });

        // The browser sends only the events that have been subscribed to
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName));

        // ... perform test actions ...

        // Verify expectations
        asserter.AssertNoErrors();
        asserter.AssertContainsMessage("Page loaded successfully");
        asserter.AssertDoesNotContain("undefined is not a function");
        asserter.AssertMessageCount(LogLevel.Warn, 0);

        Console.WriteLine("✅ All console log assertions passed");
        #endregion
    }
}

/// <summary>
/// Log analyzer for detailed log analysis and reporting.
/// </summary>
#region LogAnalyzerclass
public class LogAnalyzer
{
    // Logs are added on the thread that delivers messages, and read on yours
    private readonly ConcurrentQueue<EntryAddedEventArgs> allLogs = new ConcurrentQueue<EntryAddedEventArgs>();

    public void AddLog(EntryAddedEventArgs log)
    {
        allLogs.Enqueue(log);
    }

    public void PrintSummary()
    {
        Console.WriteLine("\n📊 Log Analysis Report");
        Console.WriteLine("=".PadRight(50, '='));

        // Count by level
        var byLevel = allLogs.GroupBy(l => l.Level)
            .Select(g => new { Level = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count);

        Console.WriteLine("\nBy Log Level:");
        foreach (var item in byLevel)
        {
            Console.WriteLine($"  {item.Level,-10} {item.Count,5}");
        }

        // Count by type
        var byType = allLogs.GroupBy(l => l.Type)
            .Select(g => new { Type = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count);

        Console.WriteLine("\nBy Log Type:");
        foreach (var item in byType)
        {
            Console.WriteLine($"  {item.Type,-15} {item.Count,5}");
        }

        // Show recent errors
        var recentErrors = allLogs
            .Where(l => l.Level == LogLevel.Error)
            .OrderByDescending(l => l.Timestamp)
            .Take(5);

        if (recentErrors.Any())
        {
            Console.WriteLine("\nRecent Errors:");
            foreach (var error in recentErrors)
            {
                Console.WriteLine($"  [{error.Timestamp:HH:mm:ss}] {error.Text}");
            }
        }

        // Show unique error messages
        var uniqueErrors = allLogs
            .Where(l => l.Level == LogLevel.Error)
            .GroupBy(l => l.Text)
            .Select(g => new { Message = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count);

        if (uniqueErrors.Any())
        {
            Console.WriteLine("\nMost Common Errors:");
            foreach (var error in uniqueErrors.Take(5))
            {
                Console.WriteLine($"  [{error.Count}x] {error.Message}");
            }
        }
    }
}
#endregion

/// <summary>
/// Console log asserter for test verification.
/// </summary>
#region ConsoleAsserterclass
public class ConsoleAsserter
{
    // Logs are added on the thread that delivers messages, and read on yours
    private readonly ConcurrentQueue<EntryAddedEventArgs> logs = new ConcurrentQueue<EntryAddedEventArgs>();

    public void AddLog(EntryAddedEventArgs log)
    {
        logs.Enqueue(log);
    }

    public void AssertNoErrors()
    {
        var errors = logs.Where(l => l.Level == LogLevel.Error).ToList();
        if (errors.Any())
        {
            throw new Exception($"Expected no errors, but found {errors.Count}");
        }
    }

    public void AssertContainsMessage(string expectedText)
    {
        // Text is nullable: a log entry need not carry one.
        bool found = logs.Any(l => l.Text is not null && l.Text.Contains(expectedText));
        if (!found)
        {
            throw new Exception($"Expected log message containing '{expectedText}', but not found");
        }
    }

    public void AssertDoesNotContain(string unexpectedText)
    {
        var found = logs.Where(l => l.Text is not null && l.Text.Contains(unexpectedText)).ToList();
        if (found.Any())
        {
            throw new Exception($"Found unexpected log message: {found[0].Text}");
        }
    }

    public void AssertMessageCount(LogLevel level, int expectedCount)
    {
        int actualCount = logs.Count(l => l.Level == level);
        if (actualCount != expectedCount)
        {
            throw new Exception($"Expected {expectedCount} {level} messages, but found {actualCount}");
        }
    }
}
#endregion

/// <summary>
/// Test logger for collecting logs per test.
/// </summary>
#region TestLoggerclass
public class TestLogger
{
    // Logs are added on the thread that delivers messages, and read on yours
    private readonly ConcurrentQueue<EntryAddedEventArgs> testLogs = new ConcurrentQueue<EntryAddedEventArgs>();
    private EventObserver<EntryAddedEventArgs>? observer;

    public async Task StartLoggingAsync(BiDiDriver driver)
    {
        testLogs.Clear();
        observer = driver.Log.OnEntryAdded.AddObserver((e) =>
        {
            testLogs.Enqueue(e);
        });

        // The browser sends only the events that have been subscribed to
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName));
    }

    public void StopLogging()
    {
        observer?.Unobserve();
    }

    public List<EntryAddedEventArgs> GetLogs()
    {
        return new List<EntryAddedEventArgs>(testLogs);
    }

    public bool HasErrors()
    {
        return testLogs.Any(l => l.Level == LogLevel.Error);
    }

    public void SaveToFile(string testName)
    {
        string fileName = $"test-{testName}-{DateTime.Now:yyyyMMdd-HHmmss}.log";
        var lines = testLogs.Select(l =>
            $"{l.Timestamp:HH:mm:ss.fff} [{l.Level}] {l.Text}");
        File.WriteAllLines(fileName, lines);
    }
}
#endregion

/// <summary>
/// TestLogger usage in test framework.
/// </summary>
public static class TestLoggerUsage
{
    public static async Task Demonstrate(BiDiDriver driver)
    {
        #region TestLoggerusage
        // Usage in test framework
        TestLogger logger = new TestLogger();

        // Before each test
        await logger.StartLoggingAsync(driver);

        try
        {
            // ... run test ...

            // After each test
            if (logger.HasErrors())
            {
                logger.SaveToFile("MyTest");
                throw new Exception("Test failed due to JavaScript errors");
            }
        }
        finally
        {
            logger.StopLogging();
        }
        #endregion
    }
}
