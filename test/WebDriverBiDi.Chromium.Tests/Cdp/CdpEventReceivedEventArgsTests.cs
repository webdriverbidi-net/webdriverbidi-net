namespace WebDriverBiDi.Chromium.Cdp;

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class CdpEventReceivedEventArgsTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCanDeserialize()
    {
        string json = """
                      {
                        "event": "Network.requestWillBeSent",
                        "params": { "requestId": "myRequest" },
                        "session": "mySession"
                      }
                      """;
        CdpEventReceivedEventArgs? eventArgs = JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        Assert.Equal("Network.requestWillBeSent", eventArgs.CdpEventName);
        Assert.Equal("myRequest", Assert.Single(eventArgs.CdpParameters).Value);
        Assert.Equal("mySession", eventArgs.SessionId);
    }

    [Fact]
    public void TestDeserializingWithMissingSession()
    {
        string json = """
                      {
                        "event": "Network.requestWillBeSent",
                        "params": { "requestId": "myRequest" }
                      }
                      """;
        CdpEventReceivedEventArgs? eventArgs = JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        Assert.Null(eventArgs.SessionId);
    }

    [Fact]
    public void TestDeserializingWithNullSession()
    {
        string json = """
                      {
                        "event": "Network.requestWillBeSent",
                        "params": { "requestId": "myRequest" },
                        "session": null
                      }
                      """;
        CdpEventReceivedEventArgs? eventArgs = JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        Assert.Null(eventArgs.SessionId);
    }

    [Fact]
    public void TestDeserializingWithMissingEventThrows()
    {
        string json = """
                      {
                        "params": { "requestId": "myRequest" },
                        "session": "mySession"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullEventThrows()
    {
        string json = """
                      {
                        "event": null,
                        "params": { "requestId": "myRequest" },
                        "session": "mySession"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidEventTypeThrows()
    {
        string json = """
                      {
                        "event": {},
                        "params": { "requestId": "myRequest" },
                        "session": "mySession"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingParamsThrows()
    {
        string json = """
                      {
                        "event": "Network.requestWillBeSent",
                        "session": "mySession"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullParamsThrows()
    {
        string json = """
                      {
                        "event": "Network.requestWillBeSent",
                        "params": null,
                        "session": "mySession"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidParamsTypeThrows()
    {
        string json = """
                      {
                        "event": "Network.requestWillBeSent",
                        "params": "invalid",
                        "session": "mySession"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidSessionTypeThrows()
    {
        string json = """
                      {
                        "event": "Network.requestWillBeSent",
                        "params": { "requestId": "myRequest" },
                        "session": {}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestCdpParametersJsonIsExactTextReceived()
    {
        string json = """{ "event": "Domain.event", "params": { "big": 18446744073709551616, "text": "\u00e9", "list": [1.0] } }""";
        CdpEventReceivedEventArgs? eventArgs = JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        Assert.Equal("""{ "big": 18446744073709551616, "text": "\u00e9", "list": [1.0] }""", Encoding.UTF8.GetString(eventArgs.CdpParametersJson.ToArray()));
    }

    [Fact]
    public void TestUnpairedSurrogatesAreKept()
    {
        string json = """{ "event": "Domain.event", "params": { "\ud800": "a\udc00" } }""";
        CdpEventReceivedEventArgs? eventArgs = JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        KeyValuePair<string, object?> entry = Assert.Single(eventArgs.CdpParameters);
        Assert.Equal("\ud800", entry.Key);
        Assert.Equal("a\udc00", entry.Value);
    }

    [Theory]
    [InlineData("""{ "text": "?" }""")]
    [InlineData("""{ "?": "text" }""")]
    [InlineData("""{ "text": "\ud800?" }""")]
    [InlineData("""{ "\ud800?": "text" }""")]
    public void TestInvalidUtf8CanBeReadOnlyAsJson(string payload)
    {
        // The question mark stands for a byte that is never valid in UTF-8.
        byte[] payloadBytes = Encoding.UTF8.GetBytes(payload).Select(value => value == (byte)'?' ? (byte)0xFF : value).ToArray();
        byte[] json = [.. """{ "event": "Domain.event", "params": """u8, .. payloadBytes, .. """ }"""u8];
        CdpEventReceivedEventArgs? eventArgs = JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        Assert.Throws<WebDriverBiDiSerializationException>(() => eventArgs.CdpParameters);
        Assert.Equal(payloadBytes, eventArgs.CdpParametersJson.ToArray());
    }

    [Fact]
    public void TestSerializingThrows()
    {
        string json = """{ "event": "Domain.event", "params": {} }""";
        CdpEventReceivedEventArgs? eventArgs = JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        Assert.Throws<NotSupportedException>(() => JsonSerializer.Serialize(eventArgs, this.options));
    }

    [Fact]
    public void TestNewInstanceHasEmptyParameters()
    {
        CdpEventReceivedEventArgs eventArgs = new();
        Assert.Empty(eventArgs.CdpParameters);
        Assert.Equal("{}", Encoding.UTF8.GetString(eventArgs.CdpParametersJson.ToArray()));
    }

    [Theory]
    [InlineData("""{ "text": "value" }""")]
    [InlineData("""{ "text": "?" }""")]
    public void TestToStringDoesNotDecodeParameters(string payload)
    {
        // Decoding the second payload throws, and printing a received event, as logging it does, must not.
        // The question mark stands for a byte that is never valid in UTF-8.
        byte[] json = Encoding.UTF8.GetBytes($$"""{ "event": "Domain.event", "params": {{payload}}, "session": "mySession" }""").Select(value => value == (byte)'?' ? (byte)0xFF : value).ToArray();
        CdpEventReceivedEventArgs? eventArgs = JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        string printed = eventArgs.ToString();
        Assert.StartsWith("CdpEventReceivedEventArgs { AdditionalData = ", printed, StringComparison.Ordinal);
        Assert.EndsWith($", CdpEventName = Domain.event, CdpParametersJson = System.ReadOnlyMemory<Byte>[{payload.Length}], SessionId = mySession }}", printed, StringComparison.Ordinal);
        Assert.DoesNotContain("CdpParameters =", printed, StringComparison.Ordinal);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "event": "Network.requestWillBeSent",
                        "params": { "requestId": "myRequest" },
                        "session": "mySession"
                      }
                      """;
        CdpEventReceivedEventArgs? eventArgs = JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        CdpEventReceivedEventArgs copy = eventArgs with { };
        Assert.Equal(eventArgs, copy);
    }

    [Fact]
    public void TestCopyIsEqualWhenOnlyOneHasCreatedItsDictionary()
    {
        string json = """{ "event": "Domain.event", "params": { "name": "value" } }""";
        CdpEventReceivedEventArgs? eventArgs = JsonSerializer.Deserialize<CdpEventReceivedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        CdpEventReceivedEventArgs copy = eventArgs with { };
        Assert.Equal("value", copy.CdpParameters["name"]);
        Assert.Equal(eventArgs, copy);
        Assert.Same(copy.CdpParameters, eventArgs.CdpParameters);
    }
}
