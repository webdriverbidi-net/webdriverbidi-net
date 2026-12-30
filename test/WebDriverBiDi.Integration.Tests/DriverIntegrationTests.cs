namespace WebDriverBiDi.Integration.Tests;

using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading.Channels;
using PinchHitter;
using WebDriverBiDi.Client.Browsers;
using WebDriverBiDi.Browser;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Chromium.BrowsingContext;
using WebDriverBiDi.Chromium.Cdp;
using WebDriverBiDi.Chromium.Browser;
using WebDriverBiDi.Chromium.Network;
using WebDriverBiDi.Chromium.Storage;
using WebDriverBiDi.Emulation;
using WebDriverBiDi.Firefox.BrowsingContext;
using WebDriverBiDi.Firefox.Debugging;
using WebDriverBiDi.Firefox.Profiler;
using WebDriverBiDi.Firefox.Session;
using WebDriverBiDi.Firefox.WebExtension;
using WebDriverBiDi.Input;
using WebDriverBiDi.Log;
using WebDriverBiDi.Network;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;
using WebDriverBiDi.Storage;
using WebDriverBiDi.WebExtension;

public class DriverIntegrationTests
{
    private static readonly TimeSpan IntegrationTestTimeout = TimeSpan.FromSeconds(60);
    private readonly List<string> driverLog = [];
    private BrowserLauncher? browserLauncher;

    [Theory]
    [InlineData(TestBrowser.Firefox)]
    [InlineData(TestBrowser.Chrome)]
    public async Task TestCanNavigate(TestBrowser browser)
    {
        // Ensure the browser is available before running each test
        // In CI: skips test if browser executable not configured
        // Locally: allows test to run with system-installed browser
        BrowserTestHelper.EnsureBrowserAvailable(browser);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(browser);
        await using Server server = await this.CreateTestServer();
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);

