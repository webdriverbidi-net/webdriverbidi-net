namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;

public class IsActiveCommandParametersTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCommandName()
    {
        IsActiveCommandParameters properties = new();
        Assert.Equal("moz:profiler.isActive", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        IsActiveCommandParameters properties = new();
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Empty(serialized);
    }
}
