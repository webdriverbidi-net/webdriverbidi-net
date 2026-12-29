namespace WebDriverBiDi.Chromium;

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.Chromium.Cdp;
using WebDriverBiDi.TestUtilities;

public class JsonPayloadTests
{
    private readonly JsonSerializerOptions options = new()
    {
        DefaultBufferSize = 16,
        MaxDepth = 512,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    public static TheoryData<string> Payloads =>
    [
        "{}",
        """{ "a" : [ 1 , { } ] }""",
        """{"text":"braces } ] { [ and \" quotes \\","unicode":"é \u00e9 😀"}""",
        """{"large":18446744073709551615,"exponent":1e3,"negativeZero":-0.0}""",
        "{\"nested\":" + new string('[', 200) + new string(']', 200) + ",\"long\":\"" + new string('x', 100_000) + "\"}",
    ];

    [Theory]
    [MemberData(nameof(Payloads))]
    public void TestKeepsTextOfPayload(string payload)
    {
        byte[] message = Encoding.UTF8.GetBytes($$$"""{"session":"before","result": {{{payload}}} ,"other":{"a":1}}""");
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(message, this.options);
        Array.Clear(message);
        Assert.Equal(payload, Encoding.UTF8.GetString(result!.ResultJson.Span));
        Assert.Equal("before", result.SessionId);
    }

    [Theory]
    [MemberData(nameof(Payloads))]
    public void TestKeepsTextOfPayloadInSeveralSegments(string payload)
    {
        byte[] message = Encoding.UTF8.GetBytes($$"""{"result": {{payload}} ,"session":"after"}""");
        Segment first = new(message.AsMemory(0, 1).ToArray(), null);
        Segment last = first;
        for (int i = 1; i < message.Length; i += 7)
        {
            last = new Segment(message.AsMemory(i, Math.Min(7, message.Length - i)).ToArray(), last);
        }

        Utf8JsonReader reader = new(new System.Buffers.ReadOnlySequence<byte>(first, 0, last, last.Memory.Length), new JsonReaderOptions { MaxDepth = 512 });
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(ref reader, this.options);
        Assert.Equal(payload, Encoding.UTF8.GetString(result!.ResultJson.Span));
        Assert.Equal("after", result.SessionId);
    }

    [Theory]
    [MemberData(nameof(Payloads))]
    public async Task TestKeepsTextOfPayloadFromStream(string payload)
    {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes($$"""{"result": {{payload}} ,"session":"after"}"""));
        SendCommandCommandResult? result = await JsonSerializer.DeserializeAsync<SendCommandCommandResult>(stream, this.options, TestContext.Current.CancellationToken);
        Assert.Equal(payload, Encoding.UTF8.GetString(result!.ResultJson.Span));
        Assert.Equal("after", result.SessionId);
    }

    [Theory]
    [InlineData("""{"result":{"a":1]}""")]
    [InlineData("""{"result":{"a":tru}}""")]
    [InlineData("""{"result":{"a":1}""")]
    public void TestMalformedPayloadThrows(string message)
    {
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<SendCommandCommandResult>(message, this.options));
    }

    [Fact]
    public void TestDecodingWithoutSufficientStackCanBeRepeated()
    {
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>("""{"result":{"a":1}}""", this.options);
        Assert.NotNull(result);
        Assert.IsType<InsufficientExecutionStackException>(StackLimit.RecordException(() => _ = result.Result));
        Assert.Equal(1L, result.Result["a"]);
    }

    [Fact]
    public void TestReadsSegmentsWhoseEndsAreInTheSameBuffer()
    {
        // The start and end of the payload are as far apart in memory as in the message, but its middle is elsewhere.
        byte[] ends = Encoding.UTF8.GetBytes("""{"result":{"a":"WRONG"}}""");
        int middle = Encoding.UTF8.GetString(ends).IndexOf("WRONG", StringComparison.Ordinal);
        Segment first = new(ends.AsMemory(0, middle), null);
        Segment last = new(ends.AsMemory(middle + 5), new Segment(Encoding.UTF8.GetBytes("RIGHT"), first));

        Utf8JsonReader reader = new(new System.Buffers.ReadOnlySequence<byte>(first, 0, last, last.Memory.Length));
        SendCommandCommandResult? result = JsonSerializer.Deserialize<SendCommandCommandResult>(ref reader, this.options);
        Assert.Equal("""{"a":"RIGHT"}""", Encoding.UTF8.GetString(result!.ResultJson.Span));
    }

    private sealed class Segment : System.Buffers.ReadOnlySequenceSegment<byte>
    {
        public Segment(ReadOnlyMemory<byte> memory, Segment? previous)
        {
            this.Memory = memory;
            if (previous is not null)
            {
                this.RunningIndex = previous.RunningIndex + previous.Memory.Length;
                previous.Next = this;
            }
        }
    }
}
