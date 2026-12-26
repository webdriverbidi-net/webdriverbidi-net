namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

public class ResumeCommandResultTests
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
        ResumeCommandResult? result = JsonSerializer.Deserialize<ResumeCommandResult>(json, this.options);
        Assert.NotNull(result);
        Assert.Empty(result.AdditionalData);
    }

    [Fact]
    public void TestCopySemantics()
    {
        string json = "{}";
        ResumeCommandResult? result = JsonSerializer.Deserialize<ResumeCommandResult>(json, this.options);
        Assert.NotNull(result);
        ResumeCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
