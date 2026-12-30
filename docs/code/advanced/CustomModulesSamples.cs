// <copyright file="CustomModulesSamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/advanced/custom-modules.md

#pragma warning disable CS0649, CS1591, CS8618

namespace WebDriverBiDi.Docs.Code.Advanced;

using System.Buffers;
using System.Text.Json.Serialization;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.JsonConverters;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.Script;

/// <summary>
/// Snippets for custom modules documentation.
/// </summary>
public static class CustomModulesSamples
{
    /// <summary>
    /// Retrieve a registered module by name.
    /// </summary>
    public static void GetModuleByName(BiDiDriver driver)
    {
        #region GetModuleByName
        MyCustomModule myModule = driver.GetModule<MyCustomModule>("myCustom");
        #endregion
    }
}

/// <summary>
/// Example minimal custom module.
/// </summary>
#region ModuleStructure
public class CustomModule : Module
{
    public const string CustomModuleName = "custom";

    public CustomModule(IBiDiModuleHost driver)
        : base(driver)
    {
    }

    public override string ModuleName => CustomModuleName;
}
#endregion

/// <summary>
/// Example command parameters - use override for MethodName.
/// </summary>
#region CommandParameters
public class MyCommandParameters : CommandParameters<MyCommandResult>
{
    public MyCommandParameters(string contextId, string value)
    {
        this.ContextId = contextId;
        this.Value = value;
    }

    [JsonPropertyName("context")]
    public string ContextId { get; }

    [JsonPropertyName("value")]
    public string Value { get; }

    public override string MethodName => "myCustom.myCommand";
}
#endregion

/// <summary>
/// Example command result.
/// </summary>
#region CommandResult
public record MyCommandResult : CommandResult
{
    // A received member needs an accessor the serializer can set. A private setter is not one, and
    // [JsonInclude] is what opts a non-public accessor in; without both, the member stays at its default
    // and its value is diverted to AdditionalData.
    [JsonPropertyName("success")]
    [JsonInclude]
    public bool Success { get; internal set; }

    [JsonPropertyName("data")]
    [JsonInclude]
    public string Data { get; internal set; } = string.Empty;
}
#endregion

/// <summary>
/// Example module with command method.
/// </summary>
#region CommandMethod
public class MyCustomModule : Module
{
    public const string MyCustomModuleName = "myCustom";

    public MyCustomModule(IBiDiModuleHost driver)
        : base(driver)
    {
    }

    public override string ModuleName => MyCustomModuleName;

    public async Task<MyCommandResult> MyCommandAsync(MyCommandParameters parameters)
    {
        return await this.Driver.ExecuteCommandAsync<MyCommandResult>(parameters);
    }
}
#endregion

public static class Registrar
{
    /// <summary>
    /// Register and use custom module.
    /// </summary>
    public static async Task RegisterAndUseModule(
        string webSocketUrl)
    {
        #region RegisterandUseModule
        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

        // Register custom module (must be done before calling StartAsync)
        MyCustomModule customModule = new MyCustomModule(driver);
        driver.RegisterModule(customModule);
        await driver.StartAsync(webSocketUrl);

        // Access module
        var myModule = driver.GetModule<MyCustomModule>("myCustom");
        #endregion
    }
}

/// <summary>
/// Page utilities module - WaitForElementAsync.
/// </summary>
#region PageUtilitiesModule
// Command Parameters
public class WaitForElementCommandParameters : CommandParameters<EvaluateResult>
{
    public override string MethodName => "script.callFunction";  // Use existing protocol command

    public WaitForElementCommandParameters(string contextId, string selector, int timeoutMs)
    {
        this.ContextId = contextId;
        this.Selector = selector;
        this.TimeoutMs = timeoutMs;

        // A function that waits for the element. The selector and the timeout are passed as arguments:
        // pasted into the script, a selector containing a quote would break it.
        this.FunctionDeclaration = """
            (selector, timeoutMs) => new Promise((resolve) => {
                const deadline = Date.now() + timeoutMs;
                const checkElement = () => {
                    const element = document.querySelector(selector);
                    if (element) {
                        resolve({ found: true, tagName: element.tagName });
                    } else if (Date.now() < deadline) {
                        setTimeout(checkElement, 100);
                    } else {
                        resolve({ found: false });
                    }
                };
                checkElement();
            })
            """;
        this.Arguments = [LocalValue.String(selector), LocalValue.Number(timeoutMs)];

        this.Target = new ContextTarget(contextId);
        this.AwaitPromise = true;
    }

