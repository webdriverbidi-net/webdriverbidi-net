// <copyright file="PreloadScriptSamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/examples/preload-scripts.md

namespace WebDriverBiDi.Docs.Code.Script;

using System.Collections.Generic;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;

/// <summary>
/// Snippets for preload scripts documentation. Compiled at build time to prevent API drift.
/// </summary>
public static class PreloadScriptSamples
{
    /// <summary>
    /// Example 1: Basic preload script that creates a utility object.
    /// </summary>
    public static async Task BasicPreloadScript()
    {
        #region BasicPreloadScript
        string webSocketUrl = "ws://localhost:9515/session/YOUR-SESSION-ID";
        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

        try
        {
            await driver.StartAsync(webSocketUrl);
            Console.WriteLine("Connected to browser");

            GetTreeCommandResult tree = await driver.BrowsingContext.GetTreeAsync(
                new GetTreeCommandParameters());
            string contextId = tree.ContextTree[0].BrowsingContextId;

            // Add a preload script that creates a utility object
            Console.WriteLine("Adding preload script...");
            string preloadScript = """
                () => {
                    window.myUtils = {
                        getElementText: (selector) => {
                            const element = document.querySelector(selector);
                            return element ? element.textContent : null;
                        },
                        clickElement: (selector) => {
                            const element = document.querySelector(selector);
                            if (element) {
                                element.click();
                                return true;
                            }
                            return false;
                        }
                    };
                    console.log('Preload script: utilities injected');
                }
                """;

            AddPreloadScriptCommandParameters preloadParams =
                new AddPreloadScriptCommandParameters(preloadScript);

            AddPreloadScriptCommandResult preloadResult =
                await driver.Script.AddPreloadScriptAsync(preloadParams);

            Console.WriteLine($"Preload script added: {preloadResult.PreloadScriptId}");

            // Navigate - the preload script will run before page scripts
            Console.WriteLine("\nNavigating to example.com...");
            await driver.BrowsingContext.NavigateAsync(
                new NavigateCommandParameters(contextId, "https://example.com")
                { Wait = ReadinessState.Complete });

            // Use the injected utilities
            Console.WriteLine("\nUsing preload script utilities...");

            EvaluateCommandParameters evalParams = new EvaluateCommandParameters(
                "window.myUtils.getElementText('h1')",
                new ContextTarget(contextId),
                true);

            EvaluateResult result = await driver.Script.EvaluateAsync(evalParams);

            if (result is EvaluateResultSuccess success &&
                success.Result is StringRemoteValue textValue)
            {
                string heading = textValue.Value;
                Console.WriteLine($"Page heading: {heading}");
            }

            // Clean up
            await driver.Script.RemovePreloadScriptAsync(
                new RemovePreloadScriptCommandParameters(preloadResult.PreloadScriptId));

            Console.WriteLine("\n✓ Preload script example complete");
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
    /// Example 2: Preload script with channel communication.
    /// </summary>
    public static async Task PreloadScriptWithChannel(BiDiDriver driver, string contextId)
    {
        #region PreloadScriptwithChannel
        // Set up message handler
        TaskCompletionSource<string> pageLoadedSignal =
            new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        driver.Script.OnMessage.AddObserver((MessageEventArgs e) =>
        {
            if (e.ChannelId == "pageLoadChannel")
            {
                Console.WriteLine($"📨 Received message from preload script");

                if (e.Data.Type == RemoteValueType.Object &&
                    e.Data is KeyValuePairCollectionRemoteValue dataRemoteValue &&
                    dataRemoteValue.Value is RemoteValueDictionary data)
                {
                    Console.WriteLine($"Page ready: {data["ready"].As<BooleanRemoteValue>().Value}");
                    Console.WriteLine($"Load time: {data["loadTime"].As<NumberRemoteValue>().Value}ms");

                    // Every page and frame that loads sends a message; only the first sets the result
                    pageLoadedSignal.TrySetResult("complete");
                }
            }
        });

        // Subscribe to script messages
        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Script.OnMessage.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Add preload script with channel
        string preloadScript = """
            (channel) => {
                const startTime = Date.now();
                
                window.addEventListener('load', () => {
                    const loadTime = Date.now() - startTime;
                    channel({
                        ready: true,
                        loadTime: loadTime,
                        url: window.location.href
                    });
                });
            }
            """;

        ChannelValue channel = new ChannelValue(new ChannelProperties("pageLoadChannel"));

        AddPreloadScriptCommandParameters preloadParams =
            new AddPreloadScriptCommandParameters(preloadScript);
        preloadParams.Arguments.Add(channel);

        AddPreloadScriptCommandResult preloadResult =
            await driver.Script.AddPreloadScriptAsync(preloadParams);

        Console.WriteLine("Preload script with channel added");

        // Navigate
        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com")
            { Wait = ReadinessState.Complete });

        // Wait for signal from preload script
        await pageLoadedSignal.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Console.WriteLine("✅ Page load detected by preload script");
        #endregion
    }

    /// <summary>
    /// Example 3: Wait for element with preload script.
    /// </summary>
    public static async Task WaitForElementPreloadScript(BiDiDriver driver, string contextId)
    {
        #region WaitforElementPreloadScript
        // This preload script waits for a specific element to appear
        string waitForElementScript = """
            (channel) => {
                const checkForElement = () => {
                    const element = document.querySelector('.dynamic-content');
                    if (element) {
                        channel({
                            found: true,
                            text: element.textContent,
                            timestamp: Date.now()
                        });
                    } else {
                        // Check again in 100ms
                        setTimeout(checkForElement, 100);
                    }
                };
                
                // Start checking when DOM is ready
                if (document.readyState === 'loading') {
                    document.addEventListener('DOMContentLoaded', checkForElement);
                } else {
                    checkForElement();
                }
            }
            """;

        TaskCompletionSource<RemoteValueDictionary> elementFoundSignal =
            new TaskCompletionSource<RemoteValueDictionary>(TaskCreationOptions.RunContinuationsAsynchronously);

        driver.Script.OnMessage.AddObserver((MessageEventArgs e) =>
        {
            if (e.ChannelId == "elementWatcher" &&
                e.Data is KeyValuePairCollectionRemoteValue dataRemoteValue &&
                dataRemoteValue.Value is RemoteValueDictionary data)
            {
                elementFoundSignal.TrySetResult(data);
            }
        });

        ChannelValue channel = new ChannelValue(new ChannelProperties("elementWatcher"));

        AddPreloadScriptCommandParameters preloadParams =
            new AddPreloadScriptCommandParameters(waitForElementScript);
        preloadParams.Arguments.Add(channel);

        await driver.Script.AddPreloadScriptAsync(preloadParams);

        // Navigate to page with dynamic content
        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com/dynamic")
            { Wait = ReadinessState.Complete });

        // Wait for element (with timeout)
        Task<RemoteValueDictionary> elementTask = elementFoundSignal.Task;
        Task timeoutTask = Task.Delay(TimeSpan.FromSeconds(30));

        if (await Task.WhenAny(elementTask, timeoutTask) == elementTask)
        {
            RemoteValueDictionary data = await elementTask;
            Console.WriteLine($"✅ Element found: {data["text"].As<StringRemoteValue>().Value}");
        }
        else
        {
            Console.WriteLine("❌ Timeout waiting for element");
        }

        #endregion
    }

