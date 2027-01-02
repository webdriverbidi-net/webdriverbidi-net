namespace WebDriverBiDi;

using System.Collections.Concurrent;
using System.Diagnostics.Tracing;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;
using WebDriverBiDi.Bluetooth;
using WebDriverBiDi.Browser;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.DigitalCredentials;
using WebDriverBiDi.Emulation;
using WebDriverBiDi.Input;
using WebDriverBiDi.Log;
using WebDriverBiDi.Network;
using WebDriverBiDi.Permissions;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;
using WebDriverBiDi.Speculation;
using WebDriverBiDi.Storage;
using WebDriverBiDi.TestUtilities;
using WebDriverBiDi.UserAgentClientHints;
using WebDriverBiDi.WebExtension;

/// <summary>
/// Tests of registering modules, events, event prefixes and type information.
/// </summary>
public partial class BiDiDriverTests
{
    [Fact]
    public async Task TestRegisteringDuplicateEventThrows()
    {
        string eventName = "module.event";
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.RegisterEvent<TestEventArgs>(eventName, (e) => Task.CompletedTask);
        ArgumentException exception = Assert.ThrowsAny<ArgumentException>(() => driver.RegisterEvent<TestEventArgs>(eventName, (e) => Task.CompletedTask));
        Assert.StartsWith("An event named 'module.event' has already been registered.", exception.Message);
    }

    [Fact]
    public async Task TestRegisteringEventAfterStartingDriverThrows()
    {
        string eventName = "module.event";
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        Assert.ThrowsAny<InvalidOperationException>(() => driver.RegisterEvent<TestEventArgs>(eventName, (e) => Task.CompletedTask));
    }

    [Fact]
    public async Task TestModuleAvailability()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        try
        {

            Assert.IsType<BluetoothModule>(driver.Bluetooth);
            Assert.IsType<BrowserModule>(driver.Browser);
            Assert.IsType<BrowsingContextModule>(driver.BrowsingContext);
            Assert.IsType<DigitalCredentialsModule>(driver.DigitalCredentials);
            Assert.IsType<EmulationModule>(driver.Emulation);
            Assert.IsType<InputModule>(driver.Input);
            Assert.IsType<LogModule>(driver.Log);
            Assert.IsType<NetworkModule>(driver.Network);
            Assert.IsType<PermissionsModule>(driver.Permissions);
            Assert.IsType<ScriptModule>(driver.Script);
            Assert.IsType<SessionModule>(driver.Session);
            Assert.IsType<SpeculationModule>(driver.Speculation);
            Assert.IsType<StorageModule>(driver.Storage);
            Assert.IsType<UserAgentClientHintsModule>(driver.UserAgentClientHints);
            Assert.IsType<WebExtensionModule>(driver.WebExtension);
        }
        finally
        {
            await driver.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task TestCanRegisterModule()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.RegisterModule(new TestProtocolModule(driver));
        Assert.IsType<TestProtocolModule>(driver.GetModule<TestProtocolModule>("protocol"));
    }