    [JsonPropertyName("functionDeclaration")]
    public string FunctionDeclaration { get; }

    [JsonPropertyName("arguments")]
    public List<LocalValue> Arguments { get; }

    [JsonPropertyName("target")]
    public ContextTarget Target { get; }

    [JsonPropertyName("awaitPromise")]
    public bool AwaitPromise { get; }

    [JsonIgnore]
    public string ContextId { get; }

    [JsonIgnore]
    public string Selector { get; }

    [JsonIgnore]
    public int TimeoutMs { get; }
}

// Command Result (uses standard EvaluateResult)

// Custom Module
public class PageUtilitiesModule : Module
{
    public const string PageUtilitiesModuleName = "pageUtilities";

    public PageUtilitiesModule(IBiDiModuleHost driver)
        : base(driver)
    {
    }

    public override string ModuleName => PageUtilitiesModuleName;

    /// <summary>
    /// Waits for an element to appear on the page.
    /// </summary>
    /// <param name="contextId">The browsing context ID.</param>
    /// <param name="selector">CSS selector for the element.</param>
    /// <param name="timeout">Maximum time to wait.</param>
    /// <returns>True if element found, false otherwise.</returns>
    public async Task<bool> WaitForElementAsync(
        string contextId,
        string selector,
        TimeSpan timeout)
    {
        WaitForElementCommandParameters parameters =
            new WaitForElementCommandParameters(
                contextId,
                selector,
                (int)timeout.TotalMilliseconds);

        // The command must outlast the wait in the page, or it times out before the page can answer
        EvaluateResult result = await this.Driver.ExecuteCommandAsync<EvaluateResult>(
            parameters,
            timeout + TimeSpan.FromSeconds(10));

        if (result is EvaluateResultSuccess success &&
            success.Result is KeyValuePairCollectionRemoteValue remoteValue &&
            remoteValue.Value is RemoteValueDictionary data)
        {
            return data["found"].As<BooleanRemoteValue>().Value;
        }

        return false;
    }

    public async Task<string?> GetElementTextAsync(string contextId, string selector)
    {
        CallFunctionCommandParameters parameters = new CallFunctionCommandParameters(
            "(selector) => document.querySelector(selector)?.textContent",
            true,
            new ContextTarget(contextId));
        parameters.Arguments.Add(LocalValue.String(selector));

        EvaluateResult result = await this.Driver.ExecuteCommandAsync<EvaluateResult>(parameters);

        if (result is EvaluateResultSuccess success &&
            success.Result is StringRemoteValue stringValue)
        {
            return stringValue.Value;
        }

        return null;
    }

    public async Task<bool> IsElementVisibleAsync(string contextId, string selector)
    {
        string function = """
            (selector) => {
                const element = document.querySelector(selector);
                if (!element) return false;
                const style = window.getComputedStyle(element);
                return style.display !== 'none' && 
                        style.visibility !== 'hidden' && 
                        element.offsetParent !== null;
            }
            """;

        CallFunctionCommandParameters parameters = new CallFunctionCommandParameters(
            function,
            true,
            new ContextTarget(contextId));
        parameters.Arguments.Add(LocalValue.String(selector));

        EvaluateResult result = await this.Driver.ExecuteCommandAsync<EvaluateResult>(parameters);

        if (result is EvaluateResultSuccess success &&
            success.Result is BooleanRemoteValue boolValue)
        {
            return boolValue.Value;
        }

        return false;
    }

    public async Task<Dictionary<string, object>> GetPageMetricsAsync(string contextId)
    {
        string script = """
            ({
                title: document.title,
                url: window.location.href,
                linkCount: document.querySelectorAll('a').length,
                imageCount: document.querySelectorAll('img').length,
                scriptCount: document.querySelectorAll('script').length,
                styleCount: document.querySelectorAll('link[rel="stylesheet"]').length,
                readyState: document.readyState,
                height: document.documentElement.scrollHeight,
                width: document.documentElement.scrollWidth
            })
            """;

        EvaluateCommandParameters parameters = new EvaluateCommandParameters(
            script,
            new ContextTarget(contextId),
            true);

        EvaluateResult result = await this.Driver.ExecuteCommandAsync<EvaluateResult>(parameters);

        if (result is EvaluateResultSuccess success &&
            success.Result is KeyValuePairCollectionRemoteValue remoteValue &&
            remoteValue.Value is RemoteValueDictionary properties)
        {
            return ToDictionary(properties);
        }

        return new Dictionary<string, object>();
    }

