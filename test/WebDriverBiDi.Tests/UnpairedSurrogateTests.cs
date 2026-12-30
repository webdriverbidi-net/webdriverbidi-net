namespace WebDriverBiDi;

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;
using WebDriverBiDi.Log;
using WebDriverBiDi.Protocol;
using WebDriverBiDi.Script;
using WebDriverBiDi.TestUtilities;

/// <summary>
/// Verifies that strings holding a surrogate that is not part of a pair, which JavaScript strings may, are received
/// and sent unchanged.
/// </summary>
public class UnpairedSurrogateTests
{
    private const string Unpaired = "a\ud800b";

    [Theory]
    [InlineData("""a\ud800b""", "0061 D800 0062")]
    [InlineData("""\uDC00""", "DC00")]
    [InlineData("""\ude00\ud83d""", "DE00 D83D")]
    [InlineData("""\ud83d\ude00\ud83d""", "D83D DE00 D83D")]
    [InlineData("""é😀\ud83d""", "00E9 D83D DE00 D83D")]
    [InlineData("""\"\\\/\b\f\n\r\t\u0041\ud800""", "0022 005C 002F 0008 000C 000A 000D 0009 0041 D800")]
    [InlineData("""\\ud800""", "005C 0075 0064 0038 0030 0030")]
    [InlineData("""\ud55c""", "D55C")]
    [InlineData("""\u00e9\n""", "00E9 000A")]
    [InlineData("a", "0061")]
    public async Task TestStringInResultIsReceivedUnchanged(string jsonText, string expectedCodeUnits)
    {
        RemoteValue value = await this.EvaluateAsync($$"""{"type":"string","value":"{{jsonText}}"}""");

        Assert.Equal(expectedCodeUnits, DescribeCodeUnits(value.As<StringRemoteValue>().Value));
    }

    [Fact]
    public async Task TestMapKeyIsReceivedUnchanged()
    {
        RemoteValue value = await this.EvaluateAsync("""{"type":"map","value":[["a\ud800b",{"type":"null"}]]}""");

        RemoteValueDictionary? map = value.As<KeyValuePairCollectionRemoteValue>().Value;
        Assert.NotNull(map);
        Assert.Equal(Unpaired, Assert.Single(map).Key);
    }

    [Fact]
    public async Task TestNodeAttributeIsReceivedUnchanged()
    {
        RemoteValue value = await this.EvaluateAsync("""{"type":"node","value":{"nodeType":1,"childNodeCount":0,"attributes":{"a\ud800b":"a\ud800b"}}}""");

        NodeProperties? properties = value.As<NodeRemoteValue>().Value;
        Assert.NotNull(properties);
        Assert.NotNull(properties.Attributes);
        KeyValuePair<string, string> attribute = Assert.Single(properties.Attributes);
        Assert.Equal(Unpaired, attribute.Key);
        Assert.Equal(Unpaired, attribute.Value);
    }

    [Fact]
    public async Task TestStringInEventIsReceivedUnchanged()
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        string eventJson = """{"type":"event","method":"log.entryAdded","params":{"type":"javascript","level":"info","source":{"realm":"myRealm"},"text":"a\ud800b","timestamp":1}}""";
        EntryAddedEventArgs eventArgs = await connection.ReceiveEventAsync(driver, driver.Log.OnEntryAdded, eventJson, TestContext.Current.CancellationToken);

