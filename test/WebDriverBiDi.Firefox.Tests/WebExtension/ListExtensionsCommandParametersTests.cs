namespace WebDriverBiDi.Firefox.WebExtension;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;

public class ListExtensionsCommandParametersTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCommandName()
    {
        ListExtensionsCommandParameters properties = new();
        Assert.Equal("webExtension.moz:listExtensions", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        ListExtensionsCommandParameters properties = new();
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Empty(serialized);
    }
}
