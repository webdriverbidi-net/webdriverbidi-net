// <copyright file="PackageReadmeSamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Compiled counterparts for the code blocks in the packed package READMEs, src/WebDriverBiDi/README.md,
// src/WebDriverBiDi.Logging/README.md, src/WebDriverBiDi.Extensions/README.md, src/WebDriverBiDi.Chromium/README.md
// and src/WebDriverBiDi.Firefox/README.md. The Extensions regions are also shown by
// docs/articles/advanced/webdriverbidi-extensions.md.
//
// Those files are shipped inside the NuGet packages and rendered by nuget.org, which knows nothing of
// DocFX, so their samples cannot be region references. Each fence names the region it mirrors in a
// '<!-- readme-csharp: path#Region -->' marker instead, and docs/tools/validate-doc-regions.sh compares
// the two, so a README sample is compiled here and cannot drift from the API.

namespace WebDriverBiDi.Docs.Code;

using System.Diagnostics.Tracing;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Chromium.Cdp;
using WebDriverBiDi.Firefox.Debugging;
using WebDriverBiDi.Firefox.Profiler;
using WebDriverBiDi.Firefox.WebExtension;
using WebDriverBiDi.Input;
using WebDriverBiDi.Network;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;

/// <summary>
/// Snippets for the packed package READMEs. Compiled at build time to prevent API drift.
/// </summary>
public static class PackageReadmeSamples
{
    /// <summary>
    /// The WebDriverBiDi package README's quick start.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task CoreQuickStart()
    {
        #region CoreQuickStart
        // Assumes the browser is running with a WebSocket listening for
        // WebDriver BiDi traffic. Note that your URL will be different here.
        string webSocketUrl = "ws://localhost:5555";

        // Set a timeout of 10 seconds for command responses.
        BiDiDriver driver = new(TimeSpan.FromSeconds(10));
        await driver.StartAsync(webSocketUrl);
        #endregion
    }

    /// <summary>
    /// The WebDriverBiDi.Logging package README's quick start.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task LoggingQuickStart()
    {
        #region LoggingQuickStart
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
        await driver.StartAsync("ws://localhost:9222");
        #endregion
    }

    /// <summary>
    /// Forwarding the driver's own log messages to an <see cref="ILogger"/>.
    /// </summary>
    /// <param name="driver">The driver whose messages to forward.</param>
    /// <param name="logger">The logger to forward them to.</param>
    public static void LoggingOnLogMessage(BiDiDriver driver, ILogger logger)
    {
        #region LoggingOnLogMessage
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
    /// The default event level.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    public static void LoggingDefaultConfiguration(IServiceCollection services)
    {
        #region LoggingDefaultConfiguration
        services.AddLogging(builder => builder.AddWebDriverBiDi());
        #endregion
    }

    /// <summary>
    /// A custom event level.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    public static void LoggingCustomEventLevel(IServiceCollection services)
    {
        #region LoggingCustomEventLevel
        services.AddLogging(builder =>
        {
            builder.AddWebDriverBiDi(EventLevel.Verbose); // Raise verbose events as well...
            builder.SetMinimumLevel(LogLevel.Debug);      // ...and let them through: they are logged at Debug
        });
        #endregion
    }

    /// <summary>
    /// Filtering the bridge's output with the standard logging filters.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    public static void LoggingFiltering(IServiceCollection services)
    {
        #region LoggingFiltering
        services.AddLogging(builder =>
        {
            builder.AddConsole();
            builder.AddWebDriverBiDi();
            builder.AddFilter("WebDriverBiDi.Logging.WebDriverBiDiEventSourceLogger", LogLevel.Information); // Only Info and above
        });
        #endregion
    }

    /// <summary>
    /// Adding the bridge to an ASP.NET Core host.
    /// </summary>
    /// <param name="args">The process command-line arguments.</param>
    public static void LoggingAspNetCore(string[] args)
    {
        #region LoggingAspNetCore
        var builder = WebApplication.CreateBuilder(args);
        builder.Logging.AddWebDriverBiDi();
        var app = builder.Build();
        #endregion
    }

    /// <summary>
    /// Adding the bridge to a console application.
    /// </summary>
    public static void LoggingConsoleApplication()
    {
        #region LoggingConsoleApplication
        using ILoggerFactory factory = LoggerFactory.Create(builder =>
        {
            builder.AddConsole();
            builder.AddWebDriverBiDi(EventLevel.Verbose);
            builder.SetMinimumLevel(LogLevel.Debug);
        });
        #endregion
    }

    /// <summary>
    /// The WebDriverBiDi.Extensions package README's quick start.
    /// </summary>
    /// <param name="driver">A connected driver.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task ExtensionsQuickStart(BiDiDriver driver)
    {
        #region ExtensionsQuickStart
        IReadOnlyList<BrowsingContextInfo> tabs = await driver.BrowsingContext.GetTopLevelBrowsingContextsAsync();
        string contextId = tabs[0].BrowsingContextId;

        await driver.BrowsingContext.NavigateAsync(contextId, "https://example.com", ReadinessState.Complete);
        StringRemoteValue title = await driver.Script.CallFunctionAsync<StringRemoteValue>(contextId, "() => document.title");
        byte[] png = await driver.BrowsingContext.CaptureScreenshotAsync(contextId);
        File.WriteAllBytes("example.png", png);
        #endregion
    }

    /// <summary>
    /// The WebDriverBiDi.Extensions package README's input example.
    /// </summary>
    /// <param name="driver">A connected driver.</param>
    /// <param name="contextId">The browsing context to type into.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task ExtensionsInput(BiDiDriver driver, string contextId)
    {
        #region ExtensionsInput
        IReadOnlyList<SharedReference> searchBoxes = await driver.BrowsingContext.LocateNodesByCssSelectorAsync(contextId, "input[name=q]");

        InputBuilder builder = new InputBuilder()
            .AddClickOnElementAction(searchBoxes[0])
            .AddSendKeysToActiveElementAction("WebDriver BiDi")
            .AddSendKeysToActiveElementAction(Keys.Enter);
        await driver.Input.PerformActionsAsync(contextId, builder);

        // Releases any keys or buttons an action sequence left pressed.
        await driver.Input.ReleaseActionsAsync(contextId);
        #endregion
    }

    /// <summary>
    /// The WebDriverBiDi.Chromium package README's quick start.
    /// </summary>
    /// <param name="webSocketUrl">The WebSocket URL to connect to.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task ChromiumQuickStart(string webSocketUrl)
    {
        #region ChromiumQuickStart
        await using BiDiDriver driver = new(TimeSpan.FromSeconds(30));
        CdpModule cdp = new(driver); // Before StartAsync
        await driver.StartAsync(webSocketUrl); // The URL of a session, as chromedriver reports it

        SendCommandCommandResult version = await cdp.SendCommandAsync(
            new SendCommandCommandParameters("Browser.getVersion"));
        Console.WriteLine(version.Result["product"]);
        #endregion
    }

    /// <summary>
    /// The WebDriverBiDi.Chromium package README's event example.
    /// </summary>
    /// <param name="driver">A connected driver.</param>
    /// <param name="cdp">The CDP module.</param>
    /// <param name="contextId">The browsing context to use.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task ChromiumEvents(BiDiDriver driver, CdpModule cdp, string contextId)
    {
        #region ChromiumEvents
        GetSessionCommandResult session = await cdp.GetSessionAsync(new GetSessionCommandParameters(contextId));

        cdp.OnEventReceived.AddObserver(e => Console.WriteLine(e.CdpEventName));
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters("goog:cdp.Network.requestWillBeSent"));

        // The browser sends the events of most CDP domains only once the domain is enabled.
        await cdp.SendCommandAsync(new SendCommandCommandParameters("Network.enable") { SessionId = session.SessionId });
        #endregion
    }