        Assert.Equal(Unpaired, eventArgs.Text);
    }

    [Fact]
    public async Task TestStringInErrorResponseIsReceivedUnchanged()
    {
        TestWebSocketConnection connection = CreateRespondingConnection(id => $$"""{"type":"error","id":{{id}},"error":"no such frame","message":"a\ud800b"}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        WebDriverBiDiCommandException exception = await Assert.ThrowsAsync<WebDriverBiDiCommandException>(async () => await driver.ExecuteCommandAsync(new TestCommandParameters("test.command"), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.NoSuchFrame, exception.ErrorCode);
        Assert.Contains(Unpaired, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TestExtensionDataIsReceivedUnchanged()
    {
        TestWebSocketConnection connection = CreateRespondingConnection(id => $$$$"""{"type":"success","id":{{{{id}}}},"result":{"text":"a\ud800b","vendor:text":"a\ud800b","vendor:object":{"a\ud800b":["a\ud800b"]}}}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        TextCommandResult result = await driver.ExecuteCommandAsync(new TextCommandParameters(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(Unpaired, result.Text);
        Assert.Equal(Unpaired, result.AdditionalData["vendor:text"]);
        KeyValuePair<string, object?> vendorEntry = Assert.Single(Assert.IsType<ReceivedDataDictionary>(result.AdditionalData["vendor:object"]));
        Assert.Equal(Unpaired, vendorEntry.Key);
        Assert.Equal(Unpaired, Assert.Single(Assert.IsType<ReceivedDataList>(vendorEntry.Value)));
    }

    [Fact]
    public async Task TestArgumentIsSentUnchanged()
    {
        CallFunctionCommandParameters parameters = new("f", true, new ContextTarget("myContext"));
        parameters.Arguments.Add(LocalValue.String("<é😀\udc00a\ud800b\ud83d"));
        parameters.Arguments.Add(LocalValue.Object(new Dictionary<string, LocalValue> { [Unpaired] = LocalValue.String("x") }));

        string sent = await SendAsync(parameters);

        // Everything else is escaped as System.Text.Json escapes it by default.
        Assert.Contains("""{"type":"string","value":"\u003C\u00E9\uD83D\uDE00\uDC00a\uD800b\uD83D"}""", sent, StringComparison.Ordinal);
        Assert.Contains("""[["a\uD800b",{"type":"string","value":"x"}]]""", sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TestAdditionalDataIsSentUnchanged()
    {
        TextCommandParameters parameters = new() { Values = { [Unpaired] = Unpaired } };
        parameters.AdditionalData["vendor:nested"] = new Dictionary<string, object?> { [Unpaired] = new List<object?> { Unpaired } };
        parameters.AdditionalData[Unpaired] = Unpaired;

        string sent = await SendAsync(parameters);

        Assert.Contains("""{"values":{"a\uD800b":"a\uD800b"},"vendor:nested":{"a\uD800b":["a\uD800b"]},"a\uD800b":"a\uD800b"}""", sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TestJsonElementIsSentAsBefore()
    {
        // The writer escapes text that is already UTF-8 through different members of the encoder.
        using JsonDocument document = JsonDocument.Parse("""{"é":"<é😀"}""");
        TextCommandParameters parameters = new();
        parameters.AdditionalData["vendor:element"] = document.RootElement;

        string sent = await SendAsync(parameters);

        Assert.Contains("""{"\u00E9":"\u003C\u00E9\uD83D\uDE00"}""", sent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TestInvalidUtf8WithEscapedSurrogateFailsCommand()
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(e => RaiseWithInvalidByteAsync(connection, $$$"""{"type":"success","id":{{{e.SentCommandId}}},"result":{"text":"\ud800?"}}"""));
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(async () => await driver.ExecuteCommandAsync(new TextCommandParameters(), cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TestMessageWhoseTypeIsInvalidUtf8IsUnknown()
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        TaskCompletionSource received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        transport.OnUnknownMessageReceived.AddObserver(e => received.TrySetResult());
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);

        await RaiseWithInvalidByteAsync(connection, """{"type":"?"}""");

        await received.Task.WaitAsync(TestTimeouts.SafetyBound, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void TestConverterReadsNameThatSpansBufferSegments()
    {
        byte[] json = Encoding.UTF8.GetBytes("""{"a\ud800b":"x"}""");
        BufferSegment first = new(json.AsMemory(0, 6));
        BufferSegment last = first.Append(json.AsMemory(6));
        Utf8JsonReader reader = new(new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length));
        reader.Read();

        Dictionary<string, string>? values = new NonNullValueDictionaryJsonConverter<string>().Read(ref reader, typeof(Dictionary<string, string>), JsonSerializerOptions.Default);

        Assert.NotNull(values);
        Assert.Equal(Unpaired, Assert.Single(values).Key);
    }

    [Fact]
    public async Task TestEncoderGivenToConvertersCanEncodeInParts()
    {
        JavaScriptEncoder encoder = await CaptureEncoderAsync();
        Assert.Equal(JavaScriptEncoder.Default.MaxOutputCharactersPerInputCharacter, encoder.MaxOutputCharactersPerInputCharacter);
        char[] destination = new char[12];

        // Too little room for the escape sequence.
        Assert.Equal(OperationStatus.DestinationTooSmall, encoder.Encode(Unpaired, destination.AsSpan(0, 6), out int consumed, out int written));
        Assert.Equal(1, consumed);
        Assert.Equal(1, written);

        // A high surrogate that the next block may complete.
        Assert.Equal(OperationStatus.NeedMoreData, encoder.Encode("a\ud83d", destination, out consumed, out written, isFinalBlock: false));
        Assert.Equal(1, consumed);
        Assert.Equal(1, written);

        // Neither of these can be completed.
        Assert.Equal(OperationStatus.Done, encoder.Encode("\ud83da", destination, out consumed, out written, isFinalBlock: false));
        Assert.Equal(2, consumed);
        Assert.Equal("""\uD83Da""", destination.AsSpan(0, written).ToString());
        Assert.Equal(OperationStatus.Done, encoder.Encode("\ude00", destination, out consumed, out written, isFinalBlock: false));
        Assert.Equal(1, consumed);
        Assert.Equal("""\uDE00""", destination.AsSpan(0, written).ToString());
    }

    private static string DescribeCodeUnits(string value)
    {
        return string.Join(' ', value.Select(codeUnit => ((int)codeUnit).ToString("X4", CultureInfo.InvariantCulture)));
    }

    private static TestWebSocketConnection CreateRespondingConnection(Func<long, string> createResponse)
    {
        TestWebSocketConnection connection = new();
        connection.OnDataSendComplete.AddObserver(e => connection.RaiseDataReceivedEventAsync(createResponse(e.SentCommandId)));
        return connection;
    }

    // Replaces the question mark in the text with a byte that is never valid in UTF-8.
    private static async Task RaiseWithInvalidByteAsync(TestWebSocketConnection connection, string json)
    {
        byte[] data = Encoding.UTF8.GetBytes(json);
        data[Array.IndexOf(data, (byte)'?')] = 0xFF;
        IMemoryOwner<byte> owner = MemoryPool<byte>.Shared.Rent(data.Length);
        data.CopyTo(owner.Memory);
        await connection.RaiseDataReceivedEventAsync(owner, data.Length);
    }

    private static async Task<string> SendAsync(CommandParameters parameters)
    {
        TestWebSocketConnection connection = new();
        await using Transport transport = new(connection);
        await transport.ConnectAsync("ws://localhost", TestContext.Current.CancellationToken);
        await transport.SendCommandAsync(parameters, TestContext.Current.CancellationToken);
        Assert.NotNull(connection.DataSent);
        return connection.DataSent;
    }

    private static async Task<JavaScriptEncoder> CaptureEncoderAsync()
    {
        EncoderCapturingValue value = new();
        TextCommandParameters parameters = new();
        parameters.AdditionalData["vendor:value"] = value;
        await SendAsync(parameters);
        Assert.NotNull(value.Encoder);
        return value.Encoder;
    }

    private async Task<RemoteValue> EvaluateAsync(string remoteValueJson)
    {
        TestWebSocketConnection connection = CreateRespondingConnection(id => $$$"""{"type":"success","id":{{{id}}},"result":{"type":"success","realm":"myRealm","result":{{{remoteValueJson}}}}}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        EvaluateResult result = await driver.Script.EvaluateAsync(new EvaluateCommandParameters("x", new ContextTarget("myContext"), true), cancellationToken: TestContext.Current.CancellationToken);
        return Assert.IsType<EvaluateResultSuccess>(result).Result;
    }

    private class TextCommandParameters : CommandParameters<TextCommandResult>
    {
        [JsonIgnore]
        public override string MethodName => "test.text";

        [JsonPropertyName("values")]
        public Dictionary<string, string> Values { get; } = [];
    }

    private record TextCommandResult : CommandResult
    {
        [JsonPropertyName("text")]
        public string Text { get; set; } = string.Empty;
    }

    [JsonConverter(typeof(EncoderCapturingValueJsonConverter))]
    private class EncoderCapturingValue
    {
        public JavaScriptEncoder? Encoder { get; set; }
    }

    private class EncoderCapturingValueJsonConverter : JsonConverter<EncoderCapturingValue>
    {
        public override EncoderCapturingValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw new NotSupportedException();
        }

        public override void Write(Utf8JsonWriter writer, EncoderCapturingValue value, JsonSerializerOptions options)
        {
            value.Encoder = options.Encoder;
            writer.WriteNullValue();
        }
    }

    private class BufferSegment : ReadOnlySequenceSegment<byte>
    {
        public BufferSegment(ReadOnlyMemory<byte> memory)
        {
            this.Memory = memory;
        }

        public BufferSegment Append(ReadOnlyMemory<byte> memory)
        {
            BufferSegment next = new(memory) { RunningIndex = this.RunningIndex + this.Memory.Length };
            this.Next = next;
            return next;
        }
    }
}
