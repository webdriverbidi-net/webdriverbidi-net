// <copyright file="Program.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

// Arguments: [browser] [url] [browser executable or grid URL] [grid browser binary]. The browser is firefox (the
// default), chrome, firefox-driver, chrome-driver, firefox-grid, or chrome-grid. Without a URL, or with an empty one,
// the application navigates to a page of its own and checks its title; a page at another URL must, like that one, have
// exactly one heading, an h1.
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi;
using WebDriverBiDi.Client.Browsers;
using WebDriverBiDi.Browser;
using WebDriverBiDi.Chromium.Browser;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Chromium.BrowsingContext;
using WebDriverBiDi.Chromium.Cdp;
using WebDriverBiDi.Firefox.Debugging;
using WebDriverBiDi.Firefox.Profiler;
using WebDriverBiDi.Firefox.WebExtension;
using WebDriverBiDi.Input;
using WebDriverBiDi.Log;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;

string browser = args.Length > 0 ? args[0].ToLowerInvariant() : "firefox";
// The default page needs no network, and its title is known, so it can be checked.
const string DefaultPageTitle = "WebDriverBiDi.NET AOT test page";
bool usesDefaultPage = args.Length <= 1 || args[1].Length == 0;
string url = usesDefaultPage ? $"data:text/html,<title>{Uri.EscapeDataString(DefaultPageTitle)}</title><h1>WebDriverBiDi.NET</h1><p>Hello</p>" : args[1];
string browserExecutable = args.Length > 2 ? args[2] : string.Empty;
Console.WriteLine($"Browser: {browser}");

BrowserLauncher launcher;
switch (browser)
{
    case "firefox":
        BrowserLauncherBuilder firefoxBuilder = BrowserLauncher.Configure(BrowserKind.Firefox)
            .WithReleaseChannel(BrowserReleaseChannel.Alpha)
            .WithHeadlessOption();
        if (string.IsNullOrEmpty(browserExecutable))
        {
            firefoxBuilder.AtAutomaticallyDownloadedLocation();
        }
        else
        {
            firefoxBuilder.AtLocation(browserExecutable);
        }
        launcher = firefoxBuilder.Build();
        break;
    case "chrome":
        BrowserLauncherBuilder chromeBuilder = BrowserLauncher.Configure(BrowserKind.Chrome)
            .WithReleaseChannel(BrowserReleaseChannel.Alpha)
            .WithHeadlessOption();
        if (string.IsNullOrEmpty(browserExecutable))
        {
            chromeBuilder.AtAutomaticallyDownloadedLocation();
        }
        else
        {
            chromeBuilder.AtLocation(browserExecutable);
        }
        launcher = chromeBuilder.Build();
        break;
    case "chrome-driver":
    case "firefox-driver":
        BrowserLauncherBuilder driverBuilder = BrowserLauncher.Configure(browser == "chrome-driver" ? BrowserKind.Chrome : BrowserKind.Firefox)
            .WithReleaseChannel(BrowserReleaseChannel.Alpha)
            .WithHeadlessOption()
            .LaunchUsingDriver();
        if (!string.IsNullOrEmpty(browserExecutable))
        {
            driverBuilder.AtLocation(browserExecutable);
        }

        launcher = driverBuilder.Build();
        break;
    case "chrome-grid":
    case "firefox-grid":
        // The third argument is the grid URL, and the optional fourth the browser binary on the grid; any
        // WebDriver remote end, such as a driver started by hand, serves as a grid.
        Dictionary<string, object?> vendorOptions = new()
        {
            ["args"] = new[] { browser == "chrome-grid" ? "--headless=new" : "--headless" },
        };
        if (args.Length > 3)
        {
            vendorOptions["binary"] = args[3];
        }

        // A direct proxy changes nothing, but exercises writing a ProxyConfiguration under native AOT.
        launcher = BrowserLauncher.Configure(browser == "chrome-grid" ? BrowserKind.Chrome : BrowserKind.Firefox)
            .LaunchUsingRemoteGrid(new Uri(browserExecutable))
            .WithSessionCapability(browser == "chrome-grid" ? "goog:chromeOptions" : "moz:firefoxOptions", vendorOptions)
            .WithSessionCapability("timeouts", new Dictionary<string, object?>() { ["pageLoad"] = 30000L, ["script"] = 10000 })
            .WithSessionCapability("proxy", new DirectProxyConfiguration())
            .Build();
        break;
    default:
        Console.Error.WriteLine($"Unknown browser: {browser}. Use 'firefox', 'chrome', 'firefox-driver', 'chrome-driver', 'firefox-grid', or 'chrome-grid'.");
        return 1;
}

