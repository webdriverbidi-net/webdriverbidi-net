// <copyright file="VendorExtensionsSamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/modules/vendor-extensions.md

#pragma warning disable CS1591

namespace WebDriverBiDi.Docs.Code.Modules;

using System.Text.Json;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Chromium.BrowsingContext;
using WebDriverBiDi.Chromium.Cdp;
using WebDriverBiDi.Firefox.BrowsingContext;
using WebDriverBiDi.Firefox.Debugging;
using WebDriverBiDi.Firefox.Profiler;
using WebDriverBiDi.Firefox.WebExtension;
using WebDriverBiDi.Network;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;
using WebDriverBiDi.Storage;

/// <summary>
/// Snippets for the vendor extensions documentation. Compiled at build time to prevent API drift.
/// </summary>
public static class VendorExtensionsSamples
{
    /// <summary>
    /// Constructing vendor modules before the driver starts.
    /// </summary>
    public static async Task CreateVendorModules(string webSocketUrl)
    {
        #region CreateVendorModules
        await using BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

        // For a Chromium-based browser; for Firefox, new DebuggingModule(driver), and so on
        CdpModule cdp = new CdpModule(driver);

        await driver.StartAsync(webSocketUrl);
        #endregion
    }

    /// <summary>
    /// Sending a CDP command to a page.
    /// </summary>
    public static async Task SendCdpCommand(CdpModule cdp, string contextId)
    {
        #region SendCdpCommand
        GetSessionCommandResult session = await cdp.GetSessionAsync(
            new GetSessionCommandParameters(contextId));

        SendCommandCommandParameters parameters = new SendCommandCommandParameters("Runtime.evaluate")
        {
            SessionId = session.SessionId,
        };
        parameters.CdpParameters["expression"] = "6 * 7";

        SendCommandCommandResult response = await cdp.SendCommandAsync(parameters);
        if (response.Result["result"] is ReceivedDataDictionary remoteObject)
        {
            // A CDP number arrives as a long or a double, so convert it instead of casting
            double value = Convert.ToDouble(remoteObject["value"]);
            Console.WriteLine($"Result: {value}");
        }
        #endregion
    }

    /// <summary>
    /// Reading the result of a CDP command as JSON.
    /// </summary>
    public static async Task ReadCdpResultAsJson(CdpModule cdp, string? sessionId)
    {
        #region ReadCdpResultAsJson
        SendCommandCommandParameters parameters = new SendCommandCommandParameters("DOM.getDocument")
        {
            SessionId = sessionId,
        };
        parameters.CdpParameters["depth"] = -1;

        SendCommandCommandResult response = await cdp.SendCommandAsync(parameters);

        // JsonDocument allows 64 levels by default, and a page can nest more deeply than that
        using JsonDocument document = JsonDocument.Parse(
            response.ResultJson,
            new JsonDocumentOptions { MaxDepth = 512 });
        JsonElement root = document.RootElement.GetProperty("root");
        Console.WriteLine(root.GetProperty("nodeName").GetString());
        #endregion
    }

    /// <summary>
    /// Receiving CDP events.
    /// </summary>
    public static async Task ReceiveCdpEvents(BiDiDriver driver, CdpModule cdp, string? sessionId)
    {
        #region ReceiveCdpEvents
        await using EventObserver<CdpEventReceivedEventArgs> observer = cdp.OnEventReceived.AddObserver(e =>
        {
            Console.WriteLine($"{e.CdpEventName}: {e.CdpParameters.Count} parameters");
        });

        // Name one event, or pass cdp.OnEventReceived.EventName to subscribe to all of them
        await driver.Session.SubscribeAsync(
            new SubscribeCommandParameters("goog:cdp.Network.requestWillBeSent"));

        // The browser sends the events of most CDP domains only once the domain is enabled
        await cdp.SendCommandAsync(
            new SendCommandCommandParameters("Network.enable") { SessionId = sessionId });
        #endregion
    }

    /// <summary>
    /// Printing the accessibility tree of a page.
    /// </summary>
    public static async Task GetAccessibilityTree(ChromiumBrowsingContextModule chromium, string contextId)
    {
        #region GetAccessibilityTree
        GetAccessibilityTreeCommandResult tree = await chromium.GetAccessibilityTreeAsync(
            new GetAccessibilityTreeCommandParameters(contextId));
        Print(tree.Root, 0);

        static void Print(AccessibilityNode node, int depth)
        {
            Console.WriteLine($"{new string(' ', depth * 2)}{node.Role} \"{node.Name}\"");
            foreach (AccessibilityNode child in node.Children)
            {
                Print(child, depth + 1);
            }
        }
        #endregion
    }