    [Fact]
    public async Task TestRegisteringModuleWithDuplicateNameThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.RegisterModule(new TestProtocolModule(driver, 0, false));
        Assert.StartsWith("A module with the name 'protocol' has already been registered", Assert.ThrowsAny<ArgumentException>(() => driver.RegisterModule(new TestProtocolModule(driver))).Message);
    }

    [Fact]
    public async Task TestRegisteringModuleAfterStartingDriverThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        Assert.ThrowsAny<InvalidOperationException>(() => driver.RegisterModule(new TestProtocolModule(driver, 0, false)));
    }

    [Fact]
    public async Task TestGettingInvalidModuleNameThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.Contains("Module 'protocol' is not registered with this driver", Assert.ThrowsAny<ArgumentException>(() => driver.GetModule<TestProtocolModule>("protocol")).Message);
    }

    [Fact]
    public async Task TestGettingInvalidModuleTypeThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.RegisterModule(new TestProtocolModule(driver));
        Assert.Equal("Module 'protocol' is registered with this driver, but the module object is not of type WebDriverBiDi.Session.SessionModule", Assert.ThrowsAny<InvalidCastException>(() => driver.GetModule<SessionModule>("protocol")).Message);
    }

    [Fact]
    public async Task TestRegisteringModuleAfterDisposeThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        await driver.DisposeAsync();
        Assert.ThrowsAny<ObjectDisposedException>(() => driver.RegisterModule(new TestProtocolModule(driver)));
    }

    [Fact]
    public async Task TestGettingModuleAfterDisposeThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        TestProtocolModule module = new(driver);
        driver.RegisterModule(module);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        await driver.DisposeAsync();
        Assert.ThrowsAny<ObjectDisposedException>(() => driver.GetModule<TestProtocolModule>(module.ModuleName));
    }

    [Fact]
    public async Task TestRegisteringEventAfterDisposeThrows()
    {
        Func<EventInfo<TestEventArgs>, Task> eventInvoker = (eventData) => Task.CompletedTask;
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        await driver.DisposeAsync();
        Assert.ThrowsAny<ObjectDisposedException>(() => driver.RegisterEvent("protocol.event", eventInvoker));
    }

    [Fact]
    public async Task TestRegistrationOverridesAreNotCalledWhileBuiltInModulesAreRegistered()
    {
        // The overrides record into fields the derived constructor assigns. The driver's constructor
        // registers the built-in modules and their events. Had it done so through the virtual
        // RegisterModule and RegisterEvent, each override would run from the base constructor, before
        // those fields were assigned, and construction would fail with a NullReferenceException.
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using RegistrationRecordingDriver driver = new(transport);

        Assert.Empty(driver.RegisteredModuleNames);
        Assert.Empty(driver.RegisteredEventNames);

        // Bypassing the overrides must not bypass the registrations themselves.
        Assert.Same(driver.Session, driver.GetModule<SessionModule>(SessionModule.SessionModuleName));
        Assert.Same(driver.Log, driver.GetModule<LogModule>(LogModule.LogModuleName));
    }

    [Fact]
    public async Task TestRegistrationOverridesAreCalledForRegistrationsAfterConstruction()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using RegistrationRecordingDriver driver = new(transport);

        // The custom module registers its event from its own constructor, through the driver it was
        // given, and is then registered with the driver. Both go through the public virtual members.
        driver.RegisterModule(new TestProtocolModule(driver));

        Assert.Equal("protocol", Assert.Single(driver.RegisteredModuleNames));
        Assert.Equal("protocol.event", Assert.Single(driver.RegisteredEventNames));
    }

    [Fact]
    public async Task TestBuiltInModuleExecutorForwardsToDriver()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);

        // Module.Driver is protected and the built-in modules are sealed, so reflection is the only way
        // a test can reach the executor the driver constructed them with.
        PropertyInfo? moduleDriverProperty = typeof(Module).GetProperty("Driver", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(moduleDriverProperty);
        IBiDiModuleHost executor = (IBiDiModuleHost)moduleDriverProperty.GetValue(driver.Session)!;

        Assert.NotSame(driver, executor);

        // Observer faults in the built-in modules' events must reach the driver's pipeline. A delegate
        // bound to the same method on the same target compares equal.
        IEventObserverErrorReporter reporter = Assert.IsAssignableFrom<IEventObserverErrorReporter>(executor);
        Assert.Equal(((IEventObserverErrorReporter)driver).EventObserverErrorReporter, reporter.EventObserverErrorReporter);

        // Before start, the driver rejects a command, which is enough to show that each overload reached it.
        await Assert.ThrowsAnyAsync<WebDriverBiDiConnectionException>(async () => await executor.ExecuteCommandAsync(new TestCommandParameters("module.command"), cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAnyAsync<WebDriverBiDiConnectionException>(async () => await executor.ExecuteCommandAsync<TestCommandResult>((CommandParameters)new TestCommandParameters("module.command"), cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestRegisterTypeInfoResolverBeforeStarting()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        driver.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver());
    }

    [Fact]
    public async Task TestRegisterTypeInfoResolverAfterStartingThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        InvalidOperationException exception = Assert.ThrowsAny<InvalidOperationException>(() => driver.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver()));
        Assert.Contains("Cannot register a type info resolver after the transport has started connecting", exception.Message);
    }

    [Fact]
    public async Task TestRegisterTypeInfoResolverAfterDisposeThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        await driver.DisposeAsync();
        Assert.ThrowsAny<ObjectDisposedException>(() => driver.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver()));
    }

    [Fact]
    public async Task TestEveryBuiltInModuleIsRegisteredAndIsNotReportedAsCustom()
    {
        using TestEventListener listener = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(new TestWebSocketConnection()));

        List<Module> modules = [];
        foreach (PropertyInfo property in typeof(BiDiDriver).GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (typeof(Module).IsAssignableFrom(property.PropertyType))
            {
                modules.Add(Assert.IsAssignableFrom<Module>(property.GetValue(driver)));
            }
        }

        Assert.Equal(typeof(BiDiDriver).Assembly.GetExportedTypes().Count(type => type.IsSubclassOf(typeof(Module))), modules.Count);
        Assert.All(modules, module => Assert.Same(module, driver.GetModule<Module>(module.ModuleName)));
        Assert.DoesNotContain(listener.Events, e => e.EventName is "CustomModuleRegistered" or "CustomEventRegistered");
    }

    [Fact]
    public async Task TestCustomRegistrationsAreReportedToTheEventSource()
    {
        using TestEventListener listener = new();
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));

        TestProtocolModule module = new(driver);
        driver.RegisterModule(module);
        driver.RegisterEvent<TestEventArgs>("custom.event", info => Task.CompletedTask);

        EventWrittenEventArgs moduleEvent = Assert.Single(listener.Events, e => e.EventName == "CustomModuleRegistered");
        Assert.Equal(connection.Id, moduleEvent.Payload?[0]);
        Assert.Equal(module.ModuleName, moduleEvent.Payload?[2]);
        EventWrittenEventArgs registeredEvent = Assert.Single(listener.Events, e => e.EventName == "CustomEventRegistered" && (string?)e.Payload?[2] == "custom.event");
        Assert.Equal(connection.Id, registeredEvent.Payload?[0]);
        Assert.Equal(typeof(TestEventArgs).ToString(), registeredEvent.Payload?[3]);
    }

    [Fact]
    public async Task TestRegisterEventWithNullEventNameThrows()
    {
        Func<EventInfo<TestEventArgs>, Task> eventInvoker = (eventData) => Task.CompletedTask;
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.ThrowsAny<ArgumentException>(() => driver.RegisterEvent(null!, eventInvoker));
    }

    [Fact]
    public async Task TestRegisterEventWithEmptyEventNameThrows()
    {
        Func<EventInfo<TestEventArgs>, Task> eventInvoker = (eventData) => Task.CompletedTask;
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.ThrowsAny<ArgumentException>(() => driver.RegisterEvent(string.Empty, eventInvoker));
    }

    [Fact]
    public async Task TestRegisterEventWithNullEventInvokerThrows()
    {
        Func<EventInfo<TestEventArgs>, Task> eventInvoker = null!;
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.ThrowsAny<ArgumentNullException>(() => driver.RegisterEvent("protocol.event", eventInvoker!));
    }

    [Fact]
    public async Task TestRegisterModuleWithNullModuleThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.ThrowsAny<ArgumentNullException>(() => driver.RegisterModule(null!));
    }

    [Fact]
    public async Task TestGetModuleWithNullModuleNameThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.ThrowsAny<ArgumentException>(() => driver.GetModule<TestProtocolModule>(null!));
    }

    [Fact]
    public async Task TestGetModuleWithEmptyModuleNameThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.ThrowsAny<ArgumentException>(() => driver.GetModule<TestProtocolModule>(string.Empty));
    }

    [Fact]
    public async Task TestRegisterTypeInfoResolverWithNullResolverThrows()
    {
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);
        Assert.ThrowsAny<ArgumentNullException>(() => driver.RegisterTypeInfoResolver(null!));
    }

    [Fact]
    public async Task TestRegisteringModuleWhileStartIsInProgressThrows()
    {
        // ConnectAsync publishes the transport's Connecting state before it opens the connection.
        // The connection's StartBarrier holds that open so that the registration attempt happens
        // while the driver is still starting (IsStarted is false, because the transport has not
        // yet finished connecting).
        TaskCompletionSource startBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            StartBarrier = startBarrier,
        };
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);

        Task startTask = driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        Assert.False(driver.IsStarted);
        InvalidOperationException exception = Assert.ThrowsAny<InvalidOperationException>(() => driver.RegisterModule(new TestProtocolModule(driver, 0, false)));
        Assert.Equal("Cannot register a module after the driver has started", exception.Message);

        startBarrier.SetResult();
        await startTask;
        Assert.True(driver.IsStarted);
    }

    [Fact]
    public async Task TestRegisteringEventWhileStartIsInProgressThrows()
    {
        TaskCompletionSource startBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            StartBarrier = startBarrier,
        };
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);

        Task startTask = driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        Assert.False(driver.IsStarted);
        InvalidOperationException exception = Assert.ThrowsAny<InvalidOperationException>(() => driver.RegisterEvent<TestEventArgs>("module.event", (e) => Task.CompletedTask));
        Assert.Equal("Cannot register an event after the driver has started", exception.Message);

        startBarrier.SetResult();
        await startTask;
        Assert.True(driver.IsStarted);
    }

    [Fact]
    [Trait("Rule", "T-5")]
    public async Task TestModuleIsRefusedWhenTheDriverStartsWhileItsNameIsRead()
    {
        // The module's name is its author's code, so it is read before the transport's lock is taken. Were it read
        // under that lock, the start below could not complete.
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(new TestWebSocketConnection()));
        bool isStarted = false;
        RegistrationHookModule module = new(driver, "hookedModule", () =>
        {
            if (!isStarted)
            {
                isStarted = true;
                Task.Run(() => driver.StartAsync("ws://localhost:5555", cancellationToken), cancellationToken).WaitAsync(TestTimeouts.SafetyBound, cancellationToken).GetAwaiter().GetResult();
            }
        });

        Assert.Throws<InvalidOperationException>(() => driver.RegisterModule(module));

        Assert.True(driver.IsStarted);
    }

    [Fact]
    public async Task TestRegistrationIsAllowedAgainAfterFailedStart()
    {
        // With BypassStart disabled, the real WebSocketConnection.StartAsync rejects a
        // non-WebSocket scheme, so ConnectAsync throws and the driver must re-open
        // registration rather than leaving the instance permanently locked.
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
        };
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => driver.StartAsync("http://localhost:5555", TestContext.Current.CancellationToken));
        Assert.False(driver.IsStarted);

        driver.RegisterModule(new TestProtocolModule(driver, 0, false));
        driver.RegisterEvent<TestEventArgs>("module.event", (e) => Task.CompletedTask);
        Assert.IsType<TestProtocolModule>(driver.GetModule<TestProtocolModule>("protocol"));
    }

    [Fact]
    [Trait("Rule", "T-5")]
    public async Task TestRegistrationIsRefusedOnceTheDriverHasStarted()
    {
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(new TestWebSocketConnection()));
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        AssertRegistrationIsRefused();

        await driver.StopAsync(TestContext.Current.CancellationToken);
        Assert.False(driver.IsStarted);
        AssertRegistrationIsRefused();

        void AssertRegistrationIsRefused()
        {
            Assert.Throws<InvalidOperationException>(() => driver.RegisterModule(new TestProtocolModule(driver, 0, false)));
            Assert.Throws<InvalidOperationException>(() => driver.RegisterEvent<TestEventArgs>("module.event", _ => Task.CompletedTask));
            Assert.Throws<InvalidOperationException>(() => driver.RegisterEventPrefix<TestEventArgs>("module.", _ => Task.CompletedTask));
            Assert.Throws<InvalidOperationException>(() => driver.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver()));
        }
    }

    [Fact]
    public async Task TestRegistrationIsRejectedWhenTransportWasConnectedExternally()
    {
        // The transport was connected directly, not through the driver's StartAsync. Registration is
        // gated on the transport's State rather than on anything the driver records, so it must still be
        // refused.
        TestWebSocketConnection connection = new();
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);

        await transport.ConnectAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        Assert.True(driver.IsStarted);

        Assert.ThrowsAny<InvalidOperationException>(() => driver.RegisterModule(new TestProtocolModule(driver, 0, false)));
        Assert.ThrowsAny<InvalidOperationException>(() => driver.RegisterEvent<TestEventArgs>("module.event", (e) => Task.CompletedTask));
    }

    [Fact]
    public async Task TestConcurrentStopDuringInFlightStartDoesNotReopenRegistration()
    {
        // While a StartAsync is in flight, the transport's State is Connecting, and registration is open
        // only while it is Disconnected. A racing StopAsync must not return the transport to Disconnected
        // during that window, which would wrongly re-open module and event registration for the remainder
        // of the start. The start barrier holds the connection's StartAsync open inside ConnectAsync,
        // reproducing that in-flight window deterministically.
        TaskCompletionSource startBarrier = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new()
        {
            StartBarrier = startBarrier,
        };
        Transport transport = new(connection);
        await using BiDiDriver driver = new(TimeSpan.FromMilliseconds(500), transport);

        // ConnectAsync publishes Connecting before its first await, then blocks on the start barrier
        // before the transport is marked Connected.
        Task startTask = driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        // A concurrent stop ends the start, and waits for it rather than treating a transport that is
        // still connecting as one already torn down.
        Task stopTask = driver.StopAsync(TestContext.Current.CancellationToken);
        Assert.False(stopTask.IsCompleted);

        Assert.ThrowsAny<InvalidOperationException>(() => driver.RegisterModule(new TestProtocolModule(driver, 0, false)));
        Assert.ThrowsAny<InvalidOperationException>(() => driver.RegisterEvent<TestEventArgs>("module.event", (e) => Task.CompletedTask));

        startBarrier.TrySetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => startTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        await stopTask.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.False(driver.IsStarted);

        // The channel had opened, so the one session of the driver is over.
        Assert.ThrowsAny<InvalidOperationException>(() => driver.RegisterModule(new TestProtocolModule(driver, 0, false)));
    }

    [Fact]
    public async Task TestEventMatchingPrefixIsRaisedUnderItsFullName()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        List<string> invoked = [];
        List<string> unknownMessages = [];
        TaskCompletionSource<EventReceivedEventArgs> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.RegisterEventPrefix<TestEventArgs>("vendor:module.", info =>
        {
            invoked.Add(info.EventData.ParamName);
            return Task.CompletedTask;
        });
        driver.OnUnknownMessageReceived.AddObserver(e => unknownMessages.Add(e.Message));
        driver.OnEventReceived.AddObserver(e => received.TrySetResult(e));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync(CreateEvent("vendor:module.Domain.event", "value"));
        EventReceivedEventArgs eventArgs = await received.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        // The registration's own delegate runs before the driver-level observers are notified.
        Assert.Equal("vendor:module.Domain.event", eventArgs.EventName);
        Assert.IsType<TestEventArgs>(eventArgs.EventData);
        Assert.Equal("value", Assert.Single(invoked));
        Assert.Empty(unknownMessages);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TestExactRegistrationTakesPrecedenceOverPrefix(bool registerExactFirst)
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        List<string> invoked = [];
        TaskCompletionSource received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task RecordExact(EventInfo<TestEventArgs> info)
        {
            invoked.Add($"exact {info.EventData.ParamName}");
            return Task.CompletedTask;
        }

        // The payload types differ, so reading the event through the wrong registration would fail.
        Task RecordPrefix(EventInfo<OptionsCapturingPayload> info)
        {
            invoked.Add("prefix");
            received.TrySetResult();
            return Task.CompletedTask;
        }

        if (registerExactFirst)
        {
            driver.RegisterEvent<TestEventArgs>("module.known", RecordExact);
        }

        driver.RegisterEventPrefix<OptionsCapturingPayload>("module.", RecordPrefix);
        if (!registerExactFirst)
        {
            driver.RegisterEvent<TestEventArgs>("module.known", RecordExact);
        }

        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        await connection.RaiseDataReceivedEventAsync(CreateEvent("module.known", "value"));
        await connection.RaiseDataReceivedEventAsync(CreateEvent("module.knownToo", "value"));
        await received.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(["exact value", "prefix"], invoked);
    }

    [Theory]
    [InlineData("module")]
    [InlineData("modules.event")]
    [InlineData("MODULE.event")]
    [InlineData("other.module.event")]
    public async Task TestEventMatchingNoPrefixIsUnknownMessage(string eventName)
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        bool isInvoked = false;
        TaskCompletionSource<string> unknownMessage = new(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.RegisterEventPrefix<TestEventArgs>("module.", info =>
        {
            isInvoked = true;
            return Task.CompletedTask;
        });
        driver.OnUnknownMessageReceived.AddObserver(e => unknownMessage.TrySetResult(e.Message));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        string json = CreateEvent(eventName, "value");
        await connection.RaiseDataReceivedEventAsync(json);

        Assert.Equal(json, await unknownMessage.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        Assert.False(isInvoked);
    }

    [Fact]
    public async Task TestSeparatePrefixesAreDispatchedSeparately()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        List<string> invoked = [];
        TaskCompletionSource received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.RegisterEventPrefix<TestEventArgs>("first.", info =>
        {
            invoked.Add($"first {info.EventData.ParamName}");
            return Task.CompletedTask;
        });
        driver.RegisterEventPrefix<TestEventArgs>("second.", info =>
        {
            invoked.Add($"second {info.EventData.ParamName}");
            received.TrySetResult();
            return Task.CompletedTask;
        });
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync(CreateEvent("first.event", "a"));
        await connection.RaiseDataReceivedEventAsync(CreateEvent("second.event", "b"));
        await received.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal(["first a", "second b"], invoked);
    }

    [Theory]
    [InlineData("module.sub.", "module.sub.")]
    [InlineData("module.sub.", "module.")]
    [InlineData("module.", "module.sub.")]
    public async Task TestOverlappingPrefixThrows(string registered, string overlapping)
    {
        Transport transport = new(new TestWebSocketConnection());
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        driver.RegisterEventPrefix<TestEventArgs>(registered, info => Task.CompletedTask);

        ArgumentException exception = Assert.Throws<ArgumentException>(() => driver.RegisterEventPrefix<TestEventArgs>(overlapping, info => Task.CompletedTask));
        Assert.StartsWith($"The event name prefix '{overlapping}' overlaps the prefix '{registered}', which has already been registered.", exception.Message);
        Assert.Throws<ArgumentException>(() => transport.RegisterEventMessagePrefix<TestEventArgs>(overlapping));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("module")]
    public async Task TestPrefixNotEndingInPeriodThrows(string? eventNamePrefix)
    {
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(new TestWebSocketConnection()));
        ArgumentException exception = Assert.Throws<ArgumentException>(() => driver.RegisterEventPrefix<TestEventArgs>(eventNamePrefix!, info => Task.CompletedTask));
        Assert.Equal("eventNamePrefix", exception.ParamName);
    }

    [Fact]
    public async Task TestNullInvokerThrows()
    {
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(new TestWebSocketConnection()));
        Assert.Throws<ArgumentNullException>(() => driver.RegisterEventPrefix<TestEventArgs>("module.", null!));
    }

    [Fact]
    public async Task TestRegisteringPrefixWhileStartedOrDisposedThrows()
    {
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(new TestWebSocketConnection()));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        Assert.Throws<InvalidOperationException>(() => driver.RegisterEventPrefix<TestEventArgs>("module.", info => Task.CompletedTask));

        await driver.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => driver.RegisterEventPrefix<TestEventArgs>("module.", info => Task.CompletedTask));
    }

    [Fact]
    public async Task TestBuiltInModuleHostForwardsPrefixRegistration()
    {
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(new TestWebSocketConnection()));

        // No built-in module registers a prefix, and Module.Driver is protected, so reflection is the only way in.
        PropertyInfo? hostProperty = typeof(Module).GetProperty("Driver", BindingFlags.Instance | BindingFlags.NonPublic);
        IBiDiModuleHost host = Assert.IsAssignableFrom<IBiDiModuleHost>(hostProperty?.GetValue(driver.Session));
        Assert.NotSame(driver, host);
        host.RegisterEventPrefix<TestEventArgs>("module.", info => Task.CompletedTask);

        Assert.Throws<ArgumentException>(() => driver.RegisterEventPrefix<TestEventArgs>("module.", info => Task.CompletedTask));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestResolverRegisteredAfterAnEventPrefixAppliesToItsEvents(bool registerThroughBuiltInModuleHost)
    {
        JsonSerializerOptions withoutResolver = await GetOptionsOfReceivedEventAsync(_ => { });
        JsonSerializerOptions withResolver = await GetOptionsOfReceivedEventAsync(driver =>
        {
            IBiDiModuleHost host = driver;
            if (registerThroughBuiltInModuleHost)
            {
                // No built-in module registers a resolver, and Module.Driver is protected, so reflection is the only way in.
                PropertyInfo? hostProperty = typeof(Module).GetProperty("Driver", BindingFlags.Instance | BindingFlags.NonPublic);
                host = Assert.IsAssignableFrom<IBiDiModuleHost>(hostProperty?.GetValue(driver.Session));
                Assert.NotSame(driver, host);
            }

            host.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver());
        });

        // Type info bound to the options in effect before the registration would ignore the new resolver.
        Assert.Equal(withoutResolver.TypeInfoResolverChain.Count + 1, withResolver.TypeInfoResolverChain.Count);

        static async Task<JsonSerializerOptions> GetOptionsOfReceivedEventAsync(Action<BiDiDriver> configureDriver)
        {
            TestWebSocketConnection connection = new();
            await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
            TaskCompletionSource<JsonSerializerOptions?> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
            driver.RegisterEventPrefix<OptionsCapturingPayload>("module.", info =>
            {
                received.TrySetResult(info.EventData.Options);
                return Task.CompletedTask;
            });
            configureDriver(driver);

            await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
            await connection.RaiseDataReceivedEventAsync(CreateEvent("module.event", "value"));
            JsonSerializerOptions? options = await received.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
            Assert.NotNull(options);
            return options;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "T-5")]
    public async Task TestEventRejectedByAnOverriddenRegistrationCanBeRegisteredAgain(bool isPrefix)
    {
        TestReportingConnection connection = new();
        await using RegisteringTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        transport.BeforeRegistration = () => throw new InvalidOperationException("Simulated rejection");
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(Register);
        Assert.Equal("Simulated rejection", exception.Message);

        // Left half registered, the event would be reported as registered already.
        transport.BeforeRegistration = null;
        Register();

        void Register() => RegisterWithDriver(driver, isPrefix);
    }

    [Fact]
    public async Task TestRejectedPrefixRegistrationKeepsOtherPrefixes()
    {
        TestWebSocketConnection connection = new();
        RegisteringTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        TaskCompletionSource<string> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.RegisterEventPrefix<TestEventArgs>("first.", info =>
        {
            received.TrySetResult(info.EventData.ParamName);
            return Task.CompletedTask;
        });
        transport.BeforeRegistration = () => throw new InvalidOperationException("rejected");
        Assert.Throws<InvalidOperationException>(() => driver.RegisterEventPrefix<TestEventArgs>("second.", _ => Task.CompletedTask));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync(CreateEvent("first.event", "value"));

        Assert.Equal("value", await received.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Rule", "T-5")]
    public async Task TestEventIsRefusedWhenAnOverriddenRegistrationStartsTheTransport(bool isPrefix)
    {
        // The override runs outside the transport's lock, so it can start the transport; the registration is then late.
        TestReportingConnection connection = new();
        await using RegisteringTransport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        Task? connectTask = null;
        transport.BeforeRegistration = () => connectTask = transport.ConnectAsync(Url, TestContext.Current.CancellationToken);

        Assert.Throws<InvalidOperationException>(() => RegisterWithDriver(driver, isPrefix));

        Assert.NotNull(connectTask);
        await connectTask;
        Assert.Equal(TransportState.Connected, transport.State);
    }

    [Fact]
    public async Task TestRegisteredResolverIsUsedByDriverForCustomCommand()
    {
        string? sentJson = null;
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            sentJson = connection.DataSent;
            await connection.RaiseDataReceivedEventAsync("""{"type":"success","id":1,"goog:channel":"c","result":{"output":"HELLO","goog:extra":"x"}}""");
        });

        Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        driver.RegisterTypeInfoResolver(CustomCommandJsonContext.Default);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        CustomCommandResult result = await driver.ExecuteCommandAsync(new CustomCommandParameters("hello"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("HELLO", result.Output);

        // Root extension data is computed from the consumer type's metadata, so it needs no attribute.
        Assert.Equal("x", result.AdditionalData["goog:extra"]);
        Assert.Equal("c", result.AdditionalResponseProperties["goog:channel"]);
        Assert.NotNull(sentJson);
        JObject sent = JObject.Parse(sentJson);
        Assert.Equal("custom.command", sent["method"]!.Value<string>());
        Assert.Equal("hello", sent["params"]!["input"]!.Value<string>());
    }

    [Fact]
    [Trait("Rule", "T-8")]
    public async Task TestResolverRegisteredAfterFailedStartIsUsedByTheNextStart()
    {
        bool isStartFailing = true;
        TestWebSocketConnection connection = new()
        {
            BypassStart = false,
            ConnectWebSocketOverride = (_, _) => isStartFailing ? Task.FromException(new InvalidOperationException("Simulated connect failure")) : Task.CompletedTask,
        };
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        driver.RegisterTypeInfoResolver(new RecordingResolver());
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken));

        // The failed start already built serializer state, which the library must rebuild rather than modify.
        isStartFailing = false;
        connection.BypassStart = true;
        connection.OnDataSendComplete.AddObserver(async _ => await connection.RaiseDataReceivedEventAsync("""{"type":"success","id":1,"result":{"output":"HELLO"}}"""));
        driver.RegisterTypeInfoResolver(CustomCommandJsonContext.Default);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);
        CustomCommandResult result = await driver.ExecuteCommandAsync(new CustomCommandParameters("hello"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("HELLO", result.Output);
    }

    [Fact]
    public async Task TestLibraryMetadataTakesPrecedenceOverRegisteredResolver()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"contexts":[]}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        RecordingResolver resolver = new();
        driver.RegisterTypeInfoResolver(resolver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await driver.BrowsingContext.GetTreeAsync(cancellationToken: TestContext.Current.CancellationToken);

        // A source-generated context of another assembly cannot fully describe a library type, so it must not be asked.
        Assert.DoesNotContain(typeof(BrowsingContext.GetTreeCommandResult), resolver.RequestedTypes);
    }

    [Fact]
    public async Task TestResolverRegisteredThroughBuiltInModuleHostIsRegisteredOnce()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"output":"HELLO"}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));

        // No built-in module registers a resolver, and Module.Driver is protected, so reflection is the only way in.
        PropertyInfo? hostProperty = typeof(WebDriverBiDi.Module).GetProperty("Driver", BindingFlags.Instance | BindingFlags.NonPublic);
        IBiDiModuleHost host = Assert.IsAssignableFrom<IBiDiModuleHost>(hostProperty?.GetValue(driver.Session));
        Assert.NotSame(driver, host);
        host.RegisterTypeInfoResolver(CustomCommandJsonContext.Default);
        driver.RegisterTypeInfoResolver(CustomCommandJsonContext.Default);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        CustomCommandResult result = await driver.ExecuteCommandAsync(new CustomCommandParameters("hello"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("HELLO", result.Output);
    }

    private static string CreateEvent(string eventName, string paramValue)
    {
        return $$$"""{"type":"event","method":"{{{eventName}}}","params":{"paramName":"{{{paramValue}}}"}}""";
    }

    private static void RegisterWithDriver(BiDiDriver driver, bool isPrefix)
    {
        if (isPrefix)
        {
            driver.RegisterEventPrefix<TestEventArgs>("module.", _ => Task.CompletedTask);
        }
        else
        {
            driver.RegisterEvent<TestEventArgs>("module.event", _ => Task.CompletedTask);
        }
    }

    private sealed class RegistrationRecordingDriver : BiDiDriver
    {
        private readonly List<string> registeredModuleNames;
        private readonly List<string> registeredEventNames;

        public RegistrationRecordingDriver(Transport transport)
            : base(TimeSpan.FromMilliseconds(500), transport)
        {
            // Assigned in the constructor body rather than by field initializers: initializers run before
            // the base constructor, and would hide a call into an override from that constructor.
            this.registeredModuleNames = [];
            this.registeredEventNames = [];
        }

        public IReadOnlyList<string> RegisteredModuleNames => this.registeredModuleNames;

        public IReadOnlyList<string> RegisteredEventNames => this.registeredEventNames;

        public override void RegisterModule(Module module)
        {
            this.registeredModuleNames.Add(module.ModuleName);
            base.RegisterModule(module);
        }

        public override void RegisterEvent<T>(string eventName, Func<EventInfo<T>, Task> eventInvoker)
        {
            this.registeredEventNames.Add(eventName);
            base.RegisterEvent(eventName, eventInvoker);
        }
    }

    [JsonConverter(typeof(OptionsCapturingConverter))]
    private sealed class OptionsCapturingPayload
    {
        public JsonSerializerOptions? Options { get; init; }
    }

    private sealed class OptionsCapturingConverter : JsonConverter<OptionsCapturingPayload>
    {
        public override OptionsCapturingPayload Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            reader.Skip();
            return new OptionsCapturingPayload { Options = options };
        }

        public override void Write(Utf8JsonWriter writer, OptionsCapturingPayload value, JsonSerializerOptions options) => throw new NotImplementedException();
    }

    private sealed class RecordingResolver : IJsonTypeInfoResolver
    {
        public ConcurrentQueue<Type> RequestedTypes { get; } = [];

        public JsonTypeInfo? GetTypeInfo(Type type, JsonSerializerOptions options)
        {
            this.RequestedTypes.Enqueue(type);
            return null;
        }
    }
}