        string navigatedUrl = string.Empty;
        await using EventObserver<NavigationEventArgs> navigationObserver = driver.BrowsingContext.OnLoad.AddObserver(e => navigatedUrl = e.Url);
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.BrowsingContext.OnLoad.EventName), cancellationToken: TestContext.Current.CancellationToken);

        string browsingContextId = await this.GetBrowsingContext(driver);

        navigationObserver.StartCapturingTasks();
        NavigateCommandParameters navigateParams = new(browsingContextId, $"http://localhost:{server.Port}/index.html")
        {
            Wait = ReadinessState.Complete
        };
        await driver.BrowsingContext.NavigateAsync(navigateParams, cancellationToken: TestContext.Current.CancellationToken);

        Task[] capturedTasks = await navigationObserver.WaitForCapturedTasksAsync(1, IntegrationTestTimeout, TestContext.Current.CancellationToken);
        await Assert.Single(capturedTasks);
        Assert.Equal($"http://localhost:{server.Port}/index.html", navigatedUrl);

        // Attempt to gracefully close the browser. If the test fails, the
        // browser process will be cleaned up when the launcher is disposed.
        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(TestBrowser.Firefox)]
    [InlineData(TestBrowser.Chrome)]
    public async Task TestCanExecuteScript(TestBrowser browser)
    {
        // Ensure the browser is available before running each test
        // In CI: skips test if browser executable not configured
        // Locally: allows test to run with system-installed browser
        BrowserTestHelper.EnsureBrowserAvailable(browser);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(browser);
        await using Server server = await this.CreateTestServer();
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);

        string browsingContextId = await this.GetBrowsingContext(driver);
        NavigateCommandParameters navigateParams = new(browsingContextId, $"http://localhost:{server.Port}/index.html")
        {
            Wait = ReadinessState.Complete
        };
        await driver.BrowsingContext.NavigateAsync(navigateParams, cancellationToken: TestContext.Current.CancellationToken);

        string functionDefinition = "(first, second) => first + second";
        List<LocalValue> arguments =
        [
            LocalValue.Number(3),
            LocalValue.Number(5),
        ];

        CallFunctionCommandParameters callFunctionParams = new(functionDefinition, true, new ContextTarget(browsingContextId));
        callFunctionParams.Arguments.AddRange(arguments);

        EvaluateResult scriptResult = await driver.Script.CallFunctionAsync(callFunctionParams, cancellationToken: TestContext.Current.CancellationToken);
        Assert.IsType<EvaluateResultSuccess>(scriptResult);
        EvaluateResultSuccess successResult = (EvaluateResultSuccess)scriptResult;
        Assert.IsType<NumberRemoteValue>(successResult.Result);
        NumberRemoteValue resultValue = (NumberRemoteValue)successResult.Result;
        Assert.Equal(8, resultValue.ToInt());

        // Attempt to gracefully close the browser. If the test fails, the
        // browser process will be cleaned up when the launcher is disposed.
        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(TestBrowser.Firefox)]
    [InlineData(TestBrowser.Chrome)]
    public async Task TestCanExchangeUnpairedSurrogates(TestBrowser browser)
    {
        BrowserTestHelper.EnsureBrowserAvailable(browser);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(browser);
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);
        string browsingContextId = await this.GetBrowsingContext(driver);

        // The browser checks the string it receives, and returns half of a character of its own.
        CallFunctionCommandParameters callFunctionParams = new("text => text === 'a' + '\\u{1F600}'[0] + 'b' ? '\\u{1F600}'[1] : 'received ' + escape(text)", true, new ContextTarget(browsingContextId));
        callFunctionParams.Arguments.Add(LocalValue.String("a\ud83db"));
        EvaluateResult scriptResult = await driver.Script.CallFunctionAsync(callFunctionParams, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("\ude00", Assert.IsType<EvaluateResultSuccess>(scriptResult).Result.As<StringRemoteValue>().Value);

        TaskCompletionSource<EntryAddedEventArgs> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using EventObserver<EntryAddedEventArgs> logObserver = driver.Log.OnEntryAdded.AddObserver(e => received.TrySetResult(e));
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName), cancellationToken: TestContext.Current.CancellationToken);
        await driver.Script.EvaluateAsync(new EvaluateCommandParameters("console.log('\\u{1F600}'[0])", new ContextTarget(browsingContextId), true), cancellationToken: TestContext.Current.CancellationToken);
        EntryAddedEventArgs entry = await received.Task.WaitAsync(IntegrationTestTimeout, TestContext.Current.CancellationToken);
        Assert.Equal("\ud83d", entry.Text);

        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(TestBrowser.Firefox)]
    [InlineData(TestBrowser.Chrome)]
    public async Task TestCanClickLink(TestBrowser browser)
    {
        // Ensure the browser is available before running each test
        // In CI: skips test if browser executable not configured
        // Locally: allows test to run with system-installed browser
        BrowserTestHelper.EnsureBrowserAvailable(browser);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(browser);
        await using Server server = await this.CreateTestServer();
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);

        string browsingContextId = await this.GetBrowsingContext(driver);
        NavigateCommandParameters navigateParams = new(browsingContextId, $"http://localhost:{server.Port}/index.html")
        {
            Wait = ReadinessState.Complete
        };
        await driver.BrowsingContext.NavigateAsync(navigateParams, cancellationToken: TestContext.Current.CancellationToken);
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.BrowsingContext.OnLoad.EventName), cancellationToken: TestContext.Current.CancellationToken);

        string navigatedUrl = string.Empty;
        await using EventObserver<NavigationEventArgs> navigationObserver = driver.BrowsingContext.OnLoad.AddObserver(e => navigatedUrl = e.Url);

        LocateNodesCommandParameters locateNodesParams = new(browsingContextId, new CssLocator("a"));
        LocateNodesCommandResult locateResult = await driver.BrowsingContext.LocateNodesAsync(locateNodesParams, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(locateResult.Nodes);

        NodeRemoteValue nodeRemoteValue = locateResult.Nodes[0];
        SharedReference elementReference = nodeRemoteValue.ToSharedReference();

        navigationObserver.StartCapturingTasks();
        InputBuilder inputBuilder = new();
        inputBuilder.AddClickOnElementAction(elementReference);
        PerformActionsCommandParameters actionsParams = new(browsingContextId);
        actionsParams.Actions.AddRange(inputBuilder.Build());
        await driver.Input.PerformActionsAsync(actionsParams, cancellationToken: TestContext.Current.CancellationToken);

        Task[] capturedTasks = await navigationObserver.WaitForCapturedTasksAsync(1, IntegrationTestTimeout, TestContext.Current.CancellationToken);
        await Assert.Single(capturedTasks);
        Assert.Equal($"http://localhost:{server.Port}/details.html", navigatedUrl);

        // Attempt to gracefully close the browser. If the test fails, the
        // browser process will be cleaned up when the launcher is disposed.
        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(TestBrowser.Firefox)]
    [InlineData(TestBrowser.Chrome)]
    public async Task TestCanSubmitForm(TestBrowser browser)
    {
        // Ensure the browser is available before running each test
        // In CI: skips test if browser executable not configured
        // Locally: allows test to run with system-installed browser
        BrowserTestHelper.EnsureBrowserAvailable(browser);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(browser);
        await using Server server = await this.CreateTestServer();
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);

        string browsingContextId = await this.GetBrowsingContext(driver);
        NavigateCommandParameters navigateParams = new(browsingContextId, $"http://localhost:{server.Port}/formInput.html")
        {
            Wait = ReadinessState.Complete
        };
        await driver.BrowsingContext.NavigateAsync(navigateParams, cancellationToken: TestContext.Current.CancellationToken);
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.BrowsingContext.OnLoad.EventName), cancellationToken: TestContext.Current.CancellationToken);

        string navigatedUrl = string.Empty;
        await using EventObserver<NavigationEventArgs> navigationObserver = driver.BrowsingContext.OnLoad.AddObserver(e => navigatedUrl = e.Url);

        LocateNodesCommandParameters locateNodesParams = new(browsingContextId, new CssLocator("input#dataToSend"));
        LocateNodesCommandResult locateResult = await driver.BrowsingContext.LocateNodesAsync(locateNodesParams, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(locateResult.Nodes);

        NodeRemoteValue nodeRemoteValue = locateResult.Nodes[0];
        SharedReference elementReference = nodeRemoteValue.ToSharedReference();

        navigationObserver.StartCapturingTasks();
        InputBuilder inputBuilder = new();
        inputBuilder.AddClickOnElementAction(elementReference);
        inputBuilder.AddSendKeysToActiveElementAction("Hello WebDriver BiDi" + Keys.Enter);
        PerformActionsCommandParameters actionsParams = new(browsingContextId);
        actionsParams.Actions.AddRange(inputBuilder.Build());
        await driver.Input.PerformActionsAsync(actionsParams, cancellationToken: TestContext.Current.CancellationToken);

        Task[] capturedTasks = await navigationObserver.WaitForCapturedTasksAsync(1, IntegrationTestTimeout, TestContext.Current.CancellationToken);
        await Assert.Single(capturedTasks);
        Assert.Equal($"http://localhost:{server.Port}/processForm", navigatedUrl);

        LocateNodesCommandParameters locateFormResultParams = new(browsingContextId, new CssLocator("span"))
        {
            SerializationOptions = new()
            {
                MaxDomDepth = SerializationOptions.InfiniteMaxDomDepth,
            },
        };
        LocateNodesCommandResult locateFormResult = await driver.BrowsingContext.LocateNodesAsync(locateFormResultParams, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Single(locateFormResult.Nodes);

        NodeRemoteValue resultNodeRemoteValue = locateFormResult.Nodes[0];
        NodeProperties resultNodeProperties = resultNodeRemoteValue.GetNodeProperties();
        Assert.NotNull(resultNodeProperties.Children);
        Assert.Single(resultNodeProperties.Children);
        NodeRemoteValue textContentValue = resultNodeProperties.Children[0];
        Assert.Equal("Hello WebDriver BiDi", textContentValue.GetNodeProperties().NodeValue);

        // Attempt to gracefully close the browser. If the test fails, the
        // browser process will be cleaned up when the launcher is disposed.
        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(TestBrowser.Firefox)]
    [InlineData(TestBrowser.Chrome)]
    public async Task TestCanReceiveLogEntries(TestBrowser browser)
    {
        BrowserTestHelper.EnsureBrowserAvailable(browser);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(browser);
        await using Server server = await this.CreateTestServer();
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);

        string browsingContextId = await this.GetBrowsingContext(driver);
        await this.NavigateAsync(driver, browsingContextId, $"http://localhost:{server.Port}/index.html");

        EntryAddedEventArgs? capturedEntry = null;
        await using EventObserver<EntryAddedEventArgs> logObserver = driver.Log.OnEntryAdded.AddObserver(e => capturedEntry = e);
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName), cancellationToken: TestContext.Current.CancellationToken);

        logObserver.StartCapturingTasks();
        EvaluateCommandParameters consoleParams = new("console.log('integration log entry')", new ContextTarget(browsingContextId), true);
        await driver.Script.EvaluateAsync(consoleParams, cancellationToken: TestContext.Current.CancellationToken);

        Task[] capturedTasks = await logObserver.WaitForCapturedTasksAsync(1, IntegrationTestTimeout, TestContext.Current.CancellationToken);
        await Assert.Single(capturedTasks);
        Assert.NotNull(capturedEntry);
        ConsoleEntryAddedEventArgs consoleEntry = Assert.IsType<ConsoleEntryAddedEventArgs>(capturedEntry);
        Assert.Equal("console", consoleEntry.Type);
        Assert.Equal("log", consoleEntry.Method);
        Assert.Equal(LogLevel.Info, capturedEntry.Level);
        Assert.Equal("integration log entry", capturedEntry.Text);

        // Attempt to gracefully close the browser. If the test fails, the
        // browser process will be cleaned up when the launcher is disposed.
        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(TestBrowser.Firefox)]
    [InlineData(TestBrowser.Chrome)]
    public async Task TestCanInterceptAndContinueRequest(TestBrowser browser)
    {
        BrowserTestHelper.EnsureBrowserAvailable(browser);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(browser);
        await using Server server = await this.CreateTestServer();
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);

        string browsingContextId = await this.GetBrowsingContext(driver);
        await this.NavigateAsync(driver, browsingContextId, $"http://localhost:{server.Port}/index.html");

        // The handler only records the blocked request. Continuing it is a command, and a command sent from a
        // synchronous handler would wait on the very dispatch that is running the handler.
        string detailsUrl = $"http://localhost:{server.Port}/details.html";
        TaskCompletionSource<BeforeRequestSentEventArgs> blockedRequest = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using EventObserver<BeforeRequestSentEventArgs> requestObserver = driver.Network.OnBeforeRequestSent.AddObserver(e =>
        {
            if (e.IsBlocked && e.Request.Url == detailsUrl)
            {
                blockedRequest.TrySetResult(e);
            }
        });
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Network.OnBeforeRequestSent.EventName), cancellationToken: TestContext.Current.CancellationToken);

        AddInterceptCommandParameters interceptParams = new(InterceptPhase.BeforeRequestSent);
        interceptParams.BrowsingContextIds.Add(browsingContextId);
        interceptParams.UrlPatterns.Add(new UrlPatternString(detailsUrl));
        AddInterceptCommandResult intercept = await driver.Network.AddInterceptAsync(interceptParams, cancellationToken: TestContext.Current.CancellationToken);

        // The navigation cannot finish while its request is held by the intercept, so its completing after the
        // continue is what proves the continue reached the browser.
        NavigateCommandParameters navigateParams = new(browsingContextId, detailsUrl)
        {
            Wait = ReadinessState.Complete
        };
        Task<NavigateCommandResult> navigation = driver.BrowsingContext.NavigateAsync(navigateParams, cancellationToken: TestContext.Current.CancellationToken);

        BeforeRequestSentEventArgs blocked = await blockedRequest.Task.WaitAsync(IntegrationTestTimeout, TestContext.Current.CancellationToken);
        Assert.False(navigation.IsCompleted);
        Assert.NotNull(blocked.InterceptIds);
        Assert.Contains(intercept.InterceptId, blocked.InterceptIds);

        await driver.Network.ContinueRequestAsync(new ContinueRequestCommandParameters(blocked.Request.RequestId), cancellationToken: TestContext.Current.CancellationToken);
        NavigateCommandResult navigationResult = await navigation.WaitAsync(IntegrationTestTimeout, TestContext.Current.CancellationToken);
        Assert.Equal(detailsUrl, navigationResult.Url);

        // Attempt to gracefully close the browser. If the test fails, the
        // browser process will be cleaned up when the launcher is disposed.
        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(TestBrowser.Firefox)]
    [InlineData(TestBrowser.Chrome)]
    public async Task TestCanSetAndGetCookies(TestBrowser browser)
    {
        BrowserTestHelper.EnsureBrowserAvailable(browser);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(browser);
        await using Server server = await this.CreateTestServer();
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);

        string browsingContextId = await this.GetBrowsingContext(driver);
        await this.NavigateAsync(driver, browsingContextId, $"http://localhost:{server.Port}/index.html");

        PartialCookie cookie = new("integrationCookie", BytesValue.FromString("cookieValue"), "localhost")
        {
            Path = "/",
        };
        SetCookieCommandParameters setCookieParams = new(cookie)
        {
            Partition = new BrowsingContextPartitionDescriptor(browsingContextId),
        };
        await driver.Storage.SetCookieAsync(setCookieParams, cancellationToken: TestContext.Current.CancellationToken);

        GetCookiesCommandParameters getCookiesParams = new()
        {
            Filter = new CookieFilter { Name = "integrationCookie" },
            Partition = new BrowsingContextPartitionDescriptor(browsingContextId),
        };
        GetCookiesCommandResult cookies = await driver.Storage.GetCookiesAsync(getCookiesParams, cancellationToken: TestContext.Current.CancellationToken);
        WebDriverBiDi.Network.Cookie storedCookie = Assert.Single(cookies.Cookies);
        Assert.Equal("integrationCookie", storedCookie.Name);
        Assert.Equal("cookieValue", storedCookie.Value.Value);

        // The page sees the cookie too, so it was set in the partition the page uses rather than merely recorded.
        EvaluateCommandParameters readCookieParams = new("document.cookie", new ContextTarget(browsingContextId), true);
        EvaluateResultSuccess readCookieResult = Assert.IsType<EvaluateResultSuccess>(await driver.Script.EvaluateAsync(readCookieParams, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("integrationCookie=cookieValue", readCookieResult.Result.As<StringRemoteValue>().Value);

        // Attempt to gracefully close the browser. If the test fails, the
        // browser process will be cleaned up when the launcher is disposed.
        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(TestBrowser.Firefox)]
    [InlineData(TestBrowser.Chrome)]
    public async Task TestCanOverrideAndResetUserAgent(TestBrowser browser)
    {
        BrowserTestHelper.EnsureBrowserAvailable(browser);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(browser);
        await using Server server = await this.CreateTestServer();
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);

        string browsingContextId = await this.GetBrowsingContext(driver);
        string pageUrl = $"http://localhost:{server.Port}/index.html";
        const string OverrideUserAgent = "WebDriverBiDi.NET integration test user agent";

        SetUserAgentOverrideCommandParameters overrideParams = new()
        {
            UserAgent = OverrideUserAgent,
        };
        overrideParams.BrowsingContextIds.Add(browsingContextId);
        await driver.Emulation.SetUserAgentOverrideAsync(overrideParams, cancellationToken: TestContext.Current.CancellationToken);

        await this.NavigateAsync(driver, browsingContextId, pageUrl);
        Assert.Equal(OverrideUserAgent, await this.GetUserAgentAsync(driver, browsingContextId));

        SetUserAgentOverrideCommandParameters resetParams = SetUserAgentOverrideCommandParameters.ResetUserAgentOverride;
        resetParams.BrowsingContextIds.Add(browsingContextId);
        await driver.Emulation.SetUserAgentOverrideAsync(resetParams, cancellationToken: TestContext.Current.CancellationToken);

        await this.NavigateAsync(driver, browsingContextId, pageUrl);
        Assert.NotEqual(OverrideUserAgent, await this.GetUserAgentAsync(driver, browsingContextId));

        // Attempt to gracefully close the browser. If the test fails, the
        // browser process will be cleaned up when the launcher is disposed.
        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestCanUseCdpInChrome()
    {
        BrowserTestHelper.EnsureBrowserAvailable(TestBrowser.Chrome);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(TestBrowser.Chrome);
        CdpModule? module = null;
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher, unstartedDriver => module = new CdpModule(unstartedDriver));
        Assert.NotNull(module);
        string browsingContextId = await this.GetBrowsingContext(driver);

        GetSessionCommandResult session = await module.GetSessionAsync(new GetSessionCommandParameters(browsingContextId), cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(session.SessionId);

        // Evaluating in the resolved execution context shows that it is the realm's own.
        const string ConsoleEventName = "Runtime.consoleAPICalled";
        EvaluateResult realmResult = await driver.Script.EvaluateAsync(new EvaluateCommandParameters("globalThis.realmMarker = 'marked'", new ContextTarget(browsingContextId), true), cancellationToken: TestContext.Current.CancellationToken);
        ResolveRealmCommandResult executionContext = await module.ResolveRealmAsync(new ResolveRealmCommandParameters(realmResult.RealmId), cancellationToken: TestContext.Current.CancellationToken);

        string consoleText = Guid.NewGuid().ToString();
        TaskCompletionSource<CdpEventReceivedEventArgs> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using EventObserver<CdpEventReceivedEventArgs> observer = module.OnEventReceived.AddObserver(e => received.TrySetResult(e));
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters($"{CdpModule.CdpModuleName}.{ConsoleEventName}"), cancellationToken: TestContext.Current.CancellationToken);

        SendCommandCommandParameters evaluateParams = new("Runtime.evaluate") { SessionId = session.SessionId };
        evaluateParams.CdpParameters["expression"] = $"console.log('{consoleText}'); ({{ marker: realmMarker }})";
        evaluateParams.CdpParameters["contextId"] = executionContext.ExecutionContextId;
        evaluateParams.CdpParameters["serializationOptions"] = new Dictionary<string, object?> { ["serialization"] = "json" };
        SendCommandCommandResult evaluation = await module.SendCommandAsync(evaluateParams, cancellationToken: TestContext.Current.CancellationToken);

        ReceivedDataDictionary remoteObject = Assert.IsType<ReceivedDataDictionary>(evaluation.Result["result"]);
        ReceivedDataDictionary value = Assert.IsType<ReceivedDataDictionary>(remoteObject["value"]);
        Assert.Equal("marked", value["marker"]);

        CdpEventReceivedEventArgs eventArgs = await received.Task.WaitAsync(IntegrationTestTimeout, TestContext.Current.CancellationToken);
        Assert.Equal(ConsoleEventName, eventArgs.CdpEventName);
        Assert.Equal(session.SessionId, eventArgs.SessionId);
        ReceivedDataList consoleArguments = Assert.IsType<ReceivedDataList>(eventArgs.CdpParameters["args"]);
        ReceivedDataDictionary consoleArgument = Assert.IsType<ReceivedDataDictionary>(Assert.Single(consoleArguments));
        Assert.Equal(consoleText, consoleArgument["value"]);

        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestCanGetAccessibilityTreeInChrome()
    {
        BrowserTestHelper.EnsureBrowserAvailable(TestBrowser.Chrome);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(TestBrowser.Chrome);
        ChromiumBrowsingContextModule? module = null;
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher, unstartedDriver => module = new ChromiumBrowsingContextModule(unstartedDriver));
        Assert.NotNull(module);
        string browsingContextId = await this.GetBrowsingContext(driver);
        await this.NavigateAsync(driver, browsingContextId, "data:text/html,<button>Press me</button>");

        GetAccessibilityTreeCommandResult tree = await module.GetAccessibilityTreeAsync(new GetAccessibilityTreeCommandParameters(browsingContextId), cancellationToken: TestContext.Current.CancellationToken);

        Queue<AccessibilityNode> pending = new([tree.Root]);
        List<AccessibilityNode> nodes = [];
        while (pending.TryDequeue(out AccessibilityNode? node))
        {
            nodes.Add(node);
            foreach (AccessibilityNode child in node.Children)
            {
                pending.Enqueue(child);
            }
        }

        AccessibilityNode button = Assert.Single(nodes, node => node.Role == "button");
        Assert.Equal("Press me", button.Name);
        Assert.NotNull(button.SharedId);

        // The shared ID identifies the DOM node to the standard commands.
        CallFunctionCommandParameters tagNameParams = new("element => element.tagName", true, new ContextTarget(browsingContextId));
        tagNameParams.Arguments.Add(new SharedReference(button.SharedId));
        EvaluateResult tagName = await driver.Script.CallFunctionAsync(tagNameParams, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("BUTTON", Assert.IsType<StringRemoteValue>(Assert.IsType<EvaluateResultSuccess>(tagName).Result).Value);

        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestChromeSendsRequestFields()
    {
        BrowserTestHelper.EnsureBrowserAvailable(TestBrowser.Chrome);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(TestBrowser.Chrome);
        await using Server server = await this.CreateTestServer();
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);
        string browsingContextId = await this.GetBrowsingContext(driver);
        await this.NavigateAsync(driver, browsingContextId, $"http://localhost:{server.Port}/index.html");

        TaskCompletionSource<RequestData> sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using EventObserver<BeforeRequestSentEventArgs> observer = driver.Network.OnBeforeRequestSent.AddObserver(e =>
        {
            if (e.Request.Url.EndsWith("/processForm", StringComparison.Ordinal))
            {
                sent.TrySetResult(e.Request);
            }
        });
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Network.OnBeforeRequestSent.EventName), cancellationToken: TestContext.Current.CancellationToken);
        await driver.Script.EvaluateAsync(new EvaluateCommandParameters("fetch('/processForm', { method: 'POST', body: 'dataToSend=value' }).then(() => true)", new ContextTarget(browsingContextId), true), cancellationToken: TestContext.Current.CancellationToken);

        RequestData request = await sent.Task.WaitAsync(IntegrationTestTimeout, TestContext.Current.CancellationToken);
        Assert.True(request.HasPostData);
        Assert.Equal("dataToSend=value", request.PostData);
        Assert.Equal("Fetch", request.ResourceType);

        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestChromeKeepsCookieFields()
    {
        BrowserTestHelper.EnsureBrowserAvailable(TestBrowser.Chrome);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(TestBrowser.Chrome);
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);

        string cookieName = $"cookie{Guid.NewGuid():N}";
        PartialCookie cookie = new(cookieName, BytesValue.FromString("value"), "example.com")
        {
            Secure = true,
            Priority = CookiePriority.High,
            SourcePort = 8443,
            SourceScheme = CookieSourceScheme.Secure,
            Url = "https://example.com:8443/",
        };
        await driver.Storage.SetCookieAsync(new SetCookieCommandParameters(cookie), cancellationToken: TestContext.Current.CancellationToken);
        GetCookiesCommandResult result = await driver.Storage.GetCookiesAsync(new GetCookiesCommandParameters() { Filter = new CookieFilter() { Name = cookieName } }, cancellationToken: TestContext.Current.CancellationToken);

        WebDriverBiDi.Network.Cookie stored = Assert.Single(result.Cookies);
        Assert.Equal(CookiePriority.High, stored.Priority);
        Assert.Equal(8443, stored.SourcePort);
        Assert.Equal(CookieSourceScheme.Secure, stored.SourceScheme);
        Assert.True(stored.IsSession);

        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestChromeKeepsCookiePartitions()
    {
        BrowserTestHelper.EnsureBrowserAvailable(TestBrowser.Chrome);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(TestBrowser.Chrome);
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);

        const string TopLevelSite = "https://example.com";
        string cookieName = $"cookie{Guid.NewGuid():N}";

        // One cookie takes its partition from its own field, and the other from the partition of the command.
        PartialCookie sameSite = new(cookieName, BytesValue.FromString("same-site"), "example.com") { Secure = true, PartitionKey = new CookiePartitionKey(TopLevelSite, false) };
        await driver.Storage.SetCookieAsync(new SetCookieCommandParameters(sameSite), cancellationToken: TestContext.Current.CancellationToken);
        StorageKeyPartitionDescriptor crossSitePartition = new() { SourceOrigin = TopLevelSite, HasCrossSiteAncestor = true };
        PartialCookie crossSite = new(cookieName, BytesValue.FromString("cross-site"), "example.com") { Secure = true };
        SetCookieCommandResult setResult = await driver.Storage.SetCookieAsync(new SetCookieCommandParameters(crossSite) { Partition = crossSitePartition }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(setResult.PartitionKey.HasCrossSiteAncestor);

        CookieFilter filter = new() { Name = cookieName };
        GetCookiesCommandResult all = await driver.Storage.GetCookiesAsync(new GetCookiesCommandParameters() { Filter = filter }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, all.Cookies.Count);
        Assert.Equal(new CookiePartitionKey(TopLevelSite, false), Assert.Single(all.Cookies, cookie => cookie.Value.Value == "same-site").PartitionKey);
        Assert.Equal(new CookiePartitionKey(TopLevelSite, true), Assert.Single(all.Cookies, cookie => cookie.Value.Value == "cross-site").PartitionKey);

        GetCookiesCommandResult selected = await driver.Storage.GetCookiesAsync(new GetCookiesCommandParameters() { Filter = filter, Partition = crossSitePartition }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("cross-site", Assert.Single(selected.Cookies).Value.Value);
        Assert.True(selected.PartitionKey.HasCrossSiteAncestor);

        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestChromeUsesProxyFields()
    {
        BrowserTestHelper.EnsureBrowserAvailable(TestBrowser.Chrome);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(TestBrowser.Chrome);
        await using Server server = await this.CreateTestServer();
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);
        NavigateCommandParameters CreateNavigation(string browsingContextId) => new(browsingContextId, $"http://localhost:{server.Port}/index.html") { Wait = ReadinessState.Complete };

        // Nothing listens on port 1, so a page loads only when the proxy is bypassed. Chromium bypasses it for localhost
        // unless the bypass list says otherwise.
        CreateUserContextCommandParameters proxied = new() { ProxyServer = "http://127.0.0.1:1", ProxyBypassList = ["<-loopback>"] };
        CreateUserContextCommandParameters bypassed = new() { ProxyServer = "http://127.0.0.1:1", ProxyBypassList = ["<-loopback>", "localhost"] };
        string proxiedContextId = await CreateContextAsync(proxied);
        string bypassedContextId = await CreateContextAsync(bypassed);

        await Assert.ThrowsAsync<WebDriverBiDiCommandException>(() => driver.BrowsingContext.NavigateAsync(CreateNavigation(proxiedContextId), cancellationToken: TestContext.Current.CancellationToken));
        await driver.BrowsingContext.NavigateAsync(CreateNavigation(bypassedContextId), cancellationToken: TestContext.Current.CancellationToken);

        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);

        async Task<string> CreateContextAsync(CreateUserContextCommandParameters parameters)
        {
            CreateUserContextCommandResult userContext = await driver.Browser.CreateUserContextAsync(parameters, cancellationToken: TestContext.Current.CancellationToken);
            CreateCommandResult browsingContext = await driver.BrowsingContext.CreateAsync(new CreateCommandParameters(CreateType.Tab) { UserContextId = userContext.UserContextId }, cancellationToken: TestContext.Current.CancellationToken);
            return browsingContext.BrowsingContextId;
        }
    }

    [Fact]
    public async Task TestCanListExtensionsInFirefox()
    {
        BrowserTestHelper.EnsureBrowserAvailable(TestBrowser.Firefox);

        // Firefox reports an extension's policy and source URL only when system access is allowed.
        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(TestBrowser.Firefox, allowFirefoxSystemAccess: true);
        FirefoxWebExtensionModule? module = null;
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher, unstartedDriver => module = new FirefoxWebExtensionModule(unstartedDriver));
        Assert.NotNull(module);

        const string ExtensionName = "WebDriverBiDi.NET integration test";
        InstallCommandResult installed = await driver.WebExtension.InstallAsync(new InstallCommandParameters(new ExtensionBase64Encoded(CreateExtensionArchive(ExtensionName))) { AllowPrivateBrowsing = true, IsPermanent = false }, cancellationToken: TestContext.Current.CancellationToken);
        ListExtensionsCommandResult result = await module.ListExtensionsAsync(cancellationToken: TestContext.Current.CancellationToken);

        ExtensionInfo extension = Assert.Single(result.Extensions, candidate => candidate.ExtensionId == installed.ExtensionId);
        Assert.Equal(ExtensionName, extension.Name);
        Assert.Equal("1.2.3", extension.Version);
        Assert.Equal(2UL, extension.ManifestVersion);
        Assert.True(extension.IsActive);
        Assert.False(extension.IsSystem);
        Assert.True(extension.IsTemporarilyInstalled);
        Assert.NotNull(extension.SourceUrl);
        Assert.NotNull(extension.Policy);
        Assert.StartsWith("moz-extension://", extension.Policy.ExtensionUrl, StringComparison.Ordinal);
        Assert.Contains(extension.Policy.BackgroundScripts, script => script.EndsWith("background.js", StringComparison.Ordinal));

        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestCanDebugScriptInFirefox()
    {
        BrowserTestHelper.EnsureBrowserAvailable(TestBrowser.Firefox);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(TestBrowser.Firefox);
        await using Server server = await this.CreateTestServer();
        DebuggingModule? module = null;
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher, unstartedDriver => module = new DebuggingModule(unstartedDriver));
        Assert.NotNull(module);
        string browsingContextId = await this.GetBrowsingContext(driver);
        string scriptUrl = $"http://localhost:{server.Port}/debugged.js";

        Channel<PausedEventArgs> pauses = Channel.CreateUnbounded<PausedEventArgs>();
        Channel<ResumedEventArgs> resumptions = Channel.CreateUnbounded<ResumedEventArgs>();
        await using EventObserver<PausedEventArgs> pausedObserver = module.OnPaused.AddObserver(e => { pauses.Writer.TryWrite(e); });
        await using EventObserver<ResumedEventArgs> resumedObserver = module.OnResumed.AddObserver(e => { resumptions.Writer.TryWrite(e); });
        await driver.Session.SubscribeAsync(new SubscribeCommandParameters([module.OnPaused.EventName, module.OnResumed.EventName]), cancellationToken: TestContext.Current.CancellationToken);

        SetDebuggerEnabledCommandParameters enableParams = new() { IsDebuggerEnabled = true };
        enableParams.BrowsingContextIds.Add(browsingContextId);
        await module.SetDebuggerEnabledAsync(enableParams, cancellationToken: TestContext.Current.CancellationToken);
        await this.NavigateAsync(driver, browsingContextId, $"http://localhost:{server.Port}/debugged.html");

        ListScriptsCommandResult scripts = await module.ListScriptsAsync(new ListScriptsCommandParameters(browsingContextId), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains(scriptUrl, scripts.ScriptUrls);
        GetScriptSourceCommandResult source = await module.GetScriptSourceAsync(new GetScriptSourceCommandParameters(browsingContextId, scriptUrl), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("function work(count)", source.Source, StringComparison.Ordinal);

        SetBreakpointCommandResult breakpoint = await module.SetBreakpointAsync(new SetBreakpointCommandParameters(6, scriptUrl), cancellationToken: TestContext.Current.CancellationToken);
        Task<EvaluateResult> evaluation = driver.Script.EvaluateAsync(new EvaluateCommandParameters("work(21)", new ContextTarget(browsingContextId), false), IntegrationTestTimeout, TestContext.Current.CancellationToken);

        PausedEventArgs paused = await ReadAsync(pauses);
        Assert.Equal(browsingContextId, paused.BrowsingContextId);
        Assert.Equal(scriptUrl, paused.Url);
        Assert.Equal(6UL, paused.LineNumber);
        CallFrame frame = paused.CallFrames[0];
        Assert.Equal("work", frame.FunctionName);
        Assert.Equal(6UL, frame.Location.LineNumber);
        Assert.Equal(21, FindVariable(frame, "count").Value?.As<NumberRemoteValue>().Value);
        Assert.Equal(ScopeVariableUnavailableReason.Uninitialized, FindVariable(frame, "result").UnavailableReason);

        await module.StepIntoAsync(new StepIntoCommandParameters(browsingContextId), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("inner", (await ReadAsync(pauses)).CallFrames[0].FunctionName);
        await module.StepOutAsync(new StepOutCommandParameters(browsingContextId), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("work", (await ReadAsync(pauses)).CallFrames[0].FunctionName);
        await module.StepOverAsync(new StepOverCommandParameters(browsingContextId), cancellationToken: TestContext.Current.CancellationToken);
        PausedEventArgs afterStep = await ReadAsync(pauses);
        Assert.Equal("work", afterStep.CallFrames[0].FunctionName);
        Assert.Equal(42, FindVariable(afterStep.CallFrames[0], "result").Value?.As<NumberRemoteValue>().Value);

        await module.RemoveBreakpointAsync(new RemoveBreakpointCommandParameters(breakpoint.BreakpointId), cancellationToken: TestContext.Current.CancellationToken);
        await module.ResumeAsync(new ResumeCommandParameters(browsingContextId), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(browsingContextId, (await ReadAsync(resumptions)).BrowsingContextId);
        Assert.Equal(43, Assert.IsType<EvaluateResultSuccess>(await evaluation).Result.As<NumberRemoteValue>().Value);

        // With the breakpoint removed the script runs to its end, and with the setting cleared the commands are refused.
        EvaluateResult secondEvaluation = await driver.Script.EvaluateAsync(new EvaluateCommandParameters("work(1)", new ContextTarget(browsingContextId), false), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(3, Assert.IsType<EvaluateResultSuccess>(secondEvaluation).Result.As<NumberRemoteValue>().Value);
        SetDebuggerEnabledCommandParameters resetParams = SetDebuggerEnabledCommandParameters.ResetDebuggerEnabled;
        resetParams.BrowsingContextIds.Add(browsingContextId);
        await module.SetDebuggerEnabledAsync(resetParams, cancellationToken: TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<WebDriverBiDiCommandException>(() => module.ListScriptsAsync(new ListScriptsCommandParameters(browsingContextId), cancellationToken: TestContext.Current.CancellationToken));

        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);

        static async Task<T> ReadAsync<T>(Channel<T> channel) => await channel.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(IntegrationTestTimeout, TestContext.Current.CancellationToken);

        static ScopeVariable FindVariable(CallFrame callFrame, string name) => callFrame.ScopeChain.First(scope => scope.Variables.ContainsKey(name)).Variables[name];
    }

    [Fact]
    public async Task TestCanRecordProfileInFirefox()
    {
        BrowserTestHelper.EnsureBrowserAvailable(TestBrowser.Firefox);

        string downloadsDirectory = Directory.CreateTempSubdirectory("webdriverbidi-profile-").FullName;
        try
        {
            FirefoxLaunchOptions options = new();
            options.Preferences["browser.download.folderList"] = 2;
            options.Preferences["browser.download.dir"] = downloadsDirectory;
            await using BrowserLauncher launcher = await this.CreateBrowserLauncher(TestBrowser.Firefox, firefoxOptions: options);
            ProfilerModule? module = null;
            await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher, unstartedDriver => module = new ProfilerModule(unstartedDriver));
            Assert.NotNull(module);
            string browsingContextId = await this.GetBrowsingContext(driver);

            Assert.False((await module.IsActiveAsync(cancellationToken: TestContext.Current.CancellationToken)).IsActive);
            await module.StartAsync(new StartPresetCommandParameters("web-developer"), cancellationToken: TestContext.Current.CancellationToken);
            Assert.True((await module.IsActiveAsync(cancellationToken: TestContext.Current.CancellationToken)).IsActive);
            StopCommandResult discarded = await module.StopAsync(new StopCommandParameters() { DiscardRecording = true }, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Null(discarded.ProfilePath);
            Assert.False((await module.IsActiveAsync(cancellationToken: TestContext.Current.CancellationToken)).IsActive);

            StartOptionsCommandParameters startParams = new(1000000, 0.5) { ActiveContextId = browsingContextId };
            startParams.Features.Add("js");
            startParams.Threads.Add("GeckoMain");
            await module.StartAsync(startParams, cancellationToken: TestContext.Current.CancellationToken);
            StopCommandResult saved = await module.StopAsync(timeoutOverride: IntegrationTestTimeout, cancellationToken: TestContext.Current.CancellationToken);
            Assert.NotNull(saved.ProfilePath);
            Assert.Equal(Path.GetFileName(downloadsDirectory), Path.GetFileName(Path.GetDirectoryName(saved.ProfilePath)));
            Assert.True(new FileInfo(saved.ProfilePath).Length > 0);

            await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
        }
        finally
        {
            Directory.Delete(downloadsDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task TestBrowsingContextInfoCarriesFirefoxFields()
    {
        BrowserTestHelper.EnsureBrowserAvailable(TestBrowser.Firefox);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(TestBrowser.Firefox, allowFirefoxSystemAccess: true);
        await using BiDiDriver driver = await this.StartBiDiDriverSession(launcher);

        GetTreeCommandParameters treeParams = new() { Scope = BrowsingContextScope.Chrome };
        GetTreeCommandResult tree = await driver.BrowsingContext.GetTreeAsync(treeParams, cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotEmpty(tree.ContextTree);
        Assert.All(tree.ContextTree, info => Assert.Equal(BrowsingContextScope.Chrome, info.Scope));

        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task TestFirefoxReportsItsCapabilities()
    {
        BrowserTestHelper.EnsureBrowserAvailable(TestBrowser.Firefox);

        await using BrowserLauncher launcher = await this.CreateBrowserLauncher(TestBrowser.Firefox);
        this.browserLauncher = launcher;
        await using BiDiDriver driver = new(IntegrationTestTimeout, launcher.CreateTransport());
        await driver.StartAsync(launcher.ConnectionString, TestContext.Current.CancellationToken);

        // The launcher starts Firefox itself, so the session, and its capabilities, come from this command.
        Assert.False(launcher.IsBiDiSessionInitialized);
        NewCommandResult session = await driver.Session.NewSessionAsync(new NewCommandParameters(), cancellationToken: TestContext.Current.CancellationToken);

        CapabilitiesResult capabilities = session.Capabilities;
        Assert.False(string.IsNullOrEmpty(capabilities.BuildId));
        Assert.True(capabilities.IsHeadless);
        Assert.False(string.IsNullOrEmpty(capabilities.PlatformVersion));
        Assert.True(capabilities.ProcessId > 0);
        Assert.False(string.IsNullOrEmpty(capabilities.ProfilePath));
        Assert.True(capabilities.ShutdownTimeout > TimeSpan.Zero);

        await driver.Browser.CloseAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    private static string CreateExtensionArchive(string name)
    {
        using MemoryStream stream = new();
        using (ZipArchive archive = new(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            AddEntry(archive, "manifest.json", $$$$"""{"manifest_version":2,"name":"{{{{name}}}}","version":"1.2.3","background":{"scripts":["background.js"]},"browser_specific_settings":{"gecko":{"id":"integration-test@webdriverbidi.net"}}}""");
            AddEntry(archive, "background.js", string.Empty);
        }

        return Convert.ToBase64String(stream.ToArray());
    }

    private static void AddEntry(ZipArchive archive, string entryName, string content)
    {
        using Stream entryStream = archive.CreateEntry(entryName).Open();
        entryStream.Write(Encoding.UTF8.GetBytes(content));
    }

    private async Task NavigateAsync(BiDiDriver driver, string browsingContextId, string url)
    {
        NavigateCommandParameters navigateParams = new(browsingContextId, url)
        {
            Wait = ReadinessState.Complete
        };
        await driver.BrowsingContext.NavigateAsync(navigateParams, cancellationToken: TestContext.Current.CancellationToken);
    }

    private async Task<string?> GetUserAgentAsync(BiDiDriver driver, string browsingContextId)
    {
        EvaluateCommandParameters userAgentParams = new("navigator.userAgent", new ContextTarget(browsingContextId), true);
        EvaluateResult result = await driver.Script.EvaluateAsync(userAgentParams, cancellationToken: TestContext.Current.CancellationToken);
        return Assert.IsType<EvaluateResultSuccess>(result).Result.As<StringRemoteValue>().Value;
    }

    private async Task<string> GetBrowsingContext(BiDiDriver driver)
    {
        GetTreeCommandResult tree;
        try
        {
            tree = await driver.BrowsingContext.GetTreeAsync(cancellationToken: TestContext.Current.CancellationToken);
        }
        catch (WebDriverBiDiTimeoutException ex)
        {
            // This command has timed out intermittently in CI with nothing but the timeout to go on, which
            // cannot distinguish a browser that crashed or hung from a response that arrived late or was
            // lost. A follow-up command shows whether the browser still answers, and the driver log shows
            // whether the command was sent and whether any response to it arrived, and when.
            string statusProbe;
            try
            {
                await driver.Session.StatusAsync(timeoutOverride: IntegrationTestTimeout, cancellationToken: TestContext.Current.CancellationToken);
                statusProbe = "responded";
            }
            catch (Exception probeException)
            {
                statusProbe = $"{probeException.GetType().Name}: {probeException.Message}";
            }

            string log;
            lock (this.driverLog)
            {
                log = this.driverLog.Count == 0 ? "(none)" : string.Join(" | ", this.driverLog);
            }

            Assert.Fail($"{ex.Message}. Browser process running: {this.browserLauncher?.IsRunning}. Subsequent session.status: {statusProbe}. Driver log: {log}");
            throw;
        }

        return tree.ContextTree[0].BrowsingContextId;
    }

    private async Task<BiDiDriver> StartBiDiDriverSession(BrowserLauncher launcher, Action<BiDiDriver>? configureDriver = null)
    {
        this.browserLauncher = launcher;
        Transport transport = launcher.CreateTransport();
        transport.LogLevel = WebDriverBiDiLogLevel.Debug;
        Stopwatch sessionStopwatch = Stopwatch.StartNew();
        BiDiDriver driver = new(IntegrationTestTimeout, transport);
        driver.OnLogMessage.AddObserver(e =>
        {
            lock (this.driverLog)
            {
                this.driverLog.Add($"+{sessionStopwatch.ElapsedMilliseconds}ms [{e.Level}] {e.Message}");
            }

            return Task.CompletedTask;
        });
        configureDriver?.Invoke(driver);
        await driver.StartAsync(launcher.ConnectionString, TestContext.Current.CancellationToken);

        if (!launcher.IsBiDiSessionInitialized)
        {
            // Using a classic WebDriver browser driver to launch the browser
            // automatically gives you a WebDriver BiDi session. Without the
            // driver executable, you must start your own session.
            await driver.Session.NewSessionAsync(new NewCommandParameters(), cancellationToken: TestContext.Current.CancellationToken);
        }

        return driver;
    }

    private async Task<BrowserLauncher> CreateBrowserLauncher(TestBrowser browser, bool allowFirefoxSystemAccess = false, FirefoxLaunchOptions? firefoxOptions = null)
    {
        BrowserLauncher launcher = BrowserTestHelper.GetBrowserLauncher(browser, allowFirefoxSystemAccess, firefoxOptions);
        launcher.IsBrowserHeadless = true;
        launcher.InitializationTimeout = IntegrationTestTimeout;
        await launcher.StartAsync();
        await launcher.LaunchBrowserAsync();
        return launcher;
    }

    private async Task<Server> CreateTestServer()
    {
        string indexPage = """
            <h1>Welcome to the WebDriverBiDi.NET project</h1>
            <p>You can browse using localhost.</p>
            <div>
              <a href="/details.html">Click here to go to the details page</a>
            </div>
            """;

        string formInputPage = """
            <h1>Form input demo</h1>
                <form action="./processForm" method="POST" enctype="text/plain">
                <div class="form-example">
                    <label for="dataToSend">Enter data to send: </label>
                    <input type="text" name="dataToSend" id="dataToSend" required />
                </div>
                <div class="form-example">
                    <input type="submit" value="Send!" />
                </div>
                </form>
            """;

        string detailsPage = """
            <h1>Details Page</h1>
            <div id="details">This is the details page.</div>
            """;

        string debuggedScript = """
            function inner(value) {
              return value * 2;
            }

            function work(count) {
              let result = inner(count);
              return result + 1;
            }
            """;

        Server server = new();
        server.RegisterHandler("/index.html", new WebResourceRequestHandler(WebContent.AsHtmlDocument(indexPage, "<title>WebDriverBiDi.NET Testing</title>")));
        server.RegisterHandler("/details.html", new WebResourceRequestHandler(WebContent.AsHtmlDocument(detailsPage, "<title>Details - WebDriverBiDi.NET Testing</title>")));
        server.RegisterHandler("/formInput.html", new WebResourceRequestHandler(WebContent.AsHtmlDocument(formInputPage, "<title>Form Input - WebDriverBiDi.NET Testing</title>")));
        server.RegisterHandler("/debugged.html", new WebResourceRequestHandler(WebContent.AsHtmlDocument("<h1>Debugged Page</h1>", "<script src=\"/debugged.js\"></script>")));
        server.RegisterHandler("/debugged.js", new WebResourceRequestHandler(debuggedScript) { MimeType = "text/javascript" });
        server.RegisterHandler("/processForm", HttpRequestMethod.Post, new FormSubmitRequestHandler());
        await server.StartAsync();
        return server;
    }

    private class FormSubmitRequestHandler : WebResourceRequestHandler
    {
        private static readonly string requestSubmitTemplate = """
            <h1>Data sent!</h1>
            <div>
              Data submitted via the form: <span>{0}</span>
            </div>
            """;

        /// <summary>
        /// Initializes a new instance of the <see cref="FormSubmitRequestHandler"/> class.
        /// </summary>
        public FormSubmitRequestHandler()
            : base(WebContent.AsHtmlDocument(requestSubmitTemplate))
        {
        }

        /// <summary>
        /// Processes an HTTP request.
        /// </summary>
        /// <param name="request">The HTTP request to handle.</param>
        /// <param name="additionalData">Additional data passed into the method for handling requests.</param>
        /// <returns>The response to the HTTP request.</returns>
        protected override Task<HttpResponse> ProcessRequestAsync(HttpRequest request)
        {
            Dictionary<string, string> formData = this.ParseRequestBody(request.Body);
            HttpResponse response = base.CreateHttpResponse(request.Id, HttpStatusCode.OK);
            response.TextBodyContent = string.Format(response.TextBodyContent, formData["dataToSend"]);
            response.Headers["Content-Length"][0] = response.BodyContentBytes.Length.ToString();
            return Task.FromResult<HttpResponse>(response);
        }

        private Dictionary<string, string> ParseRequestBody(string requestBody)
        {
            Dictionary<string, string> formData = [];
            string[] lines = requestBody.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            foreach (string line in lines)
            {
                string[] entry = line.Split('=', 2);
                formData[entry[0]] = entry[1];
            }

            return formData;
        }
    }
}