    private static Dictionary<string, object> ToDictionary(RemoteValueDictionary dict)
    {
        Dictionary<string, object> result = new();
        foreach (KeyValuePair<object, RemoteValue> kvp in dict)
        {
            result[kvp.Key.ToString() ?? ""] = kvp.Value.Type switch
            {
                RemoteValueType.String => kvp.Value.As<StringRemoteValue>().Value ?? "",
                RemoteValueType.Number => (object?)kvp.Value.As<NumberRemoteValue>().Value ?? 0,
                RemoteValueType.Boolean => kvp.Value.As<BooleanRemoteValue>().Value,
                RemoteValueType.Null or RemoteValueType.Undefined => (object?)null!,
                _ => (kvp.Value as ValueHoldingRemoteValue)?.ValueObject ?? (object)""
            };
        }
        return result;
    }
}
#endregion

public static class PageUtilitiesModuleUse
{
    public static async Task UsePageUtilitiesModule(string webSocketUrl)
    {
        #region UsingPageUtilitiesModule
        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

        // Register custom module (must be done before calling StartAsync)
        PageUtilitiesModule pageUtils = new PageUtilitiesModule(driver);
        driver.RegisterModule(pageUtils);
        await driver.StartAsync(webSocketUrl);

        // Get context
        GetTreeCommandResult tree = await driver.BrowsingContext.GetTreeAsync(new());
        string contextId = tree.ContextTree[0].BrowsingContextId;

        // Navigate
        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com")
            { Wait = ReadinessState.Complete });

        // Use custom module
        bool elementFound = await pageUtils.WaitForElementAsync(
            contextId,
            ".content",
            TimeSpan.FromSeconds(10));

        if (elementFound)
        {
            string? text = await pageUtils.GetElementTextAsync(contextId, ".content");
            Console.WriteLine($"Content: {text}");

            bool isVisible = await pageUtils.IsElementVisibleAsync(contextId, ".content");
            Console.WriteLine($"Visible: {isVisible}");
        }

        // Get page metrics
        var metrics = await pageUtils.GetPageMetricsAsync(contextId);
        Console.WriteLine($"Links: {metrics["linkCount"]}");
        Console.WriteLine($"Images: {metrics["imageCount"]}");
        #endregion
    }
}

/// <summary>
/// Test utilities module - TakeFullPageScreenshotAsync.
/// </summary>
#region TestUtilitiesModule
public class TestUtilitiesModule : Module
{
    public const string TestUtilitiesModuleName = "testUtilities";

    public TestUtilitiesModule(IBiDiModuleHost driver)
        : base(driver)
    {
    }

    public override string ModuleName => TestUtilitiesModuleName;

    public async Task<byte[]> TakeFullPageScreenshotAsync(string contextId)
    {
        // Get page dimensions
        string script = """
            ({
                width: Math.max(
                    document.documentElement.scrollWidth,
                    document.body.scrollWidth
                ),
                height: Math.max(
                    document.documentElement.scrollHeight,
                    document.body.scrollHeight
                )
            })
            """;

        EvaluateResult result = await this.Driver.ExecuteCommandAsync<EvaluateResult>(
            new EvaluateCommandParameters(script, new ContextTarget(contextId), true));

        if (result is EvaluateResultSuccess success &&
            success.Result is KeyValuePairCollectionRemoteValue remoteValue &&
            remoteValue.Value is RemoteValueDictionary dimensions)
        {
            long width = dimensions["width"].As<NumberRemoteValue>();
            long height = dimensions["height"].As<NumberRemoteValue>();

            // Capture screenshot with full page dimensions. The clip is measured from the document's origin;
            // with the default viewport origin, only the part within the viewport would be captured.
            CaptureScreenshotCommandParameters screenshotParams =
                new CaptureScreenshotCommandParameters(contextId)
                {
                    Origin = ScreenshotOrigin.Document,
                    Clip = new BoxClipRectangle(0, 0, width, height)
                };

            CaptureScreenshotCommandResult screenshot =
                await this.Driver.ExecuteCommandAsync<CaptureScreenshotCommandResult>(screenshotParams);

            return Convert.FromBase64String(screenshot.Data);
        }

        throw new Exception("Failed to get page dimensions");
    }

    public async Task<List<string>> GetAllLinksAsync(string contextId)
    {
        string script = "Array.from(document.querySelectorAll('a')).map(a => a.href)";

        EvaluateResult result = await this.Driver.ExecuteCommandAsync<EvaluateResult>(
            new EvaluateCommandParameters(script, new ContextTarget(contextId), true));

        if (result is EvaluateResultSuccess success &&
            success.Result is CollectionRemoteValue remoteValue &&
            remoteValue.Value is RemoteValueList links)
        {
            return links.Select(l => l.As<StringRemoteValue>().Value).ToList();
        }

        return new List<string>();
    }

