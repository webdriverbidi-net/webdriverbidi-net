namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;

public class RemoveBreakpointCommandParametersTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCommandName()
    {
        RemoveBreakpointCommandParameters properties = new("myBreakpoint");
        Assert.Equal("moz:debugging.removeBreakpoint", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        RemoveBreakpointCommandParameters properties = new("myBreakpoint");
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("breakpoint"));
        JToken? breakpoint = serialized["breakpoint"];
        Assert.NotNull(breakpoint);
        Assert.Equal(JTokenType.String, breakpoint.Type);
        Assert.Equal("myBreakpoint", breakpoint.Value<string>());
    }
}