    /// <summary>
    /// Example 4: Sandbox isolation.
    /// </summary>
    public static async Task SandboxedPreloadScript(BiDiDriver driver, string contextId)
    {
        #region SandboxedPreloadScript
        // This preload script waits for a specific element to appear
        string waitForElementScript = """
            (channel) => {
                // A global that only scripts in the same sandbox can see
                globalThis.elementWatcherInstalled = true;

                const checkForElement = () => {
                    const element = document.querySelector('.dynamic-content');
                    if (element) {
                        channel({
                            found: true,
                            text: element.textContent,
                            timestamp: Date.now()
                        });
                    } else {
                        // Check again in 100ms
                        setTimeout(checkForElement, 100);
                    }
                };
                
                // Start checking when DOM is ready
                if (document.readyState === 'loading') {
                    document.addEventListener('DOMContentLoaded', checkForElement);
                } else {
                    checkForElement();
                }
            }
            """;

        TaskCompletionSource<RemoteValueDictionary> elementFoundSignal =
            new TaskCompletionSource<RemoteValueDictionary>(TaskCreationOptions.RunContinuationsAsynchronously);

        driver.Script.OnMessage.AddObserver((MessageEventArgs e) =>
        {
            if (e.ChannelId == "elementWatcher" &&
                e.Data is KeyValuePairCollectionRemoteValue dataRemoteValue &&
                dataRemoteValue.Value is RemoteValueDictionary data)
            {
                elementFoundSignal.TrySetResult(data);
            }
        });

        ChannelValue channel = new ChannelValue(new ChannelProperties("elementWatcher"));

        // Running the script in a named sandbox isolates it from the page's own JavaScript. It
        // still sees the page's DOM, but its globals (and any it creates) are invisible to the
        // page's scripts, so neither side can observe or interfere with the other.
        AddPreloadScriptCommandParameters preloadParams =
            new AddPreloadScriptCommandParameters(waitForElementScript)
            {
                Sandbox = "elementWatcherSandbox"
            };
        preloadParams.Arguments.Add(channel);

        await driver.Script.AddPreloadScriptAsync(preloadParams);

        // Navigate to page with dynamic content
        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com/dynamic")
            { Wait = ReadinessState.Complete });

