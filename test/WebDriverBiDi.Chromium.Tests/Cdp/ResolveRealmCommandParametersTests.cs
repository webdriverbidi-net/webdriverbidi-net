namespace WebDriverBiDi.Chromium.Cdp;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;

public class ResolveRealmCommandParametersTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCommandName()
    {
        ResolveRealmCommandParameters properties = new("myRealm");
        Assert.Equal("goog:cdp.resolveRealm", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        ResolveRealmCommandParameters properties = new("myRealm");
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("realm"));
        JToken? realm = serialized["realm"];
        Assert.NotNull(realm);
        Assert.Equal(JTokenType.String, realm.Type);
        Assert.Equal("myRealm", realm.Value<string>());
    }
}
