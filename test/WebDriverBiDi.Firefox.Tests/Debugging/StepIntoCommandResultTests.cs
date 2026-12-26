namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class StepIntoCommandResultTests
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
        StepIntoCommandResult? result = JsonSerializer.Deserialize<StepIntoCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Empty(result.AdditionalData);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = "{}";
        StepIntoCommandResult? result = JsonSerializer.Deserialize<StepIntoCommandResult>(json, this.options);
        Assert.NotNull(result);
        StepIntoCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
