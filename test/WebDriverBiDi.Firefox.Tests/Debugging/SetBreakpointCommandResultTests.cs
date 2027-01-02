namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class SetBreakpointCommandResultTests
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
                        "breakpoint": "myBreakpoint"
                      }
                      """;
        SetBreakpointCommandResult? result = JsonSerializer.Deserialize<SetBreakpointCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Equal("myBreakpoint", result.BreakpointId);
    }

    [Fact]
    public void TestDeserializingWithMissingBreakpointThrows()
    {
        string json = "{}";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<SetBreakpointCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullBreakpointThrows()
    {
        string json = """
                      {
                        "breakpoint": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<SetBreakpointCommandResult>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidBreakpointTypeThrows()
    {
        string json = """
                      {
                        "breakpoint": {}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<SetBreakpointCommandResult>(json, this.options));
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = """
                      {
                        "breakpoint": "myBreakpoint"
                      }
                      """;
        SetBreakpointCommandResult? result = JsonSerializer.Deserialize<SetBreakpointCommandResult>(json, this.options);
        Assert.NotNull(result);
        SetBreakpointCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
