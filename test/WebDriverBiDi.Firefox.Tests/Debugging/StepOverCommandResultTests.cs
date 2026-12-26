namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class StepOverCommandResultTests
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
        StepOverCommandResult? result = JsonSerializer.Deserialize<StepOverCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Empty(result.AdditionalData);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = "{}";
        StepOverCommandResult? result = JsonSerializer.Deserialize<StepOverCommandResult>(json, this.options);
        Assert.NotNull(result);
        StepOverCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
