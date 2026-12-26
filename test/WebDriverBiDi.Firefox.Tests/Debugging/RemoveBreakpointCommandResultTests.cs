namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class RemoveBreakpointCommandResultTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCanDeserialize()
    {
        string json = "{}";
        RemoveBreakpointCommandResult? result = JsonSerializer.Deserialize<RemoveBreakpointCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Empty(result.AdditionalData);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = "{}";
        RemoveBreakpointCommandResult? result = JsonSerializer.Deserialize<RemoveBreakpointCommandResult>(json, this.options);
        Assert.NotNull(result);
        RemoveBreakpointCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