    /// <summary>
    /// Pausing a script at a breakpoint.
    /// </summary>
    public static async Task DebugScript(BiDiDriver driver, DebuggingModule debugging, string contextId)
    {
        #region DebugScript
        TaskCompletionSource<PausedEventArgs> paused = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using EventObserver<PausedEventArgs> observer = debugging.OnPaused.AddObserver(e =>
        {
            paused.TrySetResult(e);
        });
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(debugging.OnPaused.EventName));

        await debugging.SetDebuggerEnabledAsync(
            new SetDebuggerEnabledCommandParameters { IsDebuggerEnabled = true, BrowsingContextIds = { contextId } });
        await debugging.SetBreakpointAsync(
            new SetBreakpointCommandParameters(12, "https://example.com/app.js"));

        // The script pauses at the breakpoint, so do not await the evaluation yet
        Task<EvaluateResult> evaluation = driver.Script.EvaluateAsync(
            new EvaluateCommandParameters("calculateTotal()", new ContextTarget(contextId), true));

        PausedEventArgs pause = await paused.Task;
        foreach (CallFrame frame in pause.CallFrames)
        {
            Console.WriteLine($"{frame.FunctionName} at line {frame.Location.LineNumber}");
        }

        // The innermost scope of the innermost function
        foreach (KeyValuePair<string, ScopeVariable> variable in pause.CallFrames[0].ScopeChain[0].Variables)
        {
            Console.WriteLine($"{variable.Key}: {variable.Value.Value?.Type.ToString() ?? "unavailable"}");
        }

        await debugging.ResumeAsync(new ResumeCommandParameters(contextId));
        EvaluateResult result = await evaluation;
        #endregion
    }

    /// <summary>
    /// Recording a profile of a navigation.
    /// </summary>
    public static async Task RecordProfile(BiDiDriver driver, ProfilerModule profiler, string contextId)
    {
        #region RecordProfile
        await profiler.StartAsync(new StartPresetCommandParameters("web-developer"));

        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com") { Wait = ReadinessState.Complete });

        StopCommandResult recording = await profiler.StopAsync();
        Console.WriteLine($"Profile saved to {recording.ProfilePath}");
        #endregion
    }

    /// <summary>
    /// Listing the extensions installed in Firefox.
    /// </summary>
    public static async Task ListFirefoxExtensions(FirefoxWebExtensionModule extensions)
    {
        #region ListFirefoxExtensions
        ListExtensionsCommandResult result = await extensions.ListExtensionsAsync();

        foreach (ExtensionInfo extension in result.Extensions)
        {
            Console.WriteLine($"{extension.Name} {extension.Version} (active: {extension.IsActive})");
        }
        #endregion
    }

    /// <summary>
    /// Sending and receiving vendor fields through the additional data.
    /// </summary>
    public static async Task VendorFieldsInAdditionalData(BiDiDriver driver)
    {
        #region VendorFieldsInAdditionalData
        // The same as setting the Priority property to CookiePriority.High
        PartialCookie cookie = new PartialCookie("theme", BytesValue.FromString("dark"), "example.com");
        cookie.AdditionalData["goog:priority"] = "High";
        await driver.Storage.SetCookieAsync(new SetCookieCommandParameters(cookie));

        // A field that has no property

        driver.Network.OnResponseCompleted.AddObserver(e =>
        {
            if (e.Response.AdditionalData.TryGetValue("goog:securityDetails", out object? details)
                && details is ReceivedDataDictionary securityDetails)
            {
                Console.WriteLine($"{e.Response.Url}: {securityDetails["protocol"]}");
            }
        });
        #endregion
    }

    /// <summary>
    /// Sending and receiving vendor fields of a standard command.
    /// </summary>
    public static async Task VendorFields(BiDiDriver driver)
    {
        #region VendorFields
        // using WebDriverBiDi.Firefox.BrowsingContext;
        GetTreeCommandParameters parameters = new GetTreeCommandParameters { Scope = BrowsingContextScope.Chrome };

        GetTreeCommandResult tree = await driver.BrowsingContext.GetTreeAsync(parameters);
        foreach (BrowsingContextInfo info in tree.ContextTree)
        {
            Console.WriteLine($"{info.BrowsingContextId}: {info.Scope}");
        }
        #endregion
    }
}
