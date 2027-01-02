// <copyright file="EventObserverSamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/events-observables.md

#pragma warning disable CS1591, CS0168, CS0219

namespace WebDriverBiDi.Docs.Code.EventsObservables;

using System.Collections.Generic;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Log;
using WebDriverBiDi.Network;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;

/// <summary>
/// Snippets for event observer documentation. Compiled at build time to prevent API drift.
/// </summary>
public static class EventObserverSamples
{
    /// <summary>
    /// Complete example - add observer, subscribe, navigate.
    /// </summary>
    public static async Task CompleteExample(BiDiDriver driver, string contextId)
    {
        #region CompleteExample
        // Step 1: Add observer
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            Console.WriteLine($"Console: {e.Text}");
        });

        // Step 2: Subscribe to events
        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Step 3: Events will now trigger your observer
        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com"));
        #endregion
    }

    /// <summary>
    /// Event name property for subscription.
    /// </summary>
    public static void EventNames(BiDiDriver driver)
    {
        #region EventNames
        Console.WriteLine(driver.Log.OnEntryAdded.EventName);
        // Output: "log.entryAdded"

        Console.WriteLine(driver.Network.OnBeforeRequestSent.EventName);
        // Output: "network.beforeRequestSent"
        #endregion
    }

    /// <summary>
    /// Simple observer with explicit type.
    /// </summary>
    public static void SimpleObserver(BiDiDriver driver)
    {
        #region SimpleObserver
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            Console.WriteLine($"Level: {e.Level}");
            Console.WriteLine($"Text: {e.Text}");
            Console.WriteLine($"Timestamp: {e.Timestamp}");
        });
        #endregion
    }

    /// <summary>
    /// Observer with type inference.
    /// </summary>
    public static void ObserverWithTypeInference(BiDiDriver driver)
    {
        #region ObserverwithTypeInference
        driver.Log.OnEntryAdded.AddObserver((e) =>
        {
            // Type is inferred as EntryAddedEventArgs
            Console.WriteLine(e.Text);
        });
        #endregion
    }

    /// <summary>
    /// Async observer for long-running operations.
    /// </summary>
    public static void AsyncObserver(BiDiDriver driver)
    {
        #region AsyncObserver
        driver.Network.OnBeforeRequestSent.AddObserver(
            async (BeforeRequestSentEventArgs e) =>
            {
                // Can use await
                await LogRequestAsync(e.Request.Url);
                await Task.Delay(100);
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);
        #endregion
    }

    /// <summary>
    /// Basic cleanup with try/finally.
    /// </summary>
    public static async Task BasicCleanupTryFinally(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region BasicCleanuptry-finally
        EventObserver<EntryAddedEventArgs> observer =
            driver.Log.OnEntryAdded.AddObserver((e) =>
            {
                Console.WriteLine(e.Text);
            });

        try
        {
            SubscribeCommandParameters subscribe =
                new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
            await driver.Session.SubscribeAsync(subscribe);

            // Use the driver...
            await driver.BrowsingContext.NavigateAsync(navParams);
        }
        finally
        {
            // Remove observer when done to prevent memory leaks
            observer.Unobserve();
        }
        #endregion
    }

    /// <summary>
    /// Using statement for automatic cleanup.
    /// </summary>
    public static async Task UsingStatementCleanup(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region UsingStatementCleanup
        using EventObserver<EntryAddedEventArgs> observer =
            driver.Log.OnEntryAdded.AddObserver((e) =>
            {
                Console.WriteLine(e.Text);
            });

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Use the driver...
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Observer automatically removed when scope exits
        #endregion
    }

    /// <summary>
    /// Cleanup when using capture.
    /// </summary>
    public static async Task CleanupWithCapture(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region CleanupwithCapture
        EventObserver<NavigationEventArgs> observer =
            driver.BrowsingContext.OnLoad.AddObserver((e) =>
            {
                Console.WriteLine($"Loaded: {e.Url}");
            });

        try
        {
            SubscribeCommandParameters subscribe =
                new SubscribeCommandParameters(driver.BrowsingContext.OnLoad.EventName);
            await driver.Session.SubscribeAsync(subscribe);

            observer.StartCapturingTasks();
            await driver.BrowsingContext.NavigateAsync(navParams);
            Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(30));
            bool loaded = tasks.Length == 1;
            observer.StopCapturingTasks();
        }
        finally
        {
            observer.Unobserve();
        }
        #endregion
    }

    /// <summary>
    /// Capture session restart - use for multiple navigations.
    /// </summary>
    public static async Task CaptureSessionRestart(
        BiDiDriver driver,
        NavigateCommandParameters params1,
        NavigateCommandParameters params2)
    {
        #region CaptureSessionRestart
        EventObserver<EntryAddedEventArgs> observer =
            driver.Log.OnEntryAdded.AddObserver((e) => { });

        // The browser sends only the events that have been subscribed to
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName));

        // First navigation
        observer.StartCapturingTasks();
        await driver.BrowsingContext.NavigateAsync(params1);
        await observer.WaitForCapturedTasksAsync(3, TimeSpan.FromSeconds(5));
        observer.StopCapturingTasks();

        // Second navigation - start a fresh capture session
        observer.StartCapturingTasks();
        await driver.BrowsingContext.NavigateAsync(params2);
        await observer.WaitForCapturedTasksAsync(2, TimeSpan.FromSeconds(5));
        observer.StopCapturingTasks();
        #endregion
    }

    /// <summary>
    /// Synchronous handlers (default behavior).
    /// </summary>
    public static void SynchronousHandlers(BiDiDriver driver)
    {
        #region SynchronousHandlers
        // Default behavior - runs synchronously
        driver.Log.OnEntryAdded.AddObserver((e) =>
        {
            // This runs on the transport thread
            // Blocks all message processing until complete
            Console.WriteLine(e.Text);
        });
        #endregion
    }

    /// <summary>
    /// Blocking problem - BAD example.
    /// </summary>
    public static void BlockingProblem(BiDiDriver driver)
    {
        #region BlockingProblem
        // ❌ BAD: Handler blocks message processing
        driver.Network.OnBeforeRequestSent.AddObserver((e) =>
        {
            // This blocks the Transport thread for 5 seconds!
            Thread.Sleep(5000);
            Console.WriteLine($"Request: {e.Request.Url}");

            // During these 5 seconds:
            // - No other events are processed
            // - No responses are received
            // - Commands may timeout
            // - Browser may become unresponsive
        });
        #endregion
    }

    /// <summary>
    /// Asynchronous handlers - GOOD example.
    /// </summary>
    public static void AsynchronousHandlers(BiDiDriver driver)
    {
        #region AsynchronousHandlers
        // ✅ GOOD: Handler runs asynchronously
        EventObserver<BeforeRequestSentEventArgs> observer =
            driver.Network.OnBeforeRequestSent.AddObserver(
                async (e) =>
                {
                    // Doesn't block message processing
                    await Task.Delay(5000);
                    Console.WriteLine($"Request: {e.Request.Url}");

                    // During these 5 seconds:
                    // - Transport thread continues processing
                    // - Other events are handled normally
                    // - The continuation after 'await' runs on a thread pool thread.
                    //   (The code *before* the first await still ran on the transport
                    //   thread: the option detaches the returned Task, it does not
                    //   move the start of the handler.)
                },
                ObservableEventHandlerOptions.RunHandlerAsynchronously
            );
        #endregion
    }

    /// <summary>
    /// Quick operations - synchronous is fine.
    /// </summary>
    public static void QuickOperations(BiDiDriver driver)
    {
        #region QuickOperations
        // Counter - quick in-memory operation
        int requestCount = 0;
        driver.Network.OnBeforeRequestSent.AddObserver((e) =>
        {
            requestCount++;  // Fast, synchronous is fine
        });

        // List collection - quick in-memory operation
        List<string> urls = new List<string>();
        driver.Network.OnResponseCompleted.AddObserver((e) =>
        {
            urls.Add(e.Response.Url);  // Quick, synchronous is fine
        });
        #endregion
    }

    /// <summary>
    /// I/O operations - use async.
    /// </summary>
    public static void IoOperations(BiDiDriver driver, IDbContextFactory<LogDbContext> dbContextFactory)
    {
        #region IOOperations
        // File I/O - use async, and a lock: the handler's calls can overlap
        SemaphoreSlim fileLock = new SemaphoreSlim(1, 1);
        driver.Log.OnEntryAdded.AddObserver(
            async (e) =>
            {
                await fileLock.WaitAsync();
                try
                {
                    await File.AppendAllTextAsync("log.txt", $"{e.Text}\n");
                }
                finally
                {
                    fileLock.Release();
                }
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously
        );

        // Database operations - use async, and a context for each call: a DbContext is not thread-safe
        driver.Log.OnEntryAdded.AddObserver(
            async (e) =>
            {
                await using LogDbContext dbContext = await dbContextFactory.CreateDbContextAsync();
                dbContext.Logs.Add(new DbLogEntry
                {
                    Level = e.Level,
                    Message = e.Text,
                    Timestamp = e.Timestamp
                });
                await dbContext.SaveChangesAsync();
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously
        );
        #endregion
    }

    /// <summary>
    /// WaitForCapturedTasksAsync - recommended for async handlers.
    /// </summary>
    public static async Task WaitForCapturedTasksAsync(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region WaitForCapturedTasksAsync
        EventObserver<BeforeRequestSentEventArgs> observer =
            driver.Network.OnBeforeRequestSent.AddObserver(
                async (e) =>
                {
                    await ProcessRequestAsync(e);
                },
                ObservableEventHandlerOptions.RunHandlerAsynchronously
            );

        // The browser sends only the events that have been subscribed to
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Network.OnBeforeRequestSent.EventName));

        // Start capturing events
        observer.StartCapturingTasks();

        // Trigger events
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Wait for events to occur AND all handlers to complete
        bool occurred = await observer.WaitForCapturedTasksCompleteAsync(3, TimeSpan.FromSeconds(10));

        if (occurred)
        {
            Console.WriteLine("All 3 events occurred and their handlers completed");
        }
        else
        {
            Console.WriteLine("Timeout waiting for events");
        }

        observer.StopCapturingTasks();
        #endregion
    }

    /// <summary>
    /// Manual synchronization with GetCapturedTasks.
    /// </summary>
    public static async Task ManualSynchronization(
        BiDiDriver driver,
        NavigateCommandParameters navParams,
        Func<BeforeRequestSentEventArgs, Task> processRequestAsync)
    {
        #region ManualSynchronization
        EventObserver<BeforeRequestSentEventArgs> observer =
            driver.Network.OnBeforeRequestSent.AddObserver(
                async (e) =>
                {
                    await ProcessRequestAsync(e);
                },
                ObservableEventHandlerOptions.RunHandlerAsynchronously
            );

        // The browser sends only the events that have been subscribed to
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Network.OnBeforeRequestSent.EventName));

        // Start capturing events
        observer.StartCapturingTasks();

        // Trigger events
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Wait for 3 events to occur
        Task[] handlerTasks = await observer.WaitForCapturedTasksAsync(3, TimeSpan.FromSeconds(10));
        bool occurred = handlerTasks.Length == 3;

        if (occurred)
        {
            Console.WriteLine($"Waiting for {handlerTasks.Length} handlers to complete...");

            // Wait for all async handlers to complete
            await Task.WhenAll(handlerTasks);
            Console.WriteLine("All handlers completed");
        }

        observer.StopCapturingTasks();
        #endregion
    }

    /// <summary>
    /// Waiting for async handlers to complete using WaitForCapturedTasksAsync.
    /// </summary>
    public static async Task WaitForAsyncHandlers(
        BiDiDriver driver,
        string contextId,
        Func<BeforeRequestSentEventArgs, Task> processRequestAsync)
    {
        #region WaitForAsyncHandlers
        EventObserver<BeforeRequestSentEventArgs> observer =
            driver.Network.OnBeforeRequestSent.AddObserver(
                async (e) =>
                {
                    Console.WriteLine($"Processing request: {e.Request.Url}");

                    // Long-running operation
                    await Task.Delay(TimeSpan.FromSeconds(4));
                    await ProcessRequestAsync(e);

                    Console.WriteLine($"Completed request: {e.Request.Url}");
                },
                ObservableEventHandlerOptions.RunHandlerAsynchronously
            );

        // Subscribe to events
        SubscribeCommandParameters subscribe = new(driver.Network.OnBeforeRequestSent.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Start capturing and trigger navigation
        observer.StartCapturingTasks();

        NavigateCommandParameters navParams = new(contextId, "https://example.com")
        {
            Wait = ReadinessState.Complete
        };
        NavigateCommandResult navigation = await driver.BrowsingContext.NavigateAsync(navParams);
        Console.WriteLine("Navigation command completed");

        // Important: The navigation command completes before handlers finish.
        // WaitForCapturedTasksCompleteAsync waits for events to occur AND handlers to complete.
        bool occurred = await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(10));

        if (occurred)
        {
            Console.WriteLine("All event handlers completed");
        }
        else
        {
            Console.WriteLine("Timeout waiting for events");
        }

        observer.StopCapturingTasks();
        #endregion
    }

    /// <summary>
    /// Without synchronization - problem and solution.
    /// </summary>
    public static async Task WithoutSynchronizationProblem(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region WithoutSynchronizationProblem
        // ❌ PROBLEM: Main thread may exit before handlers complete
        EventObserver<BeforeRequestSentEventArgs> badObserver =
            driver.Network.OnBeforeRequestSent.AddObserver(
                async (e) =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(5));  // Long operation
                    Console.WriteLine($"Request: {e.Request.Url}");
                },
                ObservableEventHandlerOptions.RunHandlerAsynchronously
            );

        // The browser sends only the events that have been subscribed to
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Network.OnBeforeRequestSent.EventName));

        // Wait for the page to load; by default, the command returns while it is still loading
        navParams.Wait = ReadinessState.Complete;
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Navigation completes...
        // Main code continues...
        // Application might exit before handlers finish!

        // ✅ SOLUTION: Capture the handlers' tasks and wait for them
        EventObserver<BeforeRequestSentEventArgs> goodObserver =
            driver.Network.OnBeforeRequestSent.AddObserver(
                async (e) =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(5));
                    Console.WriteLine($"Request: {e.Request.Url}");
                },
                ObservableEventHandlerOptions.RunHandlerAsynchronously
            );

        goodObserver.StartCapturingTasks();
        await driver.BrowsingContext.NavigateAsync(navParams);

        // How many requests a page makes is not known in advance, so wait for the handlers of those it made.
        // When you do know how many events to expect, use WaitForCapturedTasksCompleteAsync instead.
        await Task.WhenAll(goodObserver.GetCapturedTasks());
        goodObserver.StopCapturingTasks();
        #endregion
    }

    /// <summary>
    /// Calling commands in event handlers - requires async mode.
    /// </summary>
    public static void CallingCommandsInHandlers(BiDiDriver driver)
    {
        #region CallingCommandsinHandlers
        EventObserver<BeforeRequestSentEventArgs> observer =
            driver.Network.OnBeforeRequestSent.AddObserver(
                async (e) =>
                {
                    await Task.Yield(); // Leave the dispatching thread before issuing a command
                    if (e.IsBlocked)
                    {
                        // Can call commands in async handler
                        ProvideResponseCommandParameters provideResponse =
                            new ProvideResponseCommandParameters(e.Request.RequestId)
                            {
                                StatusCode = 404,
                                ReasonPhrase = "Not Found"
                            };

                        await driver.Network.ProvideResponseAsync(provideResponse);
                    }
                },
                ObservableEventHandlerOptions.RunHandlerAsynchronously // MUST use async mode to call commands
            );
        #endregion
    }

    /// <summary>
    /// Event filtering - filter by level.
    /// </summary>
    public static void EventFiltering(BiDiDriver driver)
    {
        #region EventFiltering
        // Only log errors
        driver.Log.OnEntryAdded.AddObserver((e) =>
        {
            if (e.Level == LogLevel.Error)
            {
                Console.WriteLine($"ERROR: {e.Text}");
            }
        });

        // Only log HTML requests
        driver.Network.OnResponseCompleted.AddObserver((e) =>
        {
            if (e.Response.Url.EndsWith(".html"))
            {
                Console.WriteLine($"HTML page: {e.Response.Url}");
            }
        });
        #endregion
    }

    /// <summary>
    /// Multiple observers for same event.
    /// </summary>
    public static void MultipleObservers(BiDiDriver driver)
    {
        #region MultipleObservers
        // Observer 1: Log to console
        driver.Log.OnEntryAdded.AddObserver((e) =>
        {
            Console.WriteLine($"Console: {e.Text}");
        });

        // Observer 2: Write to file, one call at a time
        SemaphoreSlim fileLock = new SemaphoreSlim(1, 1);
        EventObserver<EntryAddedEventArgs> fileLogger =
            driver.Log.OnEntryAdded.AddObserver(async (e) =>
            {
                await fileLock.WaitAsync();
                try
                {
                    await File.AppendAllTextAsync("log.txt", e.Text + "\n");
                }
                finally
                {
                    fileLock.Release();
                }
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

        // Observer 3: Count errors
        int errorCount = 0;
        driver.Log.OnEntryAdded.AddObserver((e) =>
        {
            if (e.Level == LogLevel.Error)
            {
                errorCount++;
            }
        });
        #endregion
    }

    /// <summary>
    /// Pattern 1: Wait for page load.
    /// </summary>
    public static async Task Pattern1WaitForPageLoad(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region Pattern1-WaitforPageLoad
        // Add observer for page load event
        EventObserver<NavigationEventArgs> observer =
            driver.BrowsingContext.OnLoad.AddObserver((e) => { });

        // Subscribe to the event
        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.BrowsingContext.OnLoad.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Start capturing and trigger navigation
        observer.StartCapturingTasks();
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Wait for the page load event
        Task[] tasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(30));
        bool loaded = tasks.Length == 1;
        observer.StopCapturingTasks();

        if (loaded)
        {
            Console.WriteLine("Page loaded successfully");
        }
        #endregion
    }

    /// <summary>
    /// Pattern 3: Wait for specific condition with preload script.
    /// </summary>
    public static async Task Pattern3WaitForSpecificCondition(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region Pattern3-WaitforSpecificCondition
        TaskCompletionSource<RemoteValue> elementFound =
            new TaskCompletionSource<RemoteValue>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Add the observer first, so that no message can arrive before it is listening. Every page and
        // frame that loads runs the script and can send a message, so only the first sets the result.
        driver.Script.OnMessage.AddObserver((e) =>
        {
            if (e.ChannelId == "elementWatcher")
            {
                elementFound.TrySetResult(e.Data);
            }
        });

        // The channel delivers through the script.message event, which must be subscribed
        // once per session; without this the observer above never runs.
        await driver.Session.SubscribeAsync(
            new SubscribeCommandParameters(driver.Script.OnMessage.EventName));

        // Preload script watches for element
        string preloadScript = """
            (channel) => {
                const interval = setInterval(() => {
                    const element = document.querySelector('.target');
                    if (element) {
                        clearInterval(interval);
                        channel(element);
                    }
                }, 100);
            }
            """;

        ChannelValue channel = new ChannelValue(
            new ChannelProperties("elementWatcher"));

        AddPreloadScriptCommandParameters preloadParams =
            new AddPreloadScriptCommandParameters(preloadScript)
            {
                Arguments = { channel }
            };

        await driver.Script.AddPreloadScriptAsync(preloadParams);
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Wait for element to appear
        RemoteValue elementRemoteValue = await elementFound.Task.WaitAsync(TimeSpan.FromSeconds(10));
        if (elementRemoteValue.TryAs(out NodeRemoteValue? element))
        {
            Console.WriteLine($"Element found: {element.SharedId}");
        }
        #endregion
    }

    /// <summary>
    /// Pattern 4: Temporary observer.
    /// </summary>
    public static async Task Pattern4TemporaryObserver(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region Pattern4-TemporaryObserver
        // Add observer just for one operation
        EventObserver<EntryAddedEventArgs> observer =
            driver.Log.OnEntryAdded.AddObserver((e) =>
            {
                Console.WriteLine(e.Text);
            });

        // The browser sends only the events that have been subscribed to
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName));

        // Do something
        // Wait for the page to load; by default, the command returns while it is still loading
        navParams.Wait = ReadinessState.Complete;
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Remove observer
        observer.Unobserve();
        #endregion
    }

    /// <summary>
    /// NavigationEventArgs properties.
    /// </summary>
    public static void NavigationEventArgsExample(BiDiDriver driver)
    {
        #region NavigationEventArgs
        driver.BrowsingContext.OnLoad.AddObserver((NavigationEventArgs e) =>
        {
            string contextId = e.BrowsingContextId;
            string? navigationId = e.NavigationId;  // Null if the event is not part of a navigation
            string url = e.Url;
            DateTime timestamp = e.Timestamp;
        });
        #endregion
    }

    /// <summary>
    /// EntryAddedEventArgs properties.
    /// </summary>
    public static void EntryAddedEventArgsExample(BiDiDriver driver)
    {
        #region EntryAddedEventArgs
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            LogLevel level = e.Level;          // Error, Warn, Info, Debug
            string? text = e.Text;             // Log message; null for an entry without one
            DateTime timestamp = e.Timestamp;
            string? source = e.Source.RealmId; // Realm the entry came from

            // An entry carries a stack trace only when the remote end sent one, as for console.error.
            List<string> stackLines = new List<string>();
            foreach (StackFrame frame in e.StackTrace?.CallFrames ?? new List<StackFrame>())
            {
                stackLines.Add($"{frame.FunctionName} at {frame.Url}:{frame.LineNumber}:{frame.ColumnNumber}");
            }
            string? stackTrace = string.Join("\n", stackLines);
        });
        #endregion
    }

    /// <summary>
    /// BeforeRequestSentEventArgs properties.
    /// </summary>
    public static void BeforeRequestSentEventArgsExample(BiDiDriver driver)
    {
        #region BeforeRequestSentEventArgs
        driver.Network.OnBeforeRequestSent.AddObserver((e) =>
        {
            string requestId = e.Request.RequestId;
            string url = e.Request.Url;
            string method = e.Request.Method;
            IList<ReadOnlyHeader> headers = e.Request.Headers;
            bool isBlocked = e.IsBlocked;    // True if intercepted
            string? contextId = e.BrowsingContextId;  // Null for a request with no browsing context
        });
        #endregion
    }

    /// <summary>
    /// ResponseCompletedEventArgs properties.
    /// </summary>
    public static void ResponseCompletedEventArgsExample(BiDiDriver driver)
    {
        #region ResponseCompletedEventArgs
        driver.Network.OnResponseCompleted.AddObserver((e) =>
        {
            RequestData request = e.Request;
            ResponseData response = e.Response;

            string url = response.Url;
            ulong status = response.Status;
            string statusText = response.StatusText;
            IList<ReadOnlyHeader> headers = response.Headers;
        });
        #endregion
    }

    /// <summary>
    /// Best practice - add observers before subscribing.
    /// </summary>
    public static async Task BestPracticeAddObserversFirst(
        BiDiDriver driver,
        Action<EntryAddedEventArgs> handler)
    {
        #region AddObserversBeforeSubscribing
        // ✅ Recommended: Add observer first, then subscribe
        driver.Log.OnEntryAdded.AddObserver(handler);

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
        await driver.Session.SubscribeAsync(subscribe);
        #endregion
    }

    /// <summary>
    /// Best practice - remove observers when done.
    /// </summary>
    public static async Task BestPracticeRemoveObservers(
        BiDiDriver driver,
        Action<EntryAddedEventArgs> handler)
    {
        #region RemoveObserversWhenDone
        EventObserver<EntryAddedEventArgs> observer =
            driver.Log.OnEntryAdded.AddObserver(handler);

        try
        {
            // Use observer
        }
        finally
        {
            observer.Unobserve();
        }
        #endregion
    }

    /// <summary>
    /// Best practice - use async mode for long operations.
    /// </summary>
    public static void BestPracticeAsyncMode(BiDiDriver driver)
    {
        #region UseAsyncModeforLongOperations
        // ✅ Good: Won't block message processing
        driver.Network.OnBeforeRequestSent.AddObserver(
            async (e) => await SlowOperationAsync(e),
            ObservableEventHandlerOptions.RunHandlerAsynchronously
        );
        #endregion
    }

    private static async Task SlowOperationAsync(BeforeRequestSentEventArgs e) { }

    /// <summary>
    /// Best practice - handle exceptions in observers.
    /// </summary>
    public static void BestPracticeHandleExceptions(
        BiDiDriver driver)
    {
        #region HandleExceptionsinObservers
        driver.Log.OnEntryAdded.AddObserver((e) =>
        {
            try
            {
                ProcessLogEntry(e);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Observer error: {ex.Message}");
            }
        });
        #endregion
    }

    private static async Task LogRequestAsync(string url) { }

    /// <summary>
    /// ObservableEventHandlerOptions enum values.
    /// </summary>
    public static void ObservableEventHandlerOptionsValues()
    {
        _ = ObservableEventHandlerOptions.RunHandlerSynchronously;
        _ = ObservableEventHandlerOptions.RunHandlerAsynchronously;
    }

    public interface IDbContextFactory<TContext>
    {
        Task<TContext> CreateDbContextAsync();
    }

    public class LogDbContext : IAsyncDisposable
    {
        public List<DbLogEntry> Logs { get; } = [];

        public Task SaveChangesAsync() => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    public class DbLogEntry
    {
        public LogLevel Level { get; set; }
        public string? Message { get; set; }
        public DateTime Timestamp { get; set; }
    }

    private static async Task ProcessRequestAsync(BeforeRequestSentEventArgs e) { }

    private static void ProcessLogEntry(EntryAddedEventArgs e) { }

    /// <summary>
    /// Basic data collector — add, navigate, drain once.
    /// </summary>
    public static async Task BasicDataCollector(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region BasicDataCollector
        // Create a data collector — no handler code required
        await using EventDataCollector<BeforeRequestSentEventArgs> collector =
            driver.Network.OnBeforeRequestSent.AddDataCollector();

        // Subscribe and trigger events
        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Network.OnBeforeRequestSent.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Wait for the page to load; by default, the command returns while it is still loading
        navParams.Wait = ReadinessState.Complete;
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Drain all events collected since the last call (empties the queue)
        IReadOnlyList<BeforeRequestSentEventArgs> requests = collector.GetCollectedEventData();
        Console.WriteLine($"Captured {requests.Count} requests");
        foreach (BeforeRequestSentEventArgs e in requests)
        {
            Console.WriteLine($"  {e.Request.Method} {e.Request.Url}");
        }
        #endregion
    }

    /// <summary>
    /// Data collector drain pattern — collect between two navigations.
    /// </summary>
    public static async Task DataCollectorDrainPattern(
        BiDiDriver driver,
        NavigateCommandParameters nav1,
        NavigateCommandParameters nav2)
    {
        #region DataCollectorDrainPattern
        await using EventDataCollector<BeforeRequestSentEventArgs> collector =
            driver.Network.OnBeforeRequestSent.AddDataCollector();

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Network.OnBeforeRequestSent.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // First navigation
        await driver.BrowsingContext.NavigateAsync(nav1);

        // Returns the requests that have arrived so far, and removes them from the collector
        IReadOnlyList<BeforeRequestSentEventArgs> requests1 = collector.GetCollectedEventData();

        // Second navigation
        await driver.BrowsingContext.NavigateAsync(nav2);

        // Returns the requests that arrived since, which may include late ones from page 1
        IReadOnlyList<BeforeRequestSentEventArgs> requests2 = collector.GetCollectedEventData();

        Console.WriteLine($"First drain: {requests1.Count} requests, second drain: {requests2.Count} requests");
        #endregion
    }

    /// <summary>
    /// EventDataCollector cleanup using await using.
    /// </summary>
    public static async Task DataCollectorCleanup(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region DataCollectorCleanup
        // await using ensures the collector is removed from the event when the scope exits
        await using EventDataCollector<EntryAddedEventArgs> collector =
            driver.Log.OnEntryAdded.AddDataCollector(description: "my log collector");

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Wait for the page to load; by default, the command returns while it is still loading
        navParams.Wait = ReadinessState.Complete;
        await driver.BrowsingContext.NavigateAsync(navParams);

        IReadOnlyList<EntryAddedEventArgs> entries = collector.GetCollectedEventData();
        Console.WriteLine($"Captured {entries.Count} log entries");

        // Collector automatically unregisters here — no memory leak
        #endregion
    }

    /// <summary>
    /// Data collector vs observer comparison.
    /// </summary>
    public static async Task DataCollectorVsObserver(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region DataCollectorVsObserver
        // Observer: react to each event immediately as it arrives
        driver.Log.OnEntryAdded.AddObserver((EntryAddedEventArgs e) =>
        {
            if (e.Level == LogLevel.Error)
            {
                Console.WriteLine($"ERROR: {e.Text}");
            }
        });

        // Data collector: accumulate events and inspect on demand
        await using EventDataCollector<BeforeRequestSentEventArgs> collector =
            driver.Network.OnBeforeRequestSent.AddDataCollector();

        SubscribeCommandParameters subscribe = new SubscribeCommandParameters(
            [
                driver.Log.OnEntryAdded.EventName,
                driver.Network.OnBeforeRequestSent.EventName,
            ]);
        await driver.Session.SubscribeAsync(subscribe);

        // Wait for the page to load; by default, the command returns while it is still loading
        navParams.Wait = ReadinessState.Complete;
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Inspect collected network data at a convenient time
        IReadOnlyList<BeforeRequestSentEventArgs> requests = collector.GetCollectedEventData();
        Console.WriteLine($"Page made {requests.Count} network requests");
        #endregion
    }

    /// <summary>
    /// Pattern 2 (revised): Collect network responses with EventDataCollector.
    /// </summary>
    public static async Task Pattern2CollectNetworkResponsesWithCollector(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region Pattern2-CollectNetworkResponsesWithCollector
        // Use a data collector to accumulate responses — no manual list or lock needed
        await using EventDataCollector<ResponseCompletedEventArgs> collector =
            driver.Network.OnResponseCompleted.AddDataCollector();

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Network.OnResponseCompleted.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Wait for the page to load; by default, the command returns while it is still loading
        navParams.Wait = ReadinessState.Complete;
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Drain all responses collected during the navigation
        IReadOnlyList<ResponseCompletedEventArgs> responses = collector.GetCollectedEventData();
        Console.WriteLine($"Collected {responses.Count} responses");
        foreach (ResponseCompletedEventArgs e in responses)
        {
            Console.WriteLine($"  {e.Response.Status} {e.Response.Url}");
        }
        #endregion
    }

    /// <summary>
    /// Data collector streaming via Events — react to each item as it arrives.
    /// </summary>
    public static async Task DataCollectorStreaming(
        BiDiDriver driver,
        NavigateCommandParameters navParams,
        CancellationToken cancellationToken)
    {
        #region DataCollectorStreaming
        await using EventDataCollector<EntryAddedEventArgs> collector =
            driver.Log.OnEntryAdded.AddDataCollector();

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        await driver.BrowsingContext.NavigateAsync(navParams);

        // Stream each log entry as it is buffered. Disposing the collector ends the loop; canceling the
        // token instead throws OperationCanceledException out of the enumerator, so catch it where the
        // cancellation is expected.
        await foreach (EntryAddedEventArgs entry in
            collector.Events.WithCancellation(cancellationToken))
        {
            Console.WriteLine($"[{entry.Level}] {entry.Text}");
        }
        #endregion
    }

    /// <summary>
    /// Data collector streaming with early exit via break.
    /// </summary>
    public static async Task DataCollectorStreamingWithBreak(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region DataCollectorStreamingWithBreak
        await using EventDataCollector<EntryAddedEventArgs> collector =
            driver.Log.OnEntryAdded.AddDataCollector();

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        await driver.BrowsingContext.NavigateAsync(navParams);

        // Collect entries until an entry at Error level arrives, then stop
        await foreach (EntryAddedEventArgs entry in collector.Events)
        {
            Console.WriteLine($"[{entry.Level}] {entry.Text}");
            if (entry.Level == LogLevel.Error)
            {
                break;
            }
        }
        #endregion
    }

    /// <summary>
    /// Data collector with a filter — only collect responses from a specific host.
    /// </summary>
    public static async Task DataCollectorFilteringAsync(
        BiDiDriver driver,
        NavigateCommandParameters navParams)
    {
        #region DataCollectorFiltering
        // Only accumulate responses whose URL contains "api.example.com"
        await using EventDataCollector<ResponseCompletedEventArgs> collector =
            driver.Network.OnResponseCompleted.AddDataCollector(
                filter: e => e.Response.Url.Contains("api.example.com"));

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Network.OnResponseCompleted.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Wait for the page to load; by default, the command returns while it is still loading
        navParams.Wait = ReadinessState.Complete;
        await driver.BrowsingContext.NavigateAsync(navParams);

        // Only API responses are in the list — all others were discarded at collection time
        IReadOnlyList<ResponseCompletedEventArgs> apiResponses = collector.GetCollectedEventData();
        Console.WriteLine($"API responses: {apiResponses.Count}");
        #endregion
    }

    /// <summary>
    /// ToObservable — basic IObservable subscription.
    /// </summary>
    public static async Task ToObservableBasic(BiDiDriver driver, NavigateCommandParameters navParams)
    {
        #region ToObservableBasic
        // ToObservable() wraps any ObservableEvent<T> as an IObservable<T>
        IObservable<EntryAddedEventArgs> observable = driver.Log.OnEntryAdded.ToObservable();

        // BCL IObservable<T>.Subscribe requires an IObserver<T> implementation.
        // With System.Reactive installed, convenient lambda overloads are also available.
        using IDisposable subscription = observable.Subscribe(new LogEntryObserver());

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        await driver.BrowsingContext.NavigateAsync(navParams);
        // Disposing subscription calls OnCompleted and removes it from the event
        #endregion
    }

    /// <summary>
    /// ToObservable — using System.Reactive operators.
    /// </summary>
    public static async Task ToObservableWithRx(BiDiDriver driver, NavigateCommandParameters navParams)
    {
        #region ToObservableWithRx
        // With System.Reactive installed, standard Rx operators become available.
        // Without it, pass any IObserver<T> implementation to Subscribe directly.
        IObservable<EntryAddedEventArgs> observable = driver.Log.OnEntryAdded.ToObservable();

        // With System.Reactive:
        // using IDisposable subscription = observable
        //     .Where(e => e.Level == LogLevel.Error)
        //     .Take(5)
        //     .Subscribe(e => Console.WriteLine($"Error: {e.Text}"));

        // Without System.Reactive:
        using IDisposable subscription = observable.Subscribe(new LogEntryObserver());

        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
        await driver.Session.SubscribeAsync(subscribe);
        await driver.BrowsingContext.NavigateAsync(navParams);
        #endregion
    }

    /// <summary>
    /// ToObservable — awaiting delivery completion after disposing the subscription handle.
    /// </summary>
    public static async Task ToObservableCompletionTask(BiDiDriver driver)
    {
        #region ToObservableCompletionTask
        IObservable<EntryAddedEventArgs> observable = driver.Log.OnEntryAdded.ToObservable();

        // The BCL Subscribe signature returns IDisposable, so cast to reach CompletionTask.
        ObservableEventSubscription<EntryAddedEventArgs> subscription =
            (ObservableEventSubscription<EntryAddedEventArgs>)observable.Subscribe(new LogEntryObserver());

        // ... receive events ...
        subscription.Dispose();

        // CompletionTask completes once OnCompleted has returned; the observer is now quiescent.
        await subscription.CompletionTask;
        #endregion
    }

    private sealed class LogEntryObserver : IObserver<EntryAddedEventArgs>
    {
        public void OnNext(EntryAddedEventArgs e) => Console.WriteLine($"[{e.Level}] {e.Text}");

        public void OnError(Exception ex) => Console.WriteLine($"Observer error: {ex.Message}");

        public void OnCompleted() => Console.WriteLine("Subscription ended");
    }

    /// <summary>
    /// All seven driver-level observable events — no session.SubscribeAsync required.
    /// </summary>
    public static void DriverLevelEventsListing(BiDiDriver driver)
    {
        #region DriverLevelEventsListing
        // These events do not require session.SubscribeAsync — they are library-internal signals
        _ = driver.OnEventReceived;             // Every protocol event, after module dispatch
        _ = driver.OnUnexpectedErrorReceived;   // Error with no matching pending command
        _ = driver.OnUnknownMessageReceived;    // Message that did not match any protocol structure
        _ = driver.OnEventHandlerErrorOccurred; // An observer threw an exception
        _ = driver.OnLogMessage;                // A library-internal log message
        _ = driver.OnTransportDisconnected;     // The session is over, however it ended
        _ = driver.OnConnectionLost;            // The connection ended without StopAsync
        #endregion
    }

    /// <summary>
    /// OnTransportDisconnected — learn that the session is over, and why.
    /// </summary>
    public static void OnTransportDisconnectedSample(BiDiDriver driver)
    {
        #region OnTransportDisconnected
        driver.OnTransportDisconnected.AddObserver((TransportDisconnectedEventArgs e) =>
        {
            Console.WriteLine($"Session over: {e.Reason}");
        });
        #endregion
    }

    /// <summary>
    /// OnConnectionLost — learn that the browser has gone away without sending a command.
    /// </summary>
    public static void OnConnectionLostSample(BiDiDriver driver)
    {
        #region OnConnectionLost
        driver.OnConnectionLost.AddObserver((ConnectionLostEventArgs e) =>
        {
            // For example, "Remote end closed the connection" when the browser exits
            Console.WriteLine($"Connection lost: {e.Exception.Message}");
        });
        // No session.SubscribeAsync needed, and StopAsync does not raise it
        #endregion
    }

    /// <summary>
    /// OnEventReceived — observe every protocol event as it arrives.
    /// </summary>
    public static async Task OnEventReceivedSample(BiDiDriver driver)
    {
        #region OnEventReceived
        driver.OnEventReceived.AddObserver((EventReceivedEventArgs e) =>
        {
            Console.WriteLine($"Event received: {e.EventName}");
            Console.WriteLine($"Event data type: {e.EventData?.GetType().Name ?? "null"}");
        });
        // Fires for every protocol event that arrives, but the browser sends only those subscribed to
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName));
        #endregion
    }

    /// <summary>
    /// OnUnexpectedErrorReceived — observe error responses that have no matching command.
    /// </summary>
    public static void OnUnexpectedErrorReceivedSample(BiDiDriver driver)
    {
        #region OnUnexpectedErrorReceived
        driver.OnUnexpectedErrorReceived.AddObserver((ErrorReceivedEventArgs e) =>
        {
            Console.WriteLine($"Unexpected error: {e.ErrorData.ErrorCode} — {e.ErrorData.ErrorMessage}");
            if (e.ErrorData.StackTrace is string stackTrace)
            {
                Console.WriteLine($"Stack trace: {stackTrace}");
            }
        });
        #endregion
    }

    /// <summary>
    /// OnUnknownMessageReceived — observe messages that do not match any protocol structure.
    /// </summary>
    public static void OnUnknownMessageReceivedSample(BiDiDriver driver)
    {
        #region OnUnknownMessageReceived
        driver.OnUnknownMessageReceived.AddObserver((UnknownMessageReceivedEventArgs e) =>
        {
            Console.WriteLine($"Unknown message: {e.Message}");
        });
        #endregion
    }

    /// <summary>
    /// OnEventHandlerErrorOccurred — observe errors thrown by any observable event observer.
    /// </summary>
    public static void OnEventHandlerErrorOccurredSample(BiDiDriver driver)
    {
        #region OnEventHandlerErrorOccurred
        driver.OnEventHandlerErrorOccurred.AddObserver((EventHandlerErrorOccurredEventArgs e) =>
        {
            EventObserverErrorInfo info = e.ErrorInfo;
            Console.WriteLine($"Observer error on event: {info.ObservableEventName}");
            Console.WriteLine($"Observer ID: {info.ObserverId}");
            Console.WriteLine($"Observer description: {info.ObserverDescription}");
            Console.WriteLine($"Async handler: {info.IsAsynchronousHandler}");
            Console.WriteLine($"Faulted after return: {info.FaultOccurredAfterHandlerReturned}");
            Console.WriteLine($"Exception: {info.Exception.Message}");
        });
        #endregion
    }

    /// <summary>
    /// OnLogMessage — observe library-internal log messages.
    /// </summary>
    public static void OnLogMessageSample(BiDiDriver driver)
    {
        #region OnLogMessage
        driver.OnLogMessage.AddObserver((LogMessageEventArgs e) =>
        {
            // Level is WebDriverBiDiLogLevel: Trace, Debug, Info, Warn, Error, Fatal
            // ComponentName identifies which part of the library emitted the message
            if (e.Level >= WebDriverBiDiLogLevel.Warn)
            {
                Console.WriteLine($"[{e.Timestamp:HH:mm:ss}] [{e.Level}] [{e.ComponentName}] {e.Message}");
            }
        });
        // Note: this is the library's internal log, not browser console messages.
        // For browser console messages, use driver.Log.OnEntryAdded instead.
        #endregion
    }

    /// <summary>
    /// BrowsingContext module observable events.
    /// </summary>
    public static void BrowsingContextEvents(BiDiDriver driver)
    {
        #region BrowsingContextEvents
        _ = driver.BrowsingContext.OnLoad;
        _ = driver.BrowsingContext.OnDomContentLoaded;
        _ = driver.BrowsingContext.OnNavigationStarted;
        _ = driver.BrowsingContext.OnNavigationCommitted;
        _ = driver.BrowsingContext.OnNavigationAborted;
        _ = driver.BrowsingContext.OnNavigationFailed;
        _ = driver.BrowsingContext.OnFragmentNavigated;
        _ = driver.BrowsingContext.OnHistoryUpdated;
        _ = driver.BrowsingContext.OnDownloadWillBegin;
        _ = driver.BrowsingContext.OnDownloadEnd;
        _ = driver.BrowsingContext.OnContextCreated;
        _ = driver.BrowsingContext.OnContextDestroyed;
        _ = driver.BrowsingContext.OnUserPromptOpened;
        _ = driver.BrowsingContext.OnUserPromptClosed;
        #endregion
    }

    /// <summary>
    /// BrowsingContext navigation committed, history updated, and download events.
    /// </summary>
    public static void BrowsingContextNavigationAndDownloadEvents(BiDiDriver driver)
    {
        #region BrowsingContextNavigationAndDownloadEvents
        // Navigation committed - fired when the browser commits to the navigation
        driver.BrowsingContext.OnNavigationCommitted.AddObserver((NavigationEventArgs e) =>
        {
            Console.WriteLine($"Navigation committed to: {e.Url}");
        });

        // History updated - fired when the page changes its URL without loading, as with pushState and replaceState
        driver.BrowsingContext.OnHistoryUpdated.AddObserver((HistoryUpdatedEventArgs e) =>
        {
            Console.WriteLine($"History updated: {e.Url} in context {e.BrowsingContextId}");
        });

        // Download will begin - fired when a download is about to start
        driver.BrowsingContext.OnDownloadWillBegin.AddObserver((DownloadWillBeginEventArgs e) =>
        {
            Console.WriteLine($"Download starting: {e.SuggestedFileName} from {e.Url}");
        });

        // Download end - fired when a download completes or is canceled
        driver.BrowsingContext.OnDownloadEnd.AddObserver((DownloadEndEventArgs e) =>
        {
            string filePath = (e as DownloadCompleteEventArgs)?.FilePath ?? "N/A";
            Console.WriteLine($"Download ended: {e.Status}, path: {filePath}");
        });
        #endregion
    }

    /// <summary>
    /// Network module observable events.
    /// </summary>
    public static void NetworkEvents(BiDiDriver driver)
    {
        #region NetworkEvents
        _ = driver.Network.OnBeforeRequestSent;
        _ = driver.Network.OnResponseStarted;
        _ = driver.Network.OnResponseCompleted;
        _ = driver.Network.OnFetchError;
        _ = driver.Network.OnAuthRequired;
        #endregion
    }

    /// <summary>
    /// Log module observable events.
    /// </summary>
    public static void LogEvents(BiDiDriver driver)
    {
        #region LogEvents
        _ = driver.Log.OnEntryAdded;
        #endregion
    }

    /// <summary>
    /// Script module observable events.
    /// </summary>
    public static void ScriptEvents(BiDiDriver driver)
    {
        #region ScriptEvents
        _ = driver.Script.OnMessage;
        _ = driver.Script.OnRealmCreated;
        _ = driver.Script.OnRealmDestroyed;
        #endregion
    }

    /// <summary>
    /// Input module observable events.
    /// </summary>
    public static void InputEvents(BiDiDriver driver)
    {
        #region InputEvents
        _ = driver.Input.OnFileDialogOpened;
        #endregion
    }

    /// <summary>
    /// Speculation module observable events.
    /// </summary>
    public static void SpeculationEvents(BiDiDriver driver)
    {
        #region SpeculationEvents
        _ = driver.Speculation.OnPrefetchStatusUpdated;
        #endregion
    }

    /// <summary>
    /// Bluetooth module observable events.
    /// </summary>
    public static void BluetoothEvents(BiDiDriver driver)
    {
        #region BluetoothEvents
        _ = driver.Bluetooth.OnCharacteristicEventGenerated;
        _ = driver.Bluetooth.OnDescriptorEventGenerated;
        _ = driver.Bluetooth.OnGattConnectionAttempted;
        _ = driver.Bluetooth.OnRequestDevicePromptUpdated;
        #endregion
    }
}

#pragma warning restore CS1591 // Missing XML comment for publicly visible type or member
#pragma warning restore CS0168 // Variable declared but never used
#pragma warning restore CS0219 // Variable assigned but never used
