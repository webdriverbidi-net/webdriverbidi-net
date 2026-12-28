// <copyright file="CommonPitfallsSamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/common-pitfalls.md

namespace WebDriverBiDi.Docs.Code.CommonPitfalls;

using System.Collections.Generic;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Emulation;
using WebDriverBiDi.Log;
using WebDriverBiDi.Network;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.Session;
using WebDriverBiDi.UserAgentClientHints;

/// <summary>
/// Snippets for common pitfalls documentation. Compiled at build time to prevent API drift.
/// </summary>
public static class CommonPitfallsSamples
{
    /// <summary>
    /// BAD: Blocking the transport thread with synchronous handler.
    /// </summary>
    public static void BlockingHandler(BiDiDriver driver)
    {
        #region BlockingHandler
        // ❌ BAD: Blocks transport thread for 5 seconds
        driver.Network.OnBeforeRequestSent.AddObserver((e) =>
        {
            Thread.Sleep(5000);
            Console.WriteLine($"Request: {e.Request.Url}");

            // During these 5 seconds:
            // - No other events are processed
            // - No command responses are received
            // - Commands may timeout
            // - The browser may become unresponsive
        });
        #endregion
    }

    /// <summary>
    /// GOOD: Asynchronous handler that does not block.
    /// </summary>
    public static void NonBlockingHandler(BiDiDriver driver)
    {
        #region Non-BlockingHandler
        // ✅ GOOD: Runs asynchronously without blocking
        driver.Network.OnBeforeRequestSent.AddObserver(
            async (e) =>
            {
                await Task.Delay(5000);  // Doesn't block transport thread
                Console.WriteLine($"Request: {e.Request.Url}");

                // Transport thread continues processing other messages
                // while the continuation after 'await' runs on a thread pool
                // thread. Note: the handler is still *invoked* on the transport
                // thread; the option detaches the returned Task, so put the
                // await before any heavy work.
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously
        );
        #endregion
    }

    /// <summary>
    /// Fine: Quick in-memory operation - synchronous is acceptable.
    /// </summary>
    public static void QuickSynchronousHandler(BiDiDriver driver)
    {
        #region QuickSynchronousHandler
        // ✅ Fine: Quick in-memory operation
        int requestCount = 0;
        driver.Network.OnBeforeRequestSent.AddObserver((e) =>
        {
            requestCount++;
        });

        // ✅ Fine: Simple logging to console
        driver.Log.OnEntryAdded.AddObserver((e) =>
        {
            Console.WriteLine($"[{e.Level}] {e.Text}");
        });
        #endregion
    }

    /// <summary>
    /// INCOMPLETE: Observer added but no Session.SubscribeAsync - no events received.
    /// </summary>
    public static async Task IncompleteSubscription(BiDiDriver driver, NavigateCommandParameters navParams)
    {
        #region IncompleteSubscription
        // ❌ INCOMPLETE: Observer added but no events will be received
        driver.Log.OnEntryAdded.AddObserver((e) =>
        {
            Console.WriteLine(e.Text);
        });

        await driver.BrowsingContext.NavigateAsync(navParams);
        // No log events will fire - you forgot to subscribe!
        #endregion
    }

    /// <summary>
    /// CORRECT: Add observer AND subscribe (two-step process).
    /// </summary>
    public static async Task TwoStepSubscription(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region Two-StepSubscription
        // ✅ CORRECT: Add observer AND subscribe
        // Step 1: Add observer
        driver.Log.OnEntryAdded.AddObserver((e) =>
        {
            Console.WriteLine(e.Text);
        });

        // Step 2: Subscribe to events
        SubscribeCommandParameters subscribe = new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Now events will be received
        await driver.BrowsingContext.NavigateAsync(navParams);
        #endregion
    }

    /// <summary>
    /// Subscribe multiple events at once.
    /// </summary>
    public static async Task SubscribeMultipleEvents(
        BiDiDriver driver,
        Action<EntryAddedEventArgs> logHandler,
        Action<BeforeRequestSentEventArgs> networkHandler,
        Action<NavigationEventArgs> loadHandler)
    {
        #region SubscribeMultipleEvents
        // Add all observers first
        driver.Log.OnEntryAdded.AddObserver(logHandler);
        driver.Network.OnBeforeRequestSent.AddObserver(networkHandler);
        driver.BrowsingContext.OnLoad.AddObserver(loadHandler);

        // Then subscribe to all events in one call
        SubscribeCommandParameters subscribe = new SubscribeCommandParameters(
            [
                driver.Log.OnEntryAdded.EventName,
                driver.Network.OnBeforeRequestSent.EventName,
                driver.BrowsingContext.OnLoad.EventName,
            ]
        );
        await driver.Session.SubscribeAsync(subscribe);
        #endregion
    }

    /// <summary>
    /// WRONG: Module registration after StartAsync throws.
    /// </summary>
    public static async Task WrongRegistrationOrder(string webSocketUrl, Module customModule, Action<EntryAddedEventArgs> handler)
    {
#pragma warning disable BIDI001 // This sample intentionally demonstrates the anti-pattern the analyzer catches.
        #region WrongRegistrationOrder
        // ❌ WRONG: Registration after starting
        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
        await driver.StartAsync("ws://localhost:9515/session/YOUR-SESSION-ID");

        // This will throw InvalidOperationException!
        driver.RegisterModule(new CustomModule(driver));

        // Adding an observer is NOT restricted; this is allowed after StartAsync.
        // Just be sure to add observers before calling Session.SubscribeAsync.
        driver.Log.OnEntryAdded.AddObserver(handler);
        #endregion
#pragma warning restore BIDI001
    }

    /// <summary>
    /// CORRECT: Registration before StartAsync.
    /// </summary>
    public static async Task CorrectRegistrationOrder(
        string webSocketUrl,
        Module customModule,
        NavigateCommandParameters navParams)
    {
        #region CorrectRegistrationOrder
        // ✅ CORRECT: Registration before starting
        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

        // 1. Register custom modules (if any)
        driver.RegisterModule(new CustomModule(driver));

        // 2. Add event observers
        driver.Log.OnEntryAdded.AddObserver((e) => Console.WriteLine(e.Text));
        driver.BrowsingContext.OnLoad.AddObserver((e) => Console.WriteLine($"Loaded: {e.Url}"));

        // 3. NOW start the driver
        await driver.StartAsync("ws://localhost:9515/session/YOUR-SESSION-ID");

        // 4. Subscribe to events through Session module
        SubscribeCommandParameters subscribe = new SubscribeCommandParameters(
            [
                driver.Log.OnEntryAdded.EventName,
                driver.BrowsingContext.OnLoad.EventName,
            ]
        );
        await driver.Session.SubscribeAsync(subscribe);

        // 5. Execute commands
        await driver.BrowsingContext.NavigateAsync(navParams);
        #endregion
    }

    /// <summary>
    /// Optional lists come in two shapes; how you add items differs.
    /// </summary>
    public static void NullableCollectionExample(
        string contextId,
        string userContextId,
        ContinueRequestCommandParameters continueParams)
    {
        #region NullableCollectionExample
        // Shape 1: read-only, always initialized. Every optional list
        // (contexts, userContexts, startNodes, arguments, urlPatterns, ...).
        // A command takes one of the two scopes, never both.
        SetLocaleOverrideCommandParameters localeParams = new SetLocaleOverrideCommandParameters()
        {
            Locale = "en-US",
            BrowsingContextIds = { contextId },             // collection initializer - no `new List<string>()`
        };
        SetLocaleOverrideCommandParameters userContextLocaleParams = new SetLocaleOverrideCommandParameters()
        {
            Locale = "en-US",
        };
        userContextLocaleParams.UserContextIds.Add(userContextId);  // ...or add later

        // Shape 2: nullable and settable. The headers and cookies of the network continueRequest,
        // continueResponse and provideResponse commands, and Brands and FullVersionList on ClientHintsMetadata,
        // where the protocol distinguishes an absent field from an empty array.
        continueParams.Headers = [];           // sends "headers": []
        ClientHintsMetadata clientHints = new ClientHintsMetadata
        {
            Brands = [],                       // sends "brands": [], overriding the browser's own with none
            FullVersionList = null,            // omitted, so the browser's own is kept
        };
        #endregion
    }

    /// <summary>
    /// What each state serializes to.
    /// </summary>
    public static void NullVsEmptyVsItems(ContinueRequestCommandParameters continueParams)
    {
        #region NullvsEmptyvsItems
        // Read-only lists: empty means "not specified" and the property is omitted
        SetLocaleOverrideCommandParameters p1 = new SetLocaleOverrideCommandParameters()
        {
            Locale = "en-US",
        };
        // JSON sent: { "locale": "en-US" }   (no "contexts" or "userContexts"; the browser rejects it,
        // since the command needs one of the two)

        // Read-only lists: items are sent as an array
        SetLocaleOverrideCommandParameters p2 = new SetLocaleOverrideCommandParameters()
        {
            Locale = "en-US",
            BrowsingContextIds = { "<valid browsing context ID>" },
        };
        // JSON sent: { "locale": "en-US", "contexts": ["<valid browsing context ID>"] }

        // There is no way to send "contexts": [] - the browser rejects it as an invalid
        // argument, so the library does not let you express it.

        // Nullable lists keep all three states
        continueParams.Headers = null;   // "headers" omitted: keep the original headers
        continueParams.Headers = [];     // "headers": []  - send the request with no headers
        #endregion
    }

    /// <summary>
    /// Adding items to each shape.
    /// </summary>
    public static void HandleNullableCollections(
        SetLocaleOverrideCommandParameters localeParams,
        ContinueRequestCommandParameters continueParams,
        Header header)
    {
        #region HandleNullableCollections
        // ✅ Read-only lists: nothing to initialize, just add
        localeParams.BrowsingContextIds.Add("<valid browsing context ID>");

        // ✅ Nullable lists: initialize before adding (analyzer BIDI017 flags a missing ??=)
        continueParams.Headers ??= [];
        continueParams.Headers.Add(header);

        // ✅ Nullable lists: or assign in one step
        continueParams.Headers = [header];
        #endregion
    }

    /// <summary>
    /// Default 60 second timeout.
    /// </summary>
    public static async Task DefaultTimeout(NavigateCommandParameters navParams)
    {
        #region DefaultTimeout
        // Default timeout is 60 seconds!
        BiDiDriver driver = new BiDiDriver();

        // This command has 60 seconds to complete
        await driver.BrowsingContext.NavigateAsync(navParams);
        #endregion
    }

    /// <summary>
    /// Configure timeouts for different scenarios.
    /// </summary>
    public static async Task ConfigureTimeouts(
        NavigateCommandParameters navParams,
        NavigateCommandParameters slowPageParams)
    {
        #region ConfigureTimeouts
        // ✅ For fast operations (local testing)
        BiDiDriver fastDriver = new BiDiDriver(TimeSpan.FromSeconds(10));

        // ✅ For normal web automation
        BiDiDriver normalDriver = new BiDiDriver(TimeSpan.FromSeconds(30));

        // ✅ For slow operations or large pages
        BiDiDriver slowDriver = new BiDiDriver(TimeSpan.FromMinutes(2));

        // ✅ Override per-command for specific cases (preferred: use timeoutOverride on module method)
        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
        // Most commands use 30 second timeout

        // But this specific navigation gets longer timeout
        await driver.BrowsingContext.NavigateAsync(
            slowPageParams,
            TimeSpan.FromMinutes(5));
        #endregion
    }

    /// <summary>
    /// Async handler may not finish before program exits.
    /// </summary>
    public static async Task AsyncHandlerProblem(BiDiDriver driver, SubscribeCommandParameters subscribeParams, NavigateCommandParameters navParams)
    {
        #region AsyncHandlerProblem
        // ❌ PROBLEM: Handler might not finish before program exits
        driver.Network.OnBeforeRequestSent.AddObserver(
            async (e) =>
            {
                await Task.Delay(5000);  // Long-running operation
                await SaveRequestToFileAsync(e.Request);
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously
        );

        await driver.Session.SubscribeAsync(subscribeParams);
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Navigation completes, but handlers might still be running!
        // If program exits here, handlers may not finish
        #endregion
    }

    private static async Task SaveRequestToFileAsync(RequestData request)
    {
        // Simulate saving request to file
        await Task.Delay(1000);
    }

    /// <summary>
    /// Use WaitForCapturedTasksAsync for async handlers.
    /// </summary>
    public static async Task WaitForCapturedTasks(
        BiDiDriver driver,
        SubscribeCommandParameters subscribeParams,
        NavigateCommandParameters navParams,
        Func<BeforeRequestSentEventArgs, Task> saveRequest)
    {
        #region WaitForCapturedTasks
        // ✅ GOOD: Use built-in helper
        EventObserver<BeforeRequestSentEventArgs> observer =
            driver.Network.OnBeforeRequestSent.AddObserver(
                async (e) =>
                {
                    await Task.Delay(5000);
                    await SaveRequestToFileAsync(e.Request);
                },
                ObservableEventHandlerOptions.RunHandlerAsynchronously
            );

        await driver.Session.SubscribeAsync(subscribeParams);

        // Start capturing events
        observer.StartCapturingTasks();

        // Trigger events
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Wait for events to occur AND handlers to complete. The result says whether the expected number
        // arrived: false means the timeout elapsed first, and some handlers are still running.
        bool allCompleted = await observer.WaitForCapturedTasksCompleteAsync(5, TimeSpan.FromSeconds(10));
        Console.WriteLine(allCompleted ? "All handlers completed" : "Timed out waiting for handlers");

        observer.StopCapturingTasks();
        #endregion
    }

    /// <summary>
    /// Manual synchronization with GetCapturedTasks.
    /// </summary>
    public static async Task ManualSynchronization(
        BiDiDriver driver,
        SubscribeCommandParameters subscribeParams,
        NavigateCommandParameters navParams,
        Func<BeforeRequestSentEventArgs, Task> saveRequest)
    {
        #region ManualSynchronization
        // ✅ GOOD: Manual synchronization for complex scenarios
        EventObserver<BeforeRequestSentEventArgs> observer =
            driver.Network.OnBeforeRequestSent.AddObserver(
                async (e) =>
                {
                    await SaveRequestToFileAsync(e.Request);
                },
                ObservableEventHandlerOptions.RunHandlerAsynchronously
            );

        await driver.Session.SubscribeAsync(subscribeParams);

        observer.StartCapturingTasks();
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Wait for 5 events to arrive
        Task[] handlerTasks = await observer.WaitForCapturedTasksAsync(5, TimeSpan.FromSeconds(10));
        bool fulfilled = handlerTasks.Length == 5;

        if (fulfilled)
        {
            // Inspect or manipulate tasks if needed
            Console.WriteLine($"Waiting for {handlerTasks.Length} handlers to complete...");

            // Wait for all handlers to finish
            await Task.WhenAll(handlerTasks);
        }

        observer.StopCapturingTasks();
        #endregion
    }

    /// <summary>
    /// GetCapturedTasks for post-hoc inspection of handler tasks.
    /// </summary>
    public static async Task GetCapturedTasksExample(
        BiDiDriver driver,
        SubscribeCommandParameters subscribeParams,
        NavigateCommandParameters navParams,
        Func<BeforeRequestSentEventArgs, Task> saveRequest)
    {
        #region GetCapturedTasksExample
        // ✅ GOOD: GetCapturedTasks for fine-grained control
        EventObserver<BeforeRequestSentEventArgs> observer =
            driver.Network.OnBeforeRequestSent.AddObserver(
                async (e) =>
                {
                    await SaveRequestToFileAsync(e.Request);
                },
                ObservableEventHandlerOptions.RunHandlerAsynchronously
            );

        await driver.Session.SubscribeAsync(subscribeParams);

        observer.StartCapturingTasks();
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Drain whatever tasks have arrived so far
        Task[] tasks = observer.GetCapturedTasks();
        await Task.WhenAll(tasks);

        observer.StopCapturingTasks();
        #endregion
    }

    /// <summary>
    /// Handler exceptions ignored by default.
    /// </summary>
    public static async Task HandlerExceptionsIgnored(BiDiDriver driver, SubscribeCommandParameters subscribeParams, NavigateCommandParameters navParams, Action<EntryAddedEventArgs> processLogEntry)
    {
        #region HandlerExceptionsIgnored
        // ❌ PROBLEM: By default a handler exception is never thrown to your code
        driver.Log.OnEntryAdded.AddObserver((e) =>
        {
            // If this throws, nothing is thrown or collected by default
            ProcessLogEntry(e);  // Might throw
        });

        await driver.Session.SubscribeAsync(subscribeParams);
        await driver.BrowsingContext.NavigateAsync(navParams);
        // Unless something observes driver.OnEventHandlerErrorOccurred, you'll never know it threw!
        #endregion
    }

    private static void ProcessLogEntry(EntryAddedEventArgs e)
    {
        // Simulate processing that might throw
        if (e.Text is not null && e.Text.Contains("error"))
        {
            throw new Exception("Error log entry!");
        }
    }

    /// <summary>
    /// Terminate mode - surface handler exceptions.
    /// </summary>
    public static async Task TerminateErrorBehavior(
        string webSocketUrl,
        Action<EntryAddedEventArgs> processLogEntry,
        SubscribeCommandParameters subscribeParams,
        NavigateCommandParameters navParams)
    {
        #region TerminateErrorBehavior
        // ✅ Option 1: Terminate mode (throws on next command)
        WebSocketConnection connection = new WebSocketConnection();
        Transport transport = new Transport(connection);

        // Change error behavior
        transport.EventHandlerExceptionBehavior = TransportErrorBehavior.Terminate;
        transport.ProtocolErrorBehavior = TransportErrorBehavior.Terminate;

        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30), transport);

        try
        {
            await driver.StartAsync("ws://localhost:9515/session/YOUR-SESSION-ID");

            // Add handler that might throw
            driver.Log.OnEntryAdded.AddObserver((e) => ProcessLogEntry(e));

            await driver.Session.SubscribeAsync(subscribeParams);

            // If a handler threw, the next command is where it surfaces
            await driver.BrowsingContext.NavigateAsync(navParams);
        }
        catch (AggregateException ex)
        {
            // More than one error accumulated before the next command: each is an inner exception.
            Console.WriteLine($"Event handler errors: {string.Join(", ", ex.InnerExceptions.Select(inner => inner.Message))}");
        }
        catch (WebDriverBiDiException ex)
        {
            // Exactly one error accumulated.
            Console.WriteLine($"Event handler error: {ex.Message}");
        }
        #endregion
    }

