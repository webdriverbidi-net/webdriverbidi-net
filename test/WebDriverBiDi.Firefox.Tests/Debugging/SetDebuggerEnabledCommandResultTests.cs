namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class SetDebuggerEnabledCommandResultTests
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
        SetDebuggerEnabledCommandResult? result = JsonSerializer.Deserialize<SetDebuggerEnabledCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Empty(result.AdditionalData);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = "{}";
        SetDebuggerEnabledCommandResult? result = JsonSerializer.Deserialize<SetDebuggerEnabledCommandResult>(json, this.options);
        Assert.NotNull(result);
        SetDebuggerEnabledCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
