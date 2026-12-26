namespace WebDriverBiDi.Chromium.Cdp;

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
}
