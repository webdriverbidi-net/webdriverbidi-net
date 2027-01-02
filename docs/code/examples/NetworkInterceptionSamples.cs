// <copyright file="NetworkInterceptionSamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/examples/network-interception.md

namespace WebDriverBiDi.Docs.Code.Examples;

using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Network;
using WebDriverBiDi.Session;

/// <summary>
/// Snippets for network interception documentation. Compiled at build time to prevent API drift.
/// </summary>
public static class NetworkInterceptionSamples
{
    /// <summary>
    /// Example 1: Basic network interception.
    /// </summary>
    public static async Task BasicNetworkInterception()
    {
        #region BasicNetworkInterception
        string webSocketUrl = "ws://localhost:9515/session/YOUR-SESSION-ID";
        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

        try
        {
            await driver.StartAsync(webSocketUrl);
            Console.WriteLine("Connected to browser");

            GetTreeCommandResult tree = await driver.BrowsingContext.GetTreeAsync(
                new GetTreeCommandParameters());
            string contextId = tree.ContextTree[0].BrowsingContextId;

            // Set up intercept for all requests
            Console.WriteLine("Setting up network intercept...");
            AddInterceptCommandParameters addIntercept =
                new AddInterceptCommandParameters(InterceptPhase.BeforeRequestSent);
            addIntercept.BrowsingContextIds.Add(contextId);

            AddInterceptCommandResult interceptResult =
                await driver.Network.AddInterceptAsync(addIntercept);
            Console.WriteLine($"Intercept ID: {interceptResult.InterceptId}");

            // Handle intercepted requests
            driver.Network.OnBeforeRequestSent.AddObserver(async (BeforeRequestSentEventArgs e) =>
            {
                await Task.Yield(); // Leave the dispatching thread before issuing a command
                if (e.IsBlocked)
                {
                    Console.WriteLine($"Intercepted: {e.Request.Method} {e.Request.Url}");

                    // Continue request (allow it through)
                    ContinueRequestCommandParameters continueParams =
                        new ContinueRequestCommandParameters(e.Request.RequestId);

                    await driver.Network.ContinueRequestAsync(continueParams);
                }
                else
                {
                    Console.WriteLine($"Request: {e.Request.Method} {e.Request.Url}");
                }
            },
            ObservableEventHandlerOptions.RunHandlerAsynchronously);

            // Subscribe to network events
            SubscribeCommandParameters subscribe = new SubscribeCommandParameters(
                [
                    driver.Network.OnBeforeRequestSent.EventName,
                    driver.Network.OnResponseCompleted.EventName
                ]
            );
            await driver.Session.SubscribeAsync(subscribe);

            // Navigate
            Console.WriteLine("\nNavigating to example.com...");
            await driver.BrowsingContext.NavigateAsync(
                new NavigateCommandParameters(contextId, "https://example.com")
                { Wait = ReadinessState.Complete });

            Console.WriteLine("\n✓ Navigation complete");
            Console.WriteLine("\nPress any key to exit...");
            Console.ReadKey();

            // Clean up
            await driver.Network.RemoveInterceptAsync(
                new RemoveInterceptCommandParameters(interceptResult.InterceptId));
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
    /// Example 2: Blocking ad domains.
    /// </summary>
    public static async Task BlockingAdDomains(BiDiDriver driver)
    {
        #region BlockingAdDomains
        // Host names to block. A pattern matches a host name exactly, not its subdomains, so list each one
        // the page uses.
        List<string> adDomains = new List<string>
        {
            "securepubads.g.doubleclick.net",
            "pagead2.googlesyndication.com",
            "www.google-analytics.com",
            "connect.facebook.net",
            "platform.twitter.com"
        };

        // Set up intercept with URL patterns
        AddInterceptCommandParameters addIntercept =
            new AddInterceptCommandParameters(InterceptPhase.BeforeRequestSent);

        foreach (string domain in adDomains)
        {
            addIntercept.UrlPatterns.Add(new UrlPatternPattern
            {
                HostName = domain
            });
        }

        await driver.Network.AddInterceptAsync(addIntercept);

        // Block matching requests
        driver.Network.OnBeforeRequestSent.AddObserver(async (BeforeRequestSentEventArgs e) =>
        {
            await Task.Yield(); // Leave the dispatching thread before issuing a command
            if (e.IsBlocked)
            {
                Console.WriteLine($"🚫 Blocking: {e.Request.Url}");

                FailRequestCommandParameters failParams =
                    new FailRequestCommandParameters(e.Request.RequestId);

                await driver.Network.FailRequestAsync(failParams);
            }
        },
        ObservableEventHandlerOptions.RunHandlerAsynchronously);

        Console.WriteLine("Ad blocking enabled");
        #endregion
    }

    /// <summary>
    /// Example 3: Mocking API responses.
    /// </summary>
    public static async Task MockingApiResponses(BiDiDriver driver)
    {
        #region MockingAPIResponses
        // Set up intercept for API endpoints
        AddInterceptCommandParameters addIntercept =
            new AddInterceptCommandParameters(InterceptPhase.BeforeRequestSent);
        addIntercept.UrlPatterns.AddRange(
        [
            new UrlPatternPattern { PathName = "/api/users" },
            new UrlPatternPattern { PathName = "/api/settings" }
        ]);

        await driver.Network.AddInterceptAsync(addIntercept);

        // Mock API responses
        Dictionary<string, string> mockResponses = new Dictionary<string, string>
        {
            { "/api/users", @"{
                ""users"": [
                    {""id"": 1, ""name"": ""Alice"", ""email"": ""alice@example.com""},
                    {""id"": 2, ""name"": ""Bob"", ""email"": ""bob@example.com""}
                ]
            }" },
            { "/api/settings", @"{
                ""theme"": ""dark"",
                ""language"": ""en"",
                ""notifications"": true
            }" }
        };

        driver.Network.OnBeforeRequestSent.AddObserver(async (BeforeRequestSentEventArgs e) =>
        {
            await Task.Yield(); // Leave the dispatching thread before issuing a command
            if (e.IsBlocked)
            {
                Uri uri = new Uri(e.Request.Url);
                string path = uri.AbsolutePath;

                if (mockResponses.TryGetValue(path, out string? mockData))
                {
                    Console.WriteLine($"🎭 Mocking: {path}");

                    ProvideResponseCommandParameters provideParams =
                        new ProvideResponseCommandParameters(e.Request.RequestId)
                        {
                            StatusCode = 200,
                            ReasonPhrase = "OK",
                            Body = BytesValue.FromString(mockData)
                        };

                    provideParams.Headers =
                    [
                        new Header("Content-Type", "application/json"),
                        new Header("X-Mocked", "true"),
                    ];

                    await driver.Network.ProvideResponseAsync(provideParams);
                }
                else
                {
                    // Not a mocked endpoint, continue normally
                    await driver.Network.ContinueRequestAsync(
                        new ContinueRequestCommandParameters(e.Request.RequestId));
                }
            }
        },
        ObservableEventHandlerOptions.RunHandlerAsynchronously);

        Console.WriteLine("API mocking enabled");
        #endregion
    }

    /// <summary>
    /// Example 4: Adding custom headers.
    /// </summary>
    public static async Task AddingCustomHeaders(BiDiDriver driver)
    {
        #region AddingCustomHeaders
        // Set up intercept
        AddInterceptCommandParameters addIntercept =
            new AddInterceptCommandParameters(InterceptPhase.BeforeRequestSent);
        await driver.Network.AddInterceptAsync(addIntercept);

        // Add custom headers to all requests
        driver.Network.OnBeforeRequestSent.AddObserver(async (BeforeRequestSentEventArgs e) =>
        {
            await Task.Yield(); // Leave the dispatching thread before issuing a command
            if (e.IsBlocked)
            {
                Console.WriteLine($"Adding headers to: {e.Request.Url}");

                ContinueRequestCommandParameters continueParams =
                    new ContinueRequestCommandParameters(e.Request.RequestId);

                // Copy existing headers
                continueParams.Headers = e.Request.Headers
                    .Select(h => new Header(h.Name, h.Value))
                    .ToList();

                // Add custom headers
                continueParams.Headers.Add(new Header("X-Custom-Header", "MyValue"));
                continueParams.Headers.Add(new Header("X-Request-ID", Guid.NewGuid().ToString()));

                // Add authorization header
                continueParams.Headers.Add(new Header("Authorization", "Bearer my-token-123"));

                await driver.Network.ContinueRequestAsync(continueParams);
            }
        },
        ObservableEventHandlerOptions.RunHandlerAsynchronously);
        #endregion
    }

    /// <summary>
    /// Example 5: Capturing response bodies.
    /// </summary>
    public static async Task CapturingResponseBodies(
        BiDiDriver driver,
        string contextId)
    {
        #region CapturingResponseBodies
        // Set up data collector
        Console.WriteLine("Setting up data collector...");
        ulong maxSize = Convert.ToUInt64(Math.Pow(2, 24)); // 16 MB
        AddDataCollectorCommandParameters collectorParams =
            new AddDataCollectorCommandParameters(maxSize, DataType.Response);
        collectorParams.BrowsingContextIds.Add(contextId);

        AddDataCollectorCommandResult collectorResult =
            await driver.Network.AddDataCollectorAsync(collectorParams);
        string collectorId = collectorResult.CollectorId;
        Console.WriteLine($"Data collector ID: {collectorId}");

        // Capture response bodies. The handlers run concurrently, so the collection must be thread-safe.
        ConcurrentDictionary<string, string> responseBodies = new ConcurrentDictionary<string, string>();

        using EventObserver<ResponseCompletedEventArgs> responseObserver = driver.Network.OnResponseCompleted.AddObserver(async (ResponseCompletedEventArgs e) =>
        {
            // Leave the dispatching thread before issuing a command
            await Task.Yield();

            // Only capture JSON responses
            var contentType = e.Response.Headers
                .FirstOrDefault(h => h.Name.Equals("content-type", StringComparison.OrdinalIgnoreCase));

            if (contentType != null && contentType.Value.Value.Contains("application/json"))
            {
                Console.WriteLine($"📥 Capturing response from: {e.Response.Url}");

                try
                {
                    GetDataCommandParameters getDataParams =
                        new GetDataCommandParameters(DataType.Response, e.Request.RequestId)
                        {
                            CollectorId = collectorId,
                            DisownCollectedData = true
                        };

                    GetDataCommandResult dataResult =
                        await driver.Network.GetDataAsync(getDataParams);

                    string body = dataResult.Bytes.Value;
                    responseBodies[e.Response.Url] = body;

                    Console.WriteLine($"Body preview: {body.Substring(0, Math.Min(100, body.Length))}...");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error capturing body: {ex.Message}");
                }
            }
        },
        ObservableEventHandlerOptions.RunHandlerAsynchronously);

        // Subscribe to response events
        SubscribeCommandParameters subscribe =
            new SubscribeCommandParameters(driver.Network.OnResponseCompleted.EventName);
        await driver.Session.SubscribeAsync(subscribe);

        // Navigate and collect responses, then wait for the handlers the navigation's responses started
        responseObserver.StartCapturingTasks();
        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://jsonplaceholder.typicode.com/users")
            { Wait = ReadinessState.Complete });
        await Task.WhenAll(responseObserver.TakeCapturedTasks());
        responseObserver.StopCapturingTasks();

        Console.WriteLine($"\n✓ Captured {responseBodies.Count} JSON responses");
        foreach (var kvp in responseBodies)
        {
            Console.WriteLine($"  {kvp.Key}: {kvp.Value.Length} characters");
        }

        // Clean up
        await driver.Network.RemoveDataCollectorAsync(
            new RemoveDataCollectorCommandParameters(collectorId));
        #endregion
    }

    /// <summary>
    /// Example 6: Slow down specific resources.
    /// </summary>
    public static async Task SlowDownSpecificResources(BiDiDriver driver)
    {
        #region SlowDownSpecificResources
        // URL patterns cannot match a kind of resource or a file extension, so intercept
        // every request and pick out the images by the request's destination
        AddInterceptCommandParameters addIntercept =
            new AddInterceptCommandParameters(InterceptPhase.BeforeRequestSent);

        await driver.Network.AddInterceptAsync(addIntercept);

        // Add delay to image requests
        driver.Network.OnBeforeRequestSent.AddObserver(async (BeforeRequestSentEventArgs e) =>
        {
            await Task.Yield(); // Leave the dispatching thread before issuing a command
            if (e.IsBlocked)
            {
                if (e.Request.Destination == "image")
                {
                    Console.WriteLine($"⏱️ Delaying image request: {e.Request.Url}");

                    // Simulate slow network
                    await Task.Delay(2000);
                }

                // Continue every intercepted request, delayed or not
                await driver.Network.ContinueRequestAsync(
                    new ContinueRequestCommandParameters(e.Request.RequestId));
            }
        },
        ObservableEventHandlerOptions.RunHandlerAsynchronously);

        Console.WriteLine("Network throttling enabled for images");
        #endregion
    }

    /// <summary>
    /// Example 7: Redirect requests.
    /// </summary>
    public static async Task RedirectRequests(BiDiDriver driver)
    {
        #region RedirectRequests
        // Intercept requests to old domain
        AddInterceptCommandParameters addIntercept =
            new AddInterceptCommandParameters(InterceptPhase.BeforeRequestSent);
        addIntercept.UrlPatterns.AddRange(
        [
            new UrlPatternPattern { HostName = "old-api.example.com" }
        ]);

        await driver.Network.AddInterceptAsync(addIntercept);

        // Redirect to new domain
        driver.Network.OnBeforeRequestSent.AddObserver(async (BeforeRequestSentEventArgs e) =>
        {
            await Task.Yield(); // Leave the dispatching thread before issuing a command
            if (e.IsBlocked)
            {
                string oldUrl = e.Request.Url;
                string newUrl = oldUrl.Replace("old-api.example.com", "new-api.example.com");

                Console.WriteLine($"↪️ Redirecting: {oldUrl} → {newUrl}");

                ContinueRequestCommandParameters continueParams =
                    new ContinueRequestCommandParameters(e.Request.RequestId);
                continueParams.Url = newUrl;

                await driver.Network.ContinueRequestAsync(continueParams);
            }
        },
        ObservableEventHandlerOptions.RunHandlerAsynchronously);
        #endregion
    }

    /// <summary>
    /// Pattern: Conditional interception.
    /// </summary>
    public static async Task ConditionalInterception(BiDiDriver driver, string contextId)
    {
        #region ConditionalInterception
        // Intercept only on specific pages
        AddInterceptCommandParameters addIntercept =
            new AddInterceptCommandParameters(InterceptPhase.BeforeRequestSent);
        addIntercept.BrowsingContextIds.Add(contextId);

        await driver.Network.AddInterceptAsync(addIntercept);

        driver.Network.OnBeforeRequestSent.AddObserver(async (BeforeRequestSentEventArgs e) =>
        {
            await Task.Yield(); // Leave the dispatching thread before issuing a command
            if (e.IsBlocked)
            {
                // Only intercept requests from specific page
                if (e.Request.Url.Contains("example.com/api/"))
                {
                    // Apply interception logic, then let the request proceed. Every blocked
                    // request must be continued, failed, or answered, or the page hangs.
                    Console.WriteLine($"🔍 Intercepting API call: {e.Request.Url}");
                    await driver.Network.ContinueRequestAsync(
                        new ContinueRequestCommandParameters(e.Request.RequestId));
                }
                else
                {
                    // Let other requests through unchanged
                    await driver.Network.ContinueRequestAsync(
                        new ContinueRequestCommandParameters(e.Request.RequestId));
                }
            }
        },
        ObservableEventHandlerOptions.RunHandlerAsynchronously);
        #endregion
    }
}