        // Wait for element (with timeout)
        Task<RemoteValueDictionary> elementTask = elementFoundSignal.Task;
        Task timeoutTask = Task.Delay(TimeSpan.FromSeconds(30));

        if (await Task.WhenAny(elementTask, timeoutTask) == elementTask)
        {
            RemoteValueDictionary data = await elementTask;
            Console.WriteLine($"✅ Element found: {data["text"].As<StringRemoteValue>().Value}");
        }
        else
        {
            Console.WriteLine("❌ Timeout waiting for element");
        }

        // A later evaluation that must see the preload script's globals has to target the same
        // sandbox; evaluated against the page instead, elementWatcherInstalled is undefined.
        EvaluateResult sandboxState = await driver.Script.EvaluateAsync(
            new EvaluateCommandParameters(
                "typeof elementWatcherInstalled",
                new ContextTarget(contextId) { Sandbox = "elementWatcherSandbox" },
                true));
        #endregion
    }

    /// <summary>
    /// Example 5: Intercept page behavior (fetch).
    /// </summary>
    public static async Task InterceptFetchPreloadScript(BiDiDriver driver, string contextId)
    {
        #region InterceptFetchPreloadScript
        // Preload script that intercepts fetch calls
        string interceptFetchScript = """
            (channel) => {
                const originalFetch = window.fetch;
                
                window.fetch = async function(...args) {
                    // The first argument can be a string, a URL or a Request; always send a string
                    const url = args[0] instanceof Request ? args[0].url : String(args[0]);
                    channel({
                        type: 'fetch',
                        url: url,
                        timestamp: Date.now()
                    });
                    
                    return originalFetch.apply(this, args);
                };
                
                console.log('Fetch interceptor installed');
            }
            """;

        // A data collector accumulates the channel's messages safely for later inspection
        using EventDataCollector<MessageEventArgs> fetchCollector =
            driver.Script.OnMessage.AddDataCollector(e => e.ChannelId == "fetchInterceptor");

        ChannelValue channel = new ChannelValue(new ChannelProperties("fetchInterceptor"));

        AddPreloadScriptCommandParameters preloadParams =
            new AddPreloadScriptCommandParameters(interceptFetchScript);
        preloadParams.Arguments.Add(channel);

        await driver.Script.AddPreloadScriptAsync(preloadParams);

        // Navigate to page that makes fetch calls
        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://jsonplaceholder.typicode.com")
            { Wait = ReadinessState.Complete });

        // Fetches made while the page loaded have been reported by now; later ones are collected too
        IReadOnlyList<MessageEventArgs> fetchCalls = fetchCollector.TakeCollectedEventData();
        foreach (MessageEventArgs e in fetchCalls)
        {
            if (e.Data.As<KeyValuePairCollectionRemoteValue>().Value is RemoteValueDictionary data)
            {
                Console.WriteLine($"🌐 Fetch intercepted: {data["url"].As<StringRemoteValue>().Value}");
            }
        }

        Console.WriteLine($"\n📊 Total fetch calls: {fetchCalls.Count}");
        #endregion
    }

    /// <summary>
    /// Example 6: Performance monitoring.
    /// </summary>
    public static async Task PerformanceMonitorPreloadScript(BiDiDriver driver, string contextId)
    {
        #region PerformanceMonitorPreloadScript
        string performanceMonitorScript = """
            (channel) => {
                window.addEventListener('load', () => {
                    // loadEventEnd stays 0 until the load handlers have returned, so read it afterward
                    setTimeout(() => {
                        const perfData = performance.getEntriesByType('navigation')[0];

                        channel({
                            domContentLoaded: perfData.domContentLoadedEventEnd - perfData.domContentLoadedEventStart,
                            loadComplete: perfData.loadEventEnd - perfData.loadEventStart,
                            domInteractive: perfData.domInteractive - perfData.fetchStart,
                            totalTime: perfData.loadEventEnd - perfData.fetchStart
                        });
                    }, 0);
                });
            }
            """;

        TaskCompletionSource<RemoteValueDictionary> performanceDataSource =
            new TaskCompletionSource<RemoteValueDictionary>(TaskCreationOptions.RunContinuationsAsynchronously);

        driver.Script.OnMessage.AddObserver((MessageEventArgs e) =>
        {
            if (e.ChannelId == "performanceMonitor" &&
                e.Data.As<KeyValuePairCollectionRemoteValue>().Value is RemoteValueDictionary data)
            {
                performanceDataSource.TrySetResult(data);
            }
        });

        ChannelValue channel = new ChannelValue(new ChannelProperties("performanceMonitor"));

        AddPreloadScriptCommandParameters preloadParams =
            new AddPreloadScriptCommandParameters(performanceMonitorScript);
        preloadParams.Arguments.Add(channel);

        await driver.Script.AddPreloadScriptAsync(preloadParams);

        // Navigate
        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com")
            { Wait = ReadinessState.Complete });

        // The script reports just after the load event, so wait for its message
        RemoteValueDictionary performanceData =
            await performanceDataSource.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Console.WriteLine("\n⏱️ Performance Metrics:");
        Console.WriteLine($"  DOM Content Loaded: {performanceData["domContentLoaded"].As<NumberRemoteValue>().Value}ms");
        Console.WriteLine($"  Load Complete: {performanceData["loadComplete"].As<NumberRemoteValue>().Value}ms");
        Console.WriteLine($"  DOM Interactive: {performanceData["domInteractive"].As<NumberRemoteValue>().Value}ms");
        Console.WriteLine($"  Total Time: {performanceData["totalTime"].As<NumberRemoteValue>().Value}ms");
        #endregion
    }

    /// <summary>
    /// Example 7: Multiple preload scripts.
    /// </summary>
    public static async Task MultiplePreloadScripts(BiDiDriver driver)
    {
        #region MultiplePreloadScripts
        // Script 1: Utilities
        string utilitiesScript = """
            () => {
                window.testUtils = {
                    highlight: (element) => {
                        element.style.border = '2px solid red';
                    }
                };
            }
            """;

        // Script 2: Monitoring
        string monitoringScript = """
            (channel) => {
                window.addEventListener('click', (e) => {
                    channel({
                        type: 'click',
                        target: e.target.tagName,
                        x: e.clientX,
                        y: e.clientY
                    });
                });
            }
            """;

        // Add both scripts
        AddPreloadScriptCommandResult utils = await driver.Script.AddPreloadScriptAsync(
            new AddPreloadScriptCommandParameters(utilitiesScript));

        ChannelValue channel = new ChannelValue(new ChannelProperties("clickMonitor"));
        AddPreloadScriptCommandParameters monitorParams =
            new AddPreloadScriptCommandParameters(monitoringScript);
        monitorParams.Arguments.Add(channel);

        AddPreloadScriptCommandResult monitor = await driver.Script.AddPreloadScriptAsync(monitorParams);

        Console.WriteLine("Multiple preload scripts added");

        // Both scripts will run on every navigation
        #endregion
    }

    /// <summary>
    /// Pattern: Conditional preload scripts (limit to specific contexts).
    /// </summary>
    public static async Task ConditionalPreloadScripts(
        BiDiDriver driver,
        string contextId,
        string preloadScript)
    {
        #region ConditionalPreloadScripts
        // Add preload script only for specific contexts
        AddPreloadScriptCommandParameters preloadParams =
            new AddPreloadScriptCommandParameters(preloadScript);

        // Limit to specific contexts
        preloadParams.BrowsingContextIds.Add(contextId);

        AddPreloadScriptCommandResult result =
            await driver.Script.AddPreloadScriptAsync(preloadParams);

        // Script will only run in the specified context
        #endregion
    }

    /// <summary>
    /// Pattern: Temporary preload script (remove when done).
    /// </summary>
    public static async Task TemporaryPreloadScript(
        BiDiDriver driver,
        AddPreloadScriptCommandParameters preloadParams,
        NavigateCommandParameters navParams1,
        NavigateCommandParameters navParams2)
    {
        #region TemporaryPreloadScript
        // Add preload script
        AddPreloadScriptCommandResult preloadResult =
            await driver.Script.AddPreloadScriptAsync(preloadParams);

        try
        {
            // Use preload script for several navigations
            await driver.BrowsingContext.NavigateAsync(navParams1);
            await driver.BrowsingContext.NavigateAsync(navParams2);
        }
        finally
        {
            // Remove when done
            await driver.Script.RemovePreloadScriptAsync(
                new RemovePreloadScriptCommandParameters(preloadResult.PreloadScriptId));
        }

        // Future navigations won't have the preload script
        #endregion
    }
}

