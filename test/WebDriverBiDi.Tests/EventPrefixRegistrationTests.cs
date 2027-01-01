namespace WebDriverBiDi;

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using TestUtilities;
using WebDriverBiDi.Protocol;

public class EventPrefixRegistrationTests
{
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

    [Fact]
    public async Task TestModuleRaisesEventsMatchingPrefixThroughOneObservableEvent()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        PrefixModule module = new(driver);
        TaskCompletionSource<TestEventArgs> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        module.OnAnyEvent.AddObserver(e => received.TrySetResult(e));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync(CreateEvent("vendor:module.Domain.event", "value"));
        TestEventArgs eventArgs = await received.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);

        Assert.Equal("value", eventArgs.ParamName);
    }

    [Fact]
    public async Task TestFailureOfHandlerOfEventMatchingPrefixIsReported()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        PrefixModule module = new(driver);
        TaskCompletionSource<EventObserverErrorInfo> reported = new(TaskCreationOptions.RunContinuationsAsynchronously);
        driver.OnEventHandlerErrorOccurred.AddObserver(e => reported.TrySetResult(e.ErrorInfo));
        InvalidOperationException failure = new("handler failure");
        module.OnAnyEvent.AddObserver(e => Task.FromException(failure), ObservableEventHandlerOptions.RunHandlerAsynchronously);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync(CreateEvent("vendor:module.Domain.event", "value"));

        EventObserverErrorInfo errorInfo = await reported.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Assert.Same(failure, errorInfo.Exception);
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

    private static string CreateEvent(string eventName, string paramValue)
    {
        return $$$"""{"type":"event","method":"{{{eventName}}}","params":{"paramName":"{{{paramValue}}}"}}""";
    }

    private sealed class PrefixModule : Module
    {
        private readonly ObservableEventSource<TestEventArgs> anyEventSource = new("vendor:module");

        public PrefixModule(IBiDiModuleHost driver)
            : base(driver)
        {
            this.RegisterObservableEventPrefix("vendor:module.", this.anyEventSource);
        }

        public ObservableEvent<TestEventArgs> OnAnyEvent => this.anyEventSource.Event;

        public override string ModuleName => "vendor:module";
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
}