    /// <summary>
    /// Collect mode - gather errors.
    /// </summary>
    public static async Task CollectErrorBehavior(
        string webSocketUrl,
        Action<EntryAddedEventArgs> processLogEntry,
        SubscribeCommandParameters subscribeParams,
        NavigateCommandParameters navParams)
    {
        #region CollectErrorBehavior
        // ✅ Option 2: Collect mode (gather all errors)
        WebSocketConnection connection = new WebSocketConnection();
        Transport transport = new Transport(connection);

        transport.EventHandlerExceptionBehavior = TransportErrorBehavior.Collect;
        transport.ProtocolErrorBehavior = TransportErrorBehavior.Collect;

        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30), transport);

        await driver.StartAsync("ws://localhost:9515/session/YOUR-SESSION-ID");
        driver.Log.OnEntryAdded.AddObserver((e) => ProcessLogEntry(e));
        await driver.Session.SubscribeAsync(subscribeParams);
        await driver.BrowsingContext.NavigateAsync(navParams);

        try
        {
            await driver.StopAsync();
        }
        catch (AggregateException ex)
        {
            // Check collected errors
            if (ex.InnerExceptions.Count > 0)
            {
                Console.WriteLine($"Collected {ex.InnerExceptions.Count} errors:");
                foreach (var error in ex.InnerExceptions)
                {
                    Console.WriteLine($"  - {error.Message}");
                }
            }
        }
        finally
        {
            await driver.DisposeAsync();
        }
        #endregion
    }

    /// <summary>
    /// Handle exceptions inside handlers.
    /// </summary>
    public static void HandleExceptionsInHandlers(BiDiDriver driver, Action<EntryAddedEventArgs> processLogEntry)
    {
        #region HandleExceptionsInHandlers
        // ✅ BEST: Handle exceptions inside handlers
        driver.Log.OnEntryAdded.AddObserver((e) =>
        {
            try
            {
                ProcessLogEntry(e);
            }
            catch (Exception ex)
            {
                // Log error, but don't let it propagate
                Console.WriteLine($"Error processing log entry: {ex.Message}");
            }
        });
        #endregion
    }

    /// <summary>
    /// Thread safety - sequential setup, parallel commands.
    /// </summary>
    public static async Task ThreadSafetyExample(
        BiDiDriver driver,
        string url,
        Module module1,
        Module module2,
        Action<EntryAddedEventArgs> handler1,
        Action<EntryAddedEventArgs> handler2,
        NavigateCommandParameters params1,
        NavigateCommandParameters params2)
    {
        #region ThreadSafetyExample
        // ✅ GOOD: Register modules before concurrent operations
        driver.RegisterModule(module1);
        driver.RegisterModule(module2);
        await driver.StartAsync(url);

        // ✅ GOOD: Add observers sequentially during setup
        driver.Log.OnEntryAdded.AddObserver(handler1);
        driver.Log.OnEntryAdded.AddObserver(handler2);

        // ✅ GOOD: Execute commands concurrently (this IS safe)
        Task<NavigateCommandResult> nav1 =
            driver.BrowsingContext.NavigateAsync(params1);
        Task<NavigateCommandResult> nav2 =
            driver.BrowsingContext.NavigateAsync(params2);
        await Task.WhenAll(nav1, nav2);

        // ✅ GOOD: Use locks for shared state in handlers
        object stateLock = new();
        int counter = 0;

        driver.Log.OnEntryAdded.AddObserver((e) =>
        {
            lock (stateLock)
            {
                counter++;
            }
        });
        #endregion
    }

    /// <summary>
    /// BAD: No cleanup of observer and driver.
    /// </summary>
    public static async Task BadCleanup(string url, Action<EntryAddedEventArgs> handler)
    {
        #region BadCleanup
        // ❌ BAD: No cleanup
        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
        await driver.StartAsync(url);

        EventObserver<EntryAddedEventArgs> observer =
            driver.Log.OnEntryAdded.AddObserver(handler);

        // ... use driver ...

        // Oops! Never stopped driver or removed observer
        // Resources leaked!
        #endregion
    }

    /// <summary>
    /// GOOD: Proper cleanup with try-finally.
    /// </summary>
    public static async Task GoodCleanup(
        string url,
        Action<EntryAddedEventArgs> handler,
        SubscribeCommandParameters subscribeParams)
    {
        #region GoodCleanup
        // ✅ GOOD: Proper cleanup
        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

        try
        {
            await driver.StartAsync(url);

            EventObserver<EntryAddedEventArgs> observer =
                driver.Log.OnEntryAdded.AddObserver(handler);

            try
            {
                await driver.Session.SubscribeAsync(subscribeParams);

                // ... use driver ...
            }
            finally
            {
                // Remove observer when done
                observer.Unobserve();
            }
        }
        finally
        {
            // Always stop driver
            if (driver.IsStarted)
            {
                await driver.StopAsync();
            }
        }
        #endregion
    }

    /// <summary>
    /// BETTER: Use async disposal.
    /// </summary>
    public static async Task BetterCleanup(string url, Action<EntryAddedEventArgs> handler)
    {
        #region BetterCleanup
        // ✅ BETTER: Use async disposal
        await using BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
        await driver.StartAsync(url);

        using EventObserver<EntryAddedEventArgs> observer =
            driver.Log.OnEntryAdded.AddObserver(handler);

        // Automatic cleanup when scope exits
        #endregion
    }

    private class CustomModule : Module
    {
        public CustomModule(BiDiDriver driver) : base(driver)
        {
        }

        public override string ModuleName => throw new NotImplementedException();
    }
}