    public async Task HighlightElementAsync(string contextId, string selector)
    {
        string function = """
            (selector) => {
                const element = document.querySelector(selector);
                if (element) {
                    element.style.border = '3px solid red';
                    element.style.backgroundColor = 'yellow';
                    return true;
                }
                return false;
            }
            """;

        CallFunctionCommandParameters parameters =
            new CallFunctionCommandParameters(function, false, new ContextTarget(contextId));
        parameters.Arguments.Add(LocalValue.String(selector));
        await this.Driver.ExecuteCommandAsync<EvaluateResult>(parameters);
    }

    public async Task InjectCSSAsync(string contextId, string css)
    {
        string function = """
            (css) => {
                const style = document.createElement('style');
                style.textContent = css;
                document.head.appendChild(style);
            }
            """;

        CallFunctionCommandParameters parameters =
            new CallFunctionCommandParameters(function, false, new ContextTarget(contextId));
        parameters.Arguments.Add(LocalValue.String(css));
        await this.Driver.ExecuteCommandAsync<EvaluateResult>(parameters);
    }
}
#endregion

/// <summary>
/// Custom events module with observable event.
/// </summary>
#region CustomEventsModule
public class CustomEventsModule : Module
{
    public const string CustomModuleName = "customModule";
    private const string CustomEventName = "custom.eventOccurred";

    private readonly ObservableEventSource<CustomEventArgs> customEventSource =
        new ObservableEventSource<CustomEventArgs>(CustomEventName);

    public CustomEventsModule(IBiDiModuleHost driver)
        : base(driver)
    {
        // Register event with driver
        this.RegisterObservableEvent(this.customEventSource);
    }

    public override string ModuleName => CustomModuleName;

    [ObservableEventName(CustomEventName)]
    public ObservableEvent<CustomEventArgs> OnCustomEvent => this.customEventSource.Event;
}

public record CustomEventArgs : WebDriverBiDiEventArgs
{
    [JsonPropertyName("data")]
    [JsonInclude]
    public string Data { get; internal set; } = string.Empty;
}
#endregion

/// <summary>
/// Custom event args.
/// </summary>
public record CustomModulesCustomEventArgs : WebDriverBiDiEventArgs
{
    [JsonPropertyName("data")]
    [JsonInclude]
    public string Data { get; internal set; } = string.Empty;
}

/// <summary>
/// Namespace command pattern.
/// </summary>
#region NamespaceCommand
public class CustomModulesNamespacedCommandParameters : CommandParameters<MyCommandResult>
{
    public override string MethodName => "myCompany.myModule.myCommand";  // Clear namespace

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;

    public CustomModulesNamespacedCommandParameters(string value)
    {
        this.Value = value;
    }
}
#endregion

/// <summary>
/// Custom enum wire-value pattern: lowercase-by-default serialization with the
/// three StringEnum* attributes adjusting the wire behavior.
/// </summary>
#region CustomEnumWireValues
[JsonConverter(typeof(EnumValueJsonConverter<WidgetMode>))]
public enum WidgetMode
{
    // Serializes as "enabled": the member name lowercased.
    Enabled,

    // Serializes as "power-save"; lowercasing alone cannot produce the hyphen.
    [StringEnumValue("power-save")]
    PowerSave,

    // Deserialized from any incoming string that matches no other member.
    [StringEnumUnmatchedValue]
    Unknown,

    // Serializes as JSON null, signaling the remote end to reset the mode.
    [StringEnumNullSentinelValue]
    Reset,
}
#endregion

/// <summary>
/// Custom union type: the "type" property of the JSON selects the derived type.
/// </summary>
#region CustomUnionType
[JsonConverter(typeof(DiscriminatedUnionJsonConverter<WidgetState>))]
[DiscriminatedTypeProperty("type", UnmatchedValueType = typeof(UnknownWidgetState))]
[DiscriminatedDerivedType(typeof(ReadyWidgetState), "ready")]
[DiscriminatedDerivedType(typeof(FailedWidgetState), "failed")]
public abstract record WidgetState
{
    [JsonPropertyName("type")]
    [JsonRequired]
    public string Type { get; init; } = string.Empty;
}

public record ReadyWidgetState : WidgetState
{
    [JsonPropertyName("size")]
    [JsonRequired]
    public ulong Size { get; init; }
}

