namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class ResumedEventArgsTests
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
                        "context": "myContext"
                      }
                      """;
        ResumedEventArgs? eventArgs = JsonSerializer.Deserialize<ResumedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        Assert.Equal("myContext", eventArgs.BrowsingContextId);
    }

    [Fact]
    public void TestDeserializingWithMissingContextThrows()
    {
        string json = "{}";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ResumedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullContextThrows()
    {
        string json = """
                      {
                        "context": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ResumedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidContextTypeThrows()
    {
        string json = """
                      {
                        "context": {}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ResumedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "context": "myContext"
                      }
                      """;
        ResumedEventArgs? eventArgs = JsonSerializer.Deserialize<ResumedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        ResumedEventArgs copy = eventArgs with { };
        Assert.Equal(eventArgs, copy);
    }
}
