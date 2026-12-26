namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class StartCommandResultTests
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
        StartCommandResult? result = JsonSerializer.Deserialize<StartCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Empty(result.AdditionalData);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = "{}";
        StartCommandResult? result = JsonSerializer.Deserialize<StartCommandResult>(json, this.options);
        Assert.NotNull(result);
        StartCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