public record FailedWidgetState : WidgetState
{
    [JsonPropertyName("reason")]
    [JsonRequired]
    public string Reason { get; init; } = string.Empty;
}

// Any "type" the module does not know.
public record UnknownWidgetState : WidgetState;
#endregion

public class Waiter
{
    private readonly IBiDiModuleHost Driver;

    /// <summary>
    /// Optional timeout with default.
    /// </summary>
#region OptionalTimeoutDefault
    public async Task<bool> WaitForElementAsync(
        string contextId,
        string selector,
        TimeSpan? timeout = null)  // Optional timeout
    {
        timeout = timeout ?? TimeSpan.FromSeconds(30);  // Default
        // ...
        return true; // Placeholder
    }
    #endregion

    /// <summary>
    /// Handle errors gracefully in GetElementTextAsync.
    /// </summary>
#region ErrorHandlinginGetElementText
    public async Task<string?> GetElementTextAsync(string contextId, string selector)
    {
        try
        {
            CallFunctionCommandParameters parameters = new CallFunctionCommandParameters(
                "(selector) => document.querySelector(selector)?.textContent",
                true,
                new ContextTarget(contextId));
            parameters.Arguments.Add(LocalValue.String(selector));

            EvaluateResult result = await this.Driver.ExecuteCommandAsync<EvaluateResult>(parameters);

            if (result is EvaluateResultSuccess success &&
                success.Result is StringRemoteValue stringValue)
            {
                return stringValue.Value;
            }
            else if (result is EvaluateResultException exception)
            {
                Console.WriteLine($"Script error: {exception.ExceptionDetails.Text}");
            }
        }
        catch (WebDriverBiDiException ex)
        {
            Console.WriteLine($"Command error: {ex.Message}");
        }

        return null;  // Graceful fallback
    }
    #endregion
}

/// <summary>
/// Experimental module with protocol extension.
/// </summary>
#region ExperimentalModule
public class ExperimentalCommandParameters : CommandParameters<ExperimentalCommandResult>
{
    public ExperimentalCommandParameters(string parameter)
    {
        // Use actual protocol command name
        this.Parameter = parameter;
    }

    public override string MethodName => "experimental.newCommand";

    [JsonPropertyName("parameter")]
    public string Parameter { get; }
}

public record ExperimentalCommandResult : CommandResult
{
    [JsonPropertyName("result")]
    [JsonInclude]
    public string Result { get; internal set; } = string.Empty;
}

// Implement in module
public class ExperimentalModule : Module
{
    public const string ExperimentalModuleName = "experimental";

    public ExperimentalModule(IBiDiModuleHost driver)
        : base(driver)
    {
    }

    public override string ModuleName => ExperimentalModuleName;

    public async Task<ExperimentalCommandResult> NewCommandAsync(
        ExperimentalCommandParameters parameters)
    {
        return await this.Driver.ExecuteCommandAsync<ExperimentalCommandResult>(
            parameters);
    }
}
#endregion

#region LoggingTransport
/// <summary>
/// Example transport that sees the raw bytes of every inbound message.
/// </summary>
public class LoggingTransport : Transport
{
    public LoggingTransport(Connection connection)
        : base(connection)
    {
    }

    protected override IncomingMessage CreateIncomingMessage(IMemoryOwner<byte> owner, int length)
    {
        // Inspect or log the raw message bytes here before handing them to the base implementation.
        return base.CreateIncomingMessage(owner, length);
    }
}
#endregion

/// <summary>
/// Snippets showing how a custom transport is installed.
/// </summary>
public static class CustomTransportSamples
{
    public static async Task UseCustomTransport()
    {
        #region UseCustomTransport
        WebSocketConnection connection = new();
        LoggingTransport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromSeconds(60), transport);
        await driver.StartAsync("ws://localhost:9515/session/YOUR-SESSION-ID");
        #endregion
    }
}

#pragma warning restore CS1591, CS8618

#region FilteringTransport

/// <summary>
/// A transport that discards inbound messages carrying a vendor channel property, showing the
/// document transformer that <see cref="IncomingMessage"/> accepts.
/// </summary>
public class FilteringTransport : Transport
{
    /// <inheritdoc/>
    protected override IncomingMessage CreateIncomingMessage(IMemoryOwner<byte> owner, int length)
    {
        return new IncomingMessage(owner, length, document =>
        {
            // Return the document unchanged to pass the message through, a different document to
            // rewrite it, or null to discard it without reporting it as an unknown message.
            return document.RootElement.TryGetProperty("goog:channel", out _) ? null : document;
        });
    }
}
#endregion

