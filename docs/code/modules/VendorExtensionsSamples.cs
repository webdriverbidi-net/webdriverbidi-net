// <copyright file="VendorExtensionsSamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/modules/vendor-extensions.md

#pragma warning disable CS1591

namespace WebDriverBiDi.Docs.Code.Modules;

using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Chromium.BrowsingContext;
using WebDriverBiDi.Chromium.Cdp;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;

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

        // For a Chromium-based browser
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
    /// Sending and receiving vendor fields that have no property.
    /// </summary>
    public static async Task VendorFieldsInAdditionalData(BiDiDriver driver, string contextId)
    {
        #region VendorFieldsInAdditionalData
        EvaluateCommandParameters parameters = new EvaluateCommandParameters(
            "document.title", new ContextTarget(contextId), true);
        parameters.AdditionalData["goog:useSandboxWorld"] = true;
        await driver.Script.EvaluateAsync(parameters);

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
}