    /// <summary>
    /// The WebDriverBiDi.Firefox package README's quick start.
    /// </summary>
    /// <param name="webSocketUrl">The WebSocket URL to connect to.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task FirefoxQuickStart(string webSocketUrl)
    {
        #region FirefoxQuickStart
        await using BiDiDriver driver = new(TimeSpan.FromSeconds(30));
        FirefoxWebExtensionModule extensions = new(driver); // Before StartAsync
        await driver.StartAsync(webSocketUrl); // The URL of a session, as geckodriver reports it

        ListExtensionsCommandResult installed = await extensions.ListExtensionsAsync();
        foreach (ExtensionInfo extension in installed.Extensions)
        {
            Console.WriteLine($"{extension.Name} {extension.Version}");
        }
        #endregion
    }

    /// <summary>
    /// The WebDriverBiDi.Firefox package README's debugging example.
    /// </summary>
    /// <param name="driver">A connected driver.</param>
    /// <param name="debugging">The debugging module.</param>
    /// <param name="contextId">The browsing context to use.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task FirefoxDebugging(BiDiDriver driver, DebuggingModule debugging, string contextId)
    {
        #region FirefoxDebugging
        TaskCompletionSource<PausedEventArgs> paused = new(TaskCreationOptions.RunContinuationsAsynchronously);
        debugging.OnPaused.AddObserver(e => { paused.TrySetResult(e); });
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(debugging.OnPaused.EventName));

        await debugging.SetDebuggerEnabledAsync(
            new SetDebuggerEnabledCommandParameters { IsDebuggerEnabled = true, BrowsingContextIds = { contextId } });
        await debugging.SetBreakpointAsync(
            new SetBreakpointCommandParameters(new BreakpointLocation("https://example.com/app.js", 12)));

        // Completes when the page runs line 12 of the script.
        PausedEventArgs pause = await paused.Task;
        Console.WriteLine($"Paused in {pause.CallFrames[0].FunctionName}");
        await debugging.ResumeAsync(new ResumeCommandParameters(contextId));
        #endregion
    }

    /// <summary>
    /// The WebDriverBiDi.Firefox package README's profiling example.
    /// </summary>
    /// <param name="driver">A connected driver.</param>
    /// <param name="profiler">The profiler module.</param>
    /// <param name="contextId">The browsing context to use.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    public static async Task FirefoxProfiling(BiDiDriver driver, ProfilerModule profiler, string contextId)
    {
        #region FirefoxProfiling
        await profiler.StartAsync(new StartPresetCommandParameters("web-developer"));

        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com") { Wait = ReadinessState.Complete });

        StopCommandResult recording = await profiler.StopAsync();
        Console.WriteLine($"Profile saved to {recording.ProfilePath}");
        #endregion
    }
}
