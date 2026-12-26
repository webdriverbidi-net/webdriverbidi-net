namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class StepOutCommandResultTests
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
        StepOutCommandResult? result = JsonSerializer.Deserialize<StepOutCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Empty(result.AdditionalData);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = "{}";
        StepOutCommandResult? result = JsonSerializer.Deserialize<StepOutCommandResult>(json, this.options);
        Assert.NotNull(result);
        StepOutCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
