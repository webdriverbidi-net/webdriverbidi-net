namespace WebDriverBiDi.Protocol;

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.Script;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Tests of how commands and replies are converted to and from JSON, and of registering type information for it.
/// </summary>
public partial class TransportTests
{
    // Mirrors the transport's internal MaxJsonDepth constant.
    private const int MaxJsonDepth = 512;

    [Fact]
    public async Task TestRegisterTypeInfoResolverBeforeConnecting()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver());
    }

    [Fact]
    public async Task TestRegisterTypeInfoResolverMultipleTimesBeforeConnecting()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver());
        transport.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver());
    }

    [Fact]
    public async Task TestRegisterTypeInfoResolverAfterConnectingThrows()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Assert.Contains("Cannot register a type info resolver after the transport has started connecting", Assert.ThrowsAny<InvalidOperationException>(() => transport.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver())).Message);
    }

    [Fact]
    public async Task TestRegisterTypeInfoResolverWhileConnectingThrows()
    {
        TaskCompletionSource startReached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseStart = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TestWebSocketConnection connection = new() { StartBarrierReached = startReached, StartBarrier = releaseStart };
        await using TestTransport transport = new(connection);

        Task connectTask = transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await startReached.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
        Exception? registrationException = Record.Exception(() => transport.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver()));
        releaseStart.SetResult();
        await connectTask;

        InvalidOperationException exception = Assert.IsType<InvalidOperationException>(registrationException);
        Assert.Contains("Cannot register a type info resolver after the transport has started connecting", exception.Message);
    }

    [Fact]
    public async Task TestRegisterNullTypeInfoThrows()
    {
        TestWebSocketConnection connection = new();
        await using TestTransport transport = new(connection);
        Assert.Throws<ArgumentNullException>(() => transport.RegisterTypeInfoResolver(null!));
    }

    [Fact]
    public async Task TestRegisterTypeInfoOnDisposedTranportThrows()
    {
        TestWebSocketConnection connection = new();
        TestTransport transport = new(connection);
        await transport.DisposeAsync();
        ObjectDisposedException exception = Assert.Throws<ObjectDisposedException>(() => transport.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver()));

        // Asserting the exception type alone would not test the guard, so let's
        // also assert the type of the object disposed.
        Assert.Equal(transport.GetType().FullName, exception.ObjectName);
    }

    [Fact]
    public async Task TestNonGenericCommandParametersFallBackToResolvingResponseTypeThroughOptions()
    {
        // A CommandParameters subclass that does not derive from CommandParameters<T> provides no
        // envelope type info of its own, so the transport resolves ResponseType through the options.
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(async e =>
        {
            await connection.RaiseDataReceivedEventAsync("""{"type":"success","id":1,"result":{"value":"fallback"}}""");
        });
        await using Transport transport = new(connection);
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, transport);
        await driver.StartAsync("ws://localhost:5555", TestContext.Current.CancellationToken);

        TestCommandResult result = await driver.ExecuteCommandAsync<TestCommandResult>(new NonGenericCommandParameters(), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("fallback", result.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TestSendCommandWrapsFailureToSerializeUnusableJsonElement(bool isDocumentDisposed)
    {
        JsonElement element = default;
        if (isDocumentDisposed)
        {
            using JsonDocument document = JsonDocument.Parse("{}");
            element = document.RootElement;
        }

        TestCommandParameters parameters = new("module.command");
        parameters.AdditionalData["entry"] = element;
        await using Transport transport = new(new TestWebSocketConnection());
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        WebDriverBiDiSerializationException exception = await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(
            async () => await transport.SendCommandAsync(parameters, TestContext.Current.CancellationToken));
        Assert.IsAssignableFrom<InvalidOperationException>(exception.InnerException);
    }

    [Fact]
    public async Task TestSendCommandWrapsSerializationFailures()
    {
        TestWebSocketConnection connection = new();
        FailingSerializationTransport transport = new(connection, new NotSupportedException("no metadata"));
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        WebDriverBiDiSerializationException exception = await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(
            async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken));
        Assert.Contains("Could not serialize command 'module.command'", exception.Message);
        Assert.IsType<NotSupportedException>(exception.InnerException);
        Assert.Equal(0, transport.PendingCommandCount);
    }

    [Fact]
    public async Task TestSendCommandDoesNotWrapUnrelatedSerializationExceptions()
    {
        // Only the exception types the JSON serializer itself raises are translated; anything
        // else coming out of an overridden SerializeCommand is the override's own problem.
        TestWebSocketConnection connection = new();
        FailingSerializationTransport transport = new(connection, new IOException("custom failure"));
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<IOException>(
            async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestSendCommandRejectsParametersExtensionDataNamedForASerializedProperty()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        TestCommandParameters parameters = new("module.command");
        parameters.AdditionalData["parameterName"] = "shadowingValue";

        WebDriverBiDiSerializationException exception = await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(
            async () => await transport.SendCommandAsync(parameters, TestContext.Current.CancellationToken));
        Assert.StartsWith("Could not serialize command 'module.command' (command ID: 1): The AdditionalData entry 'parameterName'", exception.Message);
        Assert.IsType<WebDriverBiDiSerializationException>(exception.InnerException);
        Assert.Equal(0, transport.PendingCommandCount);
        Assert.Null(connection.DataSent);
    }

    [Fact]
    public async Task TestSendCommandRejectsNestedExtensionDataNamedForASerializedProperty()
    {
        // The rule the parameters root follows holds for every object inside the parameters that carries its own
        // extension data, so a nested entry is rejected before anything is sent.
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Storage.PartialCookie cookie = new("cookieName", Network.BytesValue.FromString("cookieValue"), "example.com");
        cookie.AdditionalData["domain"] = "other.example.com";

        WebDriverBiDiSerializationException exception = await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(
            async () => await transport.SendCommandAsync(new Storage.SetCookieCommandParameters(cookie), TestContext.Current.CancellationToken));
        Assert.StartsWith("Could not serialize command 'storage.setCookie' (command ID: 1): The AdditionalData entry 'domain'", exception.Message);
        Assert.Contains(typeof(Storage.PartialCookie).FullName!, exception.Message);
        Assert.IsType<WebDriverBiDiSerializationException>(exception.InnerException);
        Assert.Equal(0, transport.PendingCommandCount);
        Assert.Null(connection.DataSent);
    }

    [Fact]
    public async Task TestSendCommandRejectsNestedExtensionDataOfATypeFromARegisteredResolver()
    {
        // Registration rebuilds the serializer state; the rebuilt options must still carry the guard.
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        transport.RegisterTypeInfoResolver(new DefaultJsonTypeInfoResolver());
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        JsonConverters.GuardedConsumerCommandParameters parameters = new();
        parameters.Nested.AdditionalData["label"] = "shadowingValue";

        WebDriverBiDiSerializationException exception = await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(
            async () => await transport.SendCommandAsync(parameters, TestContext.Current.CancellationToken));
        Assert.StartsWith("Could not serialize command 'custom.guardedCommand' (command ID: 1): The AdditionalData entry 'label'", exception.Message);
        Assert.Null(connection.DataSent);
    }

    [Fact]
    public async Task TestSendCommandRejectsEnvelopeExtensionPropertyNamedForAnEnvelopeProperty()
    {
        TestWebSocketConnection connection = new();
        await using EnvelopeShadowingTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        WebDriverBiDiSerializationException exception = await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(
            async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken));
        Assert.StartsWith("Could not serialize command 'module.command' (command ID: 1): The AdditionalCommandProperties entry 'method'", exception.Message);
        Assert.Equal(0, transport.PendingCommandCount);
        Assert.Null(connection.DataSent);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public async Task TestSendCommandWrapsNonFiniteNumbersInParametersExtensionData(double value)
    {
        // A double in an object-typed member is written by System.Text.Json's own number converter,
        // which raises ArgumentException rather than JsonException for a value JSON cannot express.
        // The command's own double properties go through FixedDoubleJsonConverter instead, so this
        // path is reached only through extension data and other object-typed members.
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        TestCommandParameters parameters = new("module.command");
        parameters.AdditionalData["ratio"] = value;

        WebDriverBiDiSerializationException exception = await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(
            async () => await transport.SendCommandAsync(parameters, TestContext.Current.CancellationToken));
        Assert.StartsWith("Could not serialize command 'module.command' (command ID: 1)", exception.Message);
        Assert.IsAssignableFrom<ArgumentException>(exception.InnerException);
        Assert.Equal(0, transport.PendingCommandCount);
        Assert.Null(connection.DataSent);
    }

    [Fact]
    public async Task TestSendCommandWrapsNonFiniteNumbersInEnvelopeExtensionData()
    {
        // The envelope's extension data is written by the same converter, outside the parameters
        // object, so it reaches the filter by a different route.
        TestWebSocketConnection connection = new();
        await using NonFiniteEnvelopeTransport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        WebDriverBiDiSerializationException exception = await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(
            async () => await transport.SendCommandAsync(new TestCommandParameters("module.command"), TestContext.Current.CancellationToken));
        Assert.StartsWith("Could not serialize command 'module.command' (command ID: 1)", exception.Message);
        Assert.IsAssignableFrom<ArgumentException>(exception.InnerException);
        Assert.Equal(0, transport.PendingCommandCount);
        Assert.Null(connection.DataSent);
    }

    [Fact]
    public async Task TestSendCommandWrapsNonFiniteNumbersNestedInsideExtensionData()
    {
        // The value need not be the entry itself: a dictionary or list an entry holds is walked by the
        // same converter, and the failure surfaces from deeper in the payload.
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        TestCommandParameters parameters = new("module.command");
        parameters.AdditionalData["measurements"] = new Dictionary<string, object?> { ["ratio"] = double.NaN };

        WebDriverBiDiSerializationException exception = await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(
            async () => await transport.SendCommandAsync(parameters, TestContext.Current.CancellationToken));
        Assert.IsAssignableFrom<ArgumentException>(exception.InnerException);
        Assert.Equal(0, transport.PendingCommandCount);
        Assert.Null(connection.DataSent);
    }

    [Theory]
    [InlineData("array")]
    [InlineData("object")]
    [InlineData("node")]
    [InlineData("shadowRoot")]
    public async Task TestResponseNestedToTheLimitIsRead(string shape)
    {
        int levels = MaximumLevels(shape);
        Command command = await SendEvaluateAndReceiveAsync(CreateNestedRemoteValue(shape, levels, isMalformed: false));

        Assert.True(command.TryGetResult(out CommandResult? result), $"Command failed: {command.ThrownException}");
        EvaluateResultSuccess success = Assert.IsType<EvaluateResultSuccess>(result);
        Assert.Equal(levels, CountNestingLevels(success.Result));
    }

    [Theory]
    [InlineData("array")]
    [InlineData("object")]
    [InlineData("node")]
    [InlineData("shadowRoot")]
    public async Task TestResponseNestedBeyondTheLimitFailsTheCommand(string shape)
    {
        // The response is still recognized as the command's response, so the command fails at once rather
        // than waiting for a response that was discarded as an unknown message, and the message names the limit.
        string nested = CreateNestedRemoteValue(shape, MaximumLevels(shape) + 1, isMalformed: false);
        Command command = await SendEvaluateAndReceiveAsync(nested);

        WebDriverBiDiSerializationException exception = Assert.IsType<WebDriverBiDiSerializationException>(command.ThrownException);
        int depth = MeasureJsonDepth(CreateEvaluateResponse(1, nested));
        Assert.StartsWith($"Response is nested {depth} levels of JSON deep, beyond the limit of {MaxJsonDepth} levels the library reads", exception.Message);
        JsonException innerException = Assert.IsType<JsonException>(exception.InnerException, exactMatch: false);
        Assert.Contains($"maximum configured depth of {MaxJsonDepth}", innerException.Message);
    }

    [Theory]
    [InlineData("array")]
    [InlineData("object")]
    [InlineData("node")]
    [InlineData("shadowRoot")]
    public async Task TestMalformedResponseNestedToTheLimitReportsTheMalformedValue(string shape)
    {
        Command command = await SendEvaluateAndReceiveAsync(CreateNestedRemoteValue(shape, MaximumLevels(shape), isMalformed: true));

        WebDriverBiDiSerializationException exception = Assert.IsType<WebDriverBiDiSerializationException>(command.ThrownException);
        JsonException innerException = Assert.IsType<JsonException>(exception.InnerException, exactMatch: false);
        Assert.Contains("'bogus'", innerException.Message);
    }

    [Fact]
    public async Task TestCommandParametersNestedWithinTheLimitAreSent()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        // The writer starts no object or array at the maximum depth itself, so the deepest value it writes is
        // one level shallower than the deepest the reader accepts. Each nested array uses two levels.
        CallFunctionCommandParameters parameters = new("() => {}", true, new ContextTarget("context"));
        parameters.Arguments.Add(CreateNestedLocalValue((MaxJsonDepth - 6) / 2));
        Command command = await transport.SendCommandAsync(parameters, TestContext.Current.CancellationToken);

        Assert.NotNull(command);
    }

    [Fact]
    public async Task TestCommandParametersNestedBeyondTheLimitFailToSerialize()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        CallFunctionCommandParameters parameters = new("() => {}", true, new ContextTarget("context"));
        parameters.Arguments.Add(CreateNestedLocalValue(MaxJsonDepth / 2));
        WebDriverBiDiSerializationException exception = await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(() => transport.SendCommandAsync(parameters, TestContext.Current.CancellationToken));

        JsonException innerException = Assert.IsType<JsonException>(exception.InnerException, exactMatch: false);
        Assert.Contains($"maximum allowed depth of {MaxJsonDepth}", innerException.Message);
    }

    private static async Task<Command> SendEvaluateAndReceiveAsync(string remoteValueJson)
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        Command command = await transport.SendCommandAsync(new EvaluateCommandParameters("expression", new ContextTarget("context"), true), TestContext.Current.CancellationToken);

        await connection.RaiseDataReceivedEventAsync(CreateEvaluateResponse(command.CommandId, remoteValueJson));

        Assert.True(await command.WaitForCompletionAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken), "Command did not complete");
        return command;
    }

    /// <summary>
    /// Gets the largest number of levels of the given shape whose evaluate response is nested no more deeply
    /// than the maximum JSON depth.
    /// </summary>
    private static int MaximumLevels(string shape)
    {
        int levels = 1;
        while (MeasureJsonDepth(CreateEvaluateResponse(1, CreateNestedRemoteValue(shape, levels + 1, isMalformed: false))) <= MaxJsonDepth)
        {
            levels++;
        }

        return levels;
    }

    private static string CreateNestedRemoteValue(string shape, int levels, bool isMalformed)
    {
        // A level is one remote value containing the next; the innermost value is the last level, and is
        // malformed when requested.
        string node = """{ "type": "node", "sharedId": "id", "value": { "nodeType": 1, "childNodeCount": 0""";
        NestingShape parts = shape switch
        {
            "array" => new("""{ "type": "array", "value": [ """, " ] }", """{ "type": "null" }""", """{ "type": "bogus" }"""),
            "object" => new("""{ "type": "object", "value": [ [ "key", """, " ] ] }", """{ "type": "null" }""", """{ "type": "bogus" }"""),
            "node" => new(node + """, "children": [ """, " ] } }", node + " } }", node + """, "mode": "bogus" } }"""),
            _ => new(node + """, "shadowRoot": """, " } }", node + " } }", node + """, "mode": "bogus" } }"""),
        };

        StringBuilder builder = new();
        for (int i = 1; i < levels; i++)
        {
            builder.Append(parts.Open);
        }

        builder.Append(isMalformed ? parts.MalformedLeaf : parts.Leaf);
        for (int i = 1; i < levels; i++)
        {
            builder.Append(parts.Close);
        }

        return builder.ToString();
    }

    private static int CountNestingLevels(RemoteValue value)
    {
        int levels = 1;
        while (true)
        {
            RemoteValue? next = value switch
            {
                CollectionRemoteValue { Value.Count: > 0 } array => array.Value[0],
                KeyValuePairCollectionRemoteValue { Value.Count: > 0 } obj => obj.Value.Values.First(),
                NodeRemoteValue { Value.Children.Count: > 0 } node => node.Value.Children[0],
                NodeRemoteValue { Value.ShadowRoot: not null } node => node.Value.ShadowRoot,
                _ => null,
            };

            if (next is null)
            {
                return levels;
            }

            value = next;
            levels++;
        }
    }

    private static string CreateEvaluateResponse(long commandId, string remoteValueJson)
    {
        return $$"""{ "type": "success", "id": {{commandId}}, "result": { "type": "success", "realm": "realm", "result": """ + remoteValueJson + " } }";
    }

    private static int MeasureJsonDepth(string json)
    {
        // None of the strings in the generated JSON contain brackets or braces.
        int depth = 0;
        int maximumDepth = 0;
        foreach (char character in json)
        {
            if (character is '{' or '[')
            {
                maximumDepth = Math.Max(maximumDepth, ++depth);
            }
            else if (character is '}' or ']')
            {
                depth--;
            }
        }

        return maximumDepth;
    }

    private static LocalValue CreateNestedLocalValue(int levels)
    {
        LocalValue value = LocalValue.Null;
        for (int i = 0; i < levels; i++)
        {
            value = LocalValue.Array([value]);
        }

        return value;
    }

    private sealed class NonGenericCommandParameters : CommandParameters
    {
        [JsonIgnore]
        public override string MethodName => "module.command";

        [JsonIgnore]
        public override Type ResponseType => typeof(CommandResponseMessage<TestCommandResult>);
    }

    private sealed class FailingSerializationTransport : Transport
    {
        private readonly Exception exception;

        public FailingSerializationTransport(Connection connection, Exception exception)
            : base(connection)
        {
            this.exception = exception;
        }

        protected override byte[] SerializeCommand(Command command)
        {
            throw this.exception;
        }
    }

    private sealed class EnvelopeShadowingTransport : Transport
    {
        public EnvelopeShadowingTransport(Connection connection)
            : base(connection)
        {
        }

        protected override Command CreateCommand(CommandParameters commandData)
        {
            Command command = base.CreateCommand(commandData);
            command.AdditionalCommandProperties["method"] = "shadowingValue";
            return command;
        }
    }

    private sealed class NonFiniteEnvelopeTransport : Transport
    {
        public NonFiniteEnvelopeTransport(Connection connection)
            : base(connection)
        {
        }

        protected override Command CreateCommand(CommandParameters commandData)
        {
            Command command = base.CreateCommand(commandData);
            command.AdditionalCommandProperties["ratio"] = double.NaN;
            return command;
        }
    }

    private sealed record NestingShape(string Open, string Close, string Leaf, string MalformedLeaf);
}