BiDiDriver? driver = null;
try
{
    await launcher.StartAsync();
    await launcher.LaunchBrowserAsync();
    Console.WriteLine("Browser launched.");

    Transport transport = launcher.CreateTransport();
    driver = new BiDiDriver(TimeSpan.FromSeconds(30), transport);
    NavigationEventArgs? capturedNavigation = null;
    EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver((e) =>
    {
        capturedNavigation = e;
        Console.WriteLine($"Load event fired for {e.Url}");
    });

    // The browser-specific modules register their events and JSON metadata, which must happen before the driver starts.
    bool isChrome = browser.StartsWith("chrome", StringComparison.Ordinal);
    CdpModule? cdpModule = isChrome ? new CdpModule(driver) : null;
    ChromiumBrowsingContextModule? chromiumBrowsingContextModule = isChrome ? new ChromiumBrowsingContextModule(driver) : null;
    DebuggingModule? debuggingModule = isChrome ? null : new DebuggingModule(driver);
    ProfilerModule? profilerModule = isChrome ? null : new ProfilerModule(driver);
    FirefoxWebExtensionModule? webExtensionModule = isChrome ? null : new FirefoxWebExtensionModule(driver);

    // A consumer-defined command type is unknown to the library's source-generated context.
    // Registering our own context is the documented AOT pattern; without it, the command
    // below fails with "JsonTypeInfo metadata for type ... was not provided".
    driver.RegisterTypeInfoResolver(AotTestJsonContext.Default);
    await driver.StartAsync(launcher.ConnectionString);
    Console.WriteLine("BiDi connection established.");

    if (!launcher.IsBiDiSessionInitialized)
    {
        await driver.Session.NewSessionAsync(new NewCommandParameters());
        Console.WriteLine("Session created.");
    }

    // log.entryAdded is subscribed alongside the load event so that the run below can deserialize a
    // log.LogLevel. That is the one enum in the library reached only through EnumValueJsonConverter<T>
    // and its StringEnumValueConverter<T>, whose constructor enumerates the enum's fields
    // by reflection and reads their attributes. Native AOT is the only configuration in which
    // that could fail, and this application is the only place the suite runs natively compiled code.
    EntryAddedEventArgs? capturedLogEntry = null;
    EventObserver<EntryAddedEventArgs> logObserver = driver.Log.OnEntryAdded.AddObserver((e) => capturedLogEntry = e);

    await driver.Session.SubscribeAsync(new SubscribeCommandParameters([driver.BrowsingContext.OnLoad.EventName, driver.Log.OnEntryAdded.EventName]));

    GetTreeCommandResult tree = await driver.BrowsingContext.GetTreeAsync(new GetTreeCommandParameters());
    if (tree.ContextTree.Count == 0)
    {
        throw new InvalidOperationException("No browsing contexts found.");
    }

    string contextId = tree.ContextTree[0].BrowsingContextId;
    Console.WriteLine($"Browsing context: {contextId}");

    observer.StartCapturingTasks();
    NavigateCommandParameters navigateParams = new(contextId, url)
    {
        Wait = ReadinessState.Complete
    };
    await driver.BrowsingContext.NavigateAsync(navigateParams);
    Console.WriteLine($"Navigation to {url} complete.");

    // The result of the wait is tested, and the event args kept, because the default error behavior is
    // Ignore: a NavigationEventArgs that failed to deserialize under native AOT would leave the handler
    // uncalled, and this application would otherwise print PASS having exercised nothing. The wait ends
    // as soon as the handler's task is captured, so the bound only matters to a failing run.
    Task[] navigationTasks = await observer.WaitForCapturedTasksAsync(1, TimeSpan.FromSeconds(30));
    if (navigationTasks.Length != 1 || capturedNavigation is null)
    {
        throw new InvalidOperationException("Did not receive the browsingContext.load event within the timeout.");
    }

    if (string.IsNullOrEmpty(capturedNavigation.Url))
    {
        throw new InvalidOperationException("The browsingContext.load event arrived with no URL; its payload did not deserialize.");
    }

    Console.WriteLine($"Navigation event captured: {capturedNavigation.Url}");

    EvaluateCommandParameters evalParams = new("document.title", new ContextTarget(contextId), true);
    EvaluateResult evalResult = await driver.Script.EvaluateAsync(evalParams);

    if (evalResult is not EvaluateResultSuccess success)
    {
        throw new InvalidOperationException($"Script evaluation failed: result type was {evalResult.ResultType}");
    }

    string? title = success.Result.As<StringRemoteValue>().Value;
    Console.WriteLine($"Page title: {title}");

    if (usesDefaultPage && title != DefaultPageTitle)
    {
        throw new InvalidOperationException($"Expected page title '{DefaultPageTitle}', but got: '{title}'");
    }

    // Call a function with arguments — this exercises the CallFunctionCommandParameters
    // serialization path, which resolves the ArgumentValue polymorphic type hierarchy
    // including RemoteReference subtypes (RemoteObjectReference, SharedReference).
    CallFunctionCommandParameters callParams = new("(name) => `Hello, ${name}!`", true, new ContextTarget(contextId));
    callParams.Arguments.Add(LocalValue.String("World"));
    EvaluateResult callResult = await driver.Script.CallFunctionAsync(callParams);

    if (callResult is not EvaluateResultSuccess callSuccess)
    {
        throw new InvalidOperationException($"CallFunction failed: result type was {callResult.ResultType}");
    }

    string? greeting = callSuccess.Result.As<StringRemoteValue>().Value;
    Console.WriteLine($"CallFunction result: {greeting}");

    if (greeting != "Hello, World!")
    {
        throw new InvalidOperationException($"Expected 'Hello, World!' but got: '{greeting}'");
    }

    // Exchange a string holding half of a surrogate pair, which the library's own string converter and encoder handle.
    CallFunctionCommandParameters surrogateParams = new("(text) => text", true, new ContextTarget(contextId));
    surrogateParams.Arguments.Add(LocalValue.String("a\ud800b"));
    EvaluateResult surrogateResult = await driver.Script.CallFunctionAsync(surrogateParams);
    if (surrogateResult is not EvaluateResultSuccess surrogateSuccess || surrogateSuccess.Result.As<StringRemoteValue>().Value != "a\ud800b")
    {
        throw new InvalidOperationException("A string holding an unpaired surrogate was not returned unchanged");
    }

    Console.WriteLine("Unpaired surrogate round-tripped.");

    // A custom command routed through the registered resolver: session.status re-declared
    // with consumer-defined parameter and result types.
    AotStatusCommandResult status = await driver.ExecuteCommandAsync(new AotStatusCommandParameters());
    Console.WriteLine($"Custom status command: ready={status.IsReady}, message='{status.Message}'");
    if (status.Message is null)
    {
        throw new InvalidOperationException("Custom status command returned no message.");
    }

    // LocalValue.Number(decimal) must serialize under the source-generated context (CQ-3).
    CallFunctionCommandParameters decimalParams = new("(n) => n * 2", true, new ContextTarget(contextId));
    decimalParams.Arguments.Add(LocalValue.Number(2.5m));
    EvaluateResult decimalResult = await driver.Script.CallFunctionAsync(decimalParams);
    if (decimalResult is not EvaluateResultSuccess decimalSuccess)
    {
        throw new InvalidOperationException($"Decimal callFunction failed: result type was {decimalResult.ResultType}");
    }

    double doubled = decimalSuccess.Result.As<NumberRemoteValue>().Value;
    Console.WriteLine($"Decimal argument doubled: {doubled}");
    if (doubled != 5)
    {
        throw new InvalidOperationException($"Expected 5 but got {doubled}");
    }

    // Array and map remote values exercise the nested RemoteValue deserialization paths.
    EvaluateCommandParameters arrayParams = new("[1, 'two', true]", new ContextTarget(contextId), true);
    EvaluateResult arrayResult = await driver.Script.EvaluateAsync(arrayParams);
    if (arrayResult is not EvaluateResultSuccess arraySuccess)
    {
        throw new InvalidOperationException($"Array evaluate failed: result type was {arrayResult.ResultType}");
    }

    RemoteValueList array = arraySuccess.Result.As<CollectionRemoteValue>().Value
        ?? throw new InvalidOperationException("Array remote value had no value.");
    Console.WriteLine($"Array remote value with {array.Count} entries");
    if (array.Count != 3 || array[0].As<NumberRemoteValue>().Value != 1 || array[1].As<StringRemoteValue>().Value != "two" || !array[2].As<BooleanRemoteValue>().Value)
    {
        throw new InvalidOperationException("Array remote value did not round-trip.");
    }

    EvaluateCommandParameters mapParams = new("new Map([['answer', 42]])", new ContextTarget(contextId), true);
    EvaluateResult mapResult = await driver.Script.EvaluateAsync(mapParams);
    if (mapResult is not EvaluateResultSuccess mapSuccess)
    {
        throw new InvalidOperationException($"Map evaluate failed: result type was {mapResult.ResultType}");
    }

    RemoteValueDictionary map = mapSuccess.Result.As<KeyValuePairCollectionRemoteValue>().Value
        ?? throw new InvalidOperationException("Map remote value had no value.");
    Console.WriteLine($"Map remote value with {map.Count} entries");
    if (map.Count != 1 || map["answer"].As<NumberRemoteValue>().Value != 42)
    {
        throw new InvalidOperationException("Map remote value did not round-trip.");
    }

    // The polymorphic argument kinds. LocalArgumentValue.SerializableValue is object-typed, so the
    // source-generated context cannot see through it from the static type alone: these are the shapes
    // most at risk from trimming, and none of them was exercised here before. Sending them all in one
    // call means a single round trip covers map, object, regexp, date, bigint, array and set.
    CallFunctionCommandParameters polymorphicParams = new(
        "(map, obj, pattern, when, big, list, unique) => "
            + "`${map.get('k')}|${obj.k}|${pattern.source}|${when.getUTCFullYear()}|${big}|${list.length}|${unique.size}`",
        true,
        new ContextTarget(contextId));
    polymorphicParams.Arguments.Add(LocalValue.Map(new Dictionary<string, LocalValue> { ["k"] = LocalValue.String("mapValue") }));
    polymorphicParams.Arguments.Add(LocalValue.Object(new Dictionary<string, LocalValue> { ["k"] = LocalValue.String("objectValue") }));
    polymorphicParams.Arguments.Add(LocalValue.RegExp("ab+c", "i"));
    polymorphicParams.Arguments.Add(LocalValue.Date(new DateTime(2026, 9, 4, 0, 0, 0, DateTimeKind.Utc)));
    polymorphicParams.Arguments.Add(LocalValue.BigInt(BigInteger.Parse("9007199254740993", CultureInfo.InvariantCulture)));
    polymorphicParams.Arguments.Add(LocalValue.Array([LocalValue.Number(1), LocalValue.Number(2)]));
    polymorphicParams.Arguments.Add(LocalValue.Set([LocalValue.Number(1), LocalValue.Number(1), LocalValue.Number(2)]));

    EvaluateResult polymorphicResult = await driver.Script.CallFunctionAsync(polymorphicParams);
    if (polymorphicResult is not EvaluateResultSuccess polymorphicSuccess)
    {
        throw new InvalidOperationException($"Polymorphic callFunction failed: result type was {polymorphicResult.ResultType}");
    }

    string? polymorphic = polymorphicSuccess.Result.As<StringRemoteValue>().Value;
    Console.WriteLine($"Polymorphic arguments round-tripped: {polymorphic}");
    if (polymorphic != "mapValue|objectValue|ab+c|2026|9007199254740993|2|2")
    {
        throw new InvalidOperationException($"Polymorphic arguments did not round-trip; got '{polymorphic}'");
    }

    // PointerMoveAction.SerializableOrigin is object-typed for the same reason, and input.performActions
    // is the only command that reaches it.
    PerformActionsCommandParameters actionsParams = new(contextId);
    PointerSourceActions pointerActions = new("aot-pointer");
    pointerActions.Actions.Add(new PointerMoveAction(5, 7) { Origin = Origin.Viewport });
    actionsParams.Actions.Add(pointerActions);
    await driver.Input.PerformActionsAsync(actionsParams);
    Console.WriteLine("performActions with a pointer move accepted.");

    // The accessibility and context locators send their values as dictionaries, the one locator shape that is
    // not a string. Each is expected to find exactly one node, so a malformed value cannot pass unnoticed.
    LocateNodesCommandResult headingResult = await driver.BrowsingContext.LocateNodesAsync(new LocateNodesCommandParameters(contextId, new AccessibilityLocator { Role = "heading" }));
    Console.WriteLine($"Accessibility locator found {headingResult.Nodes.Count} node(s)");
    if (headingResult.Nodes.Count != 1 || headingResult.Nodes[0].Value?.LocalName != "h1")
    {
        throw new InvalidOperationException($"Expected the accessibility locator to find the page's single h1 heading, but found {headingResult.Nodes.Count} node(s)");
    }

    EvaluateCommandParameters addFrameParams = new(
        "new Promise((resolve) => { const frame = document.createElement('iframe'); frame.onload = () => resolve(); frame.srcdoc = '<p>Framed content</p>'; document.body.appendChild(frame); })",
        new ContextTarget(contextId),
        true);
    await driver.Script.EvaluateAsync(addFrameParams);
    GetTreeCommandResult frameTree = await driver.BrowsingContext.GetTreeAsync(new GetTreeCommandParameters { RootBrowsingContextId = contextId });
    IList<BrowsingContextInfo>? frames = frameTree.ContextTree[0].Children;
    if (frames is null || frames.Count != 1)
    {
        throw new InvalidOperationException($"Expected one child browsing context after adding an iframe, but found {frames?.Count ?? 0}");
    }

    LocateNodesCommandResult frameResult = await driver.BrowsingContext.LocateNodesAsync(new LocateNodesCommandParameters(contextId, new ContextLocator(frames[0].BrowsingContextId)));
    Console.WriteLine($"Context locator found {frameResult.Nodes.Count} node(s)");
    if (frameResult.Nodes.Count != 1 || frameResult.Nodes[0].Value?.LocalName != "iframe")
    {
        throw new InvalidOperationException($"Expected the context locator to find the iframe hosting the child context, but found {frameResult.Nodes.Count} node(s)");
    }

    // An element origin is the one origin that is an object rather than a string. A wheel scroll reaches
    // WheelScrollAction.SerializableOrigin, which, like the pointer move above, is object-typed.
    PerformActionsCommandParameters scrollParams = new(contextId);
    WheelSourceActions wheelActions = new("aot-wheel");
    wheelActions.Actions.Add(new WheelScrollAction(0, 0, 0, 10) { Origin = Origin.Element(headingResult.Nodes[0].ToSharedReference()) });
    scrollParams.Actions.Add(wheelActions);
    await driver.Input.PerformActionsAsync(scrollParams);
    Console.WriteLine("performActions with a wheel scroll from an element origin accepted.");

    // A script exception deserializes into EvaluateResultException with its details.
    EvaluateCommandParameters throwParams = new("(() => { throw new Error('boom'); })()", new ContextTarget(contextId), true);
    EvaluateResult throwResult = await driver.Script.EvaluateAsync(throwParams);
    if (throwResult is not EvaluateResultException scriptException || !scriptException.ExceptionDetails.Text.Contains("boom"))
    {
        throw new InvalidOperationException($"Expected a script exception mentioning 'boom' but got result type {throwResult.ResultType}");
    }

    Console.WriteLine($"Script exception captured: {scriptException.ExceptionDetails.Text}");

    // A console call raises log.entryAdded, whose level is a log.LogLevel. The specification maps the
    // "warn" console method to the "warn" level, so the expected value does not depend on the browser.
    logObserver.StartCapturingTasks();
    EvaluateCommandParameters consoleParams = new("console.warn('aot probe')", new ContextTarget(contextId), true);
    await driver.Script.EvaluateAsync(consoleParams);
    await logObserver.WaitForCapturedTasksCompleteAsync(1, TimeSpan.FromSeconds(30));

    if (capturedLogEntry is null)
    {
        throw new InvalidOperationException("No log.entryAdded event was received for the console call.");
    }

    Console.WriteLine($"Log entry captured: level={capturedLogEntry.Level}, text='{capturedLogEntry.Text}'");
    if (capturedLogEntry.Level != LogLevel.Warn)
    {
        throw new InvalidOperationException($"Expected LogLevel.Warn but got {capturedLogEntry.Level}");
    }

    logObserver.Dispose();

    // CDP parameters are object-typed, and CDP results and events are free-form objects.
    if (cdpModule is not null)
    {
        TaskCompletionSource<CdpEventReceivedEventArgs> cdpEventSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using EventObserver<CdpEventReceivedEventArgs> cdpObserver = cdpModule.OnEventReceived.AddObserver(e => cdpEventSource.TrySetResult(e));
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters($"{CdpModule.CdpModuleName}.Runtime.consoleAPICalled"));
        GetSessionCommandResult cdpSession = await cdpModule.GetSessionAsync(new GetSessionCommandParameters(contextId));
        SendCommandCommandParameters cdpParams = new("Runtime.evaluate") { SessionId = cdpSession.SessionId };
        cdpParams.CdpParameters["expression"] = "console.log('aot cdp probe'); ({ answer: 42 })";
        cdpParams.CdpParameters["serializationOptions"] = new Dictionary<string, object?> { ["serialization"] = "json" };
        SendCommandCommandResult cdpResult = await cdpModule.SendCommandAsync(cdpParams);
        object? answer = ((cdpResult.Result["result"] as ReceivedDataDictionary)?["value"] as ReceivedDataDictionary)?["answer"];
        if (answer is not 42L)
        {
            throw new InvalidOperationException($"Expected the CDP command to return a nested 42, but got: '{answer}'");
        }

        using JsonDocument cdpResultDocument = JsonDocument.Parse(cdpResult.ResultJson);
        int jsonAnswer = cdpResultDocument.RootElement.GetProperty("result").GetProperty("value").GetProperty("answer").GetInt32();
        if (jsonAnswer != 42)
        {
            throw new InvalidOperationException($"Expected the JSON of the CDP command result to contain a nested 42, but got: {jsonAnswer}");
        }

        CdpEventReceivedEventArgs cdpEvent = await cdpEventSource.Task.WaitAsync(TimeSpan.FromSeconds(30));
        object? cdpConsoleText = ((cdpEvent.CdpParameters["args"] as ReceivedDataList)?[0] as ReceivedDataDictionary)?["value"];
        if (cdpConsoleText is not "aot cdp probe")
        {
            throw new InvalidOperationException($"Expected a nested console argument in the CDP event, but got: '{cdpConsoleText}'");
        }

        Console.WriteLine($"CDP command and event round-tripped: {cdpEvent.CdpEventName}");
    }

    // The extension properties keep object-typed values, a list among them, in additional data.
    if (isChrome)
    {
        CreateUserContextCommandParameters userContextParameters = new() { ProxyServer = "http://127.0.0.1:1", ProxyBypassList = ["localhost"] };
        CreateUserContextCommandResult proxiedUserContext = await driver.Browser.CreateUserContextAsync(userContextParameters);
        Console.WriteLine($"User context created with a proxy: {proxiedUserContext.UserContextId}");
    }

    // An accessibility tree is a recursive type of another assembly.
    if (chromiumBrowsingContextModule is not null)
    {
        GetAccessibilityTreeCommandResult accessibilityTree = await chromiumBrowsingContextModule.GetAccessibilityTreeAsync(new GetAccessibilityTreeCommandParameters(contextId));
        if (accessibilityTree.Root.AccessibilityId.Length == 0 || accessibilityTree.Root.Children.Count == 0)
        {
            throw new InvalidOperationException("Expected an accessibility tree with an identified root that has children");
        }

        Console.WriteLine($"Accessibility tree received: root role={accessibilityTree.Root.Role}");
    }

    // A paused event nests the library's remote values inside another assembly's types.
    if (debuggingModule is not null)
    {
        TaskCompletionSource<PausedEventArgs> pausedSource = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using EventObserver<PausedEventArgs> pausedObserver = debuggingModule.OnPaused.AddObserver(e => pausedSource.TrySetResult(e));
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(debuggingModule.OnPaused.EventName));
        SetDebuggerEnabledCommandParameters enableParams = new() { IsDebuggerEnabled = true };
        enableParams.BrowsingContextIds.Add(contextId);
        await debuggingModule.SetDebuggerEnabledAsync(enableParams);

        Task<EvaluateResult> pausedEvaluation = driver.Script.EvaluateAsync(new EvaluateCommandParameters("(function probe(count) { debugger; let later = 1; return count * 2; })(21)", new ContextTarget(contextId), true));
        PausedEventArgs paused = await pausedSource.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Dictionary<string, ScopeVariable> variables = paused.CallFrames[0].ScopeChain.SelectMany(scope => scope.Variables).GroupBy(pair => pair.Key).ToDictionary(group => group.Key, group => group.First().Value);
        if (variables["count"].Value is not NumberRemoteValue { Value: 21 } || variables["later"].UnavailableReason != ScopeVariableUnavailableReason.Uninitialized)
        {
            throw new InvalidOperationException($"Expected the paused frame to hold count = 21 and an uninitialized variable, but got: {string.Join(", ", variables)}");
        }

        await debuggingModule.ResumeAsync(new ResumeCommandParameters(contextId));
        if ((await pausedEvaluation as EvaluateResultSuccess)?.Result is not NumberRemoteValue { Value: 42 })
        {
            throw new InvalidOperationException("Expected the resumed script to return 42.");
        }

        Console.WriteLine($"Debugger paused in {paused.CallFrames[0].FunctionName} and resumed.");
    }

    if (profilerModule is not null)
    {
        await profilerModule.StartAsync(new StartPresetCommandParameters("web-developer"));
        IsActiveCommandResult profilerState = await profilerModule.IsActiveAsync();
        StopCommandResult profile = await profilerModule.StopAsync(new StopCommandParameters() { DiscardRecording = true });
        if (!profilerState.IsActive || profile.ProfilePath is not null)
        {
            throw new InvalidOperationException("Expected the profiler to be active, and to discard its recording.");
        }

        Console.WriteLine("Profiler started and stopped.");
    }

    if (webExtensionModule is not null)
    {
        ListExtensionsCommandResult extensions = await webExtensionModule.ListExtensionsAsync();
        Console.WriteLine($"Extensions listed: {extensions.Extensions.Count}");
    }

    // An error response deserializes into WebDriverBiDiCommandException with its error code.
    try
    {
        await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("no-such-context", url));
        throw new InvalidOperationException("Navigating a nonexistent context should have failed.");
    }
    catch (WebDriverBiDiCommandException commandException)
    {
        Console.WriteLine($"Error response captured: {commandException.ErrorCode} - {commandException.ProtocolErrorMessage}");
        if (commandException.ErrorCode != ErrorCode.NoSuchFrame)
        {
            throw new InvalidOperationException($"Expected ErrorCode.NoSuchFrame but got {commandException.ErrorCode}");
        }
    }

    Console.WriteLine($"PASS: Integration test succeeded — connected to {browser}, navigated to web page, verified page title, callFunction, a custom command through a registered resolver, decimal/array/map values, the polymorphic argument kinds, input.performActions with viewport and element origins, the accessibility and context locators, a log entry level, a script exception and an error response.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"FAIL: {ex.GetType().Name}: {ex.Message}");
    Console.Error.WriteLine(ex.StackTrace);
    return 1;
}
finally
{
    if (driver is not null)
    {
        try
        {
            await driver.StopAsync();
        }
        catch
        {
            // Best effort cleanup
        }
    }

    try
    {
        await launcher.QuitBrowserAsync();
    }
    catch
    {
        // Best effort cleanup
    }
}

/// <summary>
/// A consumer-defined command: session.status re-declared with the consumer's own types.
/// </summary>
public class AotStatusCommandParameters : CommandParameters<AotStatusCommandResult>
{
    [JsonIgnore]
    public override string MethodName => "session.status";
}

/// <summary>
/// The consumer-defined result of the command.
/// </summary>
public record AotStatusCommandResult : CommandResult
{
    [JsonIgnore]
    public override bool IsError => false;

    [JsonPropertyName("ready")]
    public bool IsReady { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }
}

/// <summary>
/// The consumer's source-generated context: just the parameters and result types, as the
/// AOT compatibility guide prescribes. The response envelope is handled by the library.
/// </summary>
[JsonSerializable(typeof(AotStatusCommandParameters))]
[JsonSerializable(typeof(AotStatusCommandResult))]
internal partial class AotTestJsonContext : JsonSerializerContext
{
}
