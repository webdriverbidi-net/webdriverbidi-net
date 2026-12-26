namespace WebDriverBiDi.Chromium.Cdp;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Newtonsoft.Json.Linq;

public class SendCommandCommandParametersTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [Fact]
    public void TestCommandName()
    {
        SendCommandCommandParameters properties = new("Browser.getVersion");
        Assert.Equal("goog:cdp.sendCommand", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        SendCommandCommandParameters properties = new("Browser.getVersion");
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("method"));
        JToken? method = serialized["method"];
        Assert.NotNull(method);
        Assert.Equal(JTokenType.String, method.Type);
        Assert.Equal("Browser.getVersion", method.Value<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithSession()
    {
        SendCommandCommandParameters properties = new("Browser.getVersion") { SessionId = "mySession" };
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("method"));
        JToken? method = serialized["method"];
        Assert.NotNull(method);
        Assert.Equal(JTokenType.String, method.Type);
        Assert.Equal("Browser.getVersion", method.Value<string>());

        Assert.True(serialized.ContainsKey("session"));
        JToken? session = serialized["session"];
        Assert.NotNull(session);
        Assert.Equal(JTokenType.String, session.Type);
        Assert.Equal("mySession", session.Value<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithCdpParameters()
    {
        SendCommandCommandParameters properties = new("Domain.method");
        properties.CdpParameters["text"] = "value";
        properties.CdpParameters["number"] = 4;
        properties.CdpParameters["nested"] = new Dictionary<string, object?> { ["flag"] = true };
        string json = JsonSerializer.Serialize(properties, this.options);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("method"));
        JToken? method = serialized["method"];
        Assert.NotNull(method);
        Assert.Equal(JTokenType.String, method.Type);
        Assert.Equal("Domain.method", method.Value<string>());

        Assert.True(serialized.ContainsKey("params"));
        JObject? cdpParameters = serialized["params"] as JObject;
        Assert.NotNull(cdpParameters);
        Assert.Equal(3, cdpParameters.Count);

        Assert.True(cdpParameters.ContainsKey("text"));
        JToken? text = cdpParameters["text"];
        Assert.NotNull(text);
        Assert.Equal(JTokenType.String, text.Type);
        Assert.Equal("value", text.Value<string>());

        Assert.True(cdpParameters.ContainsKey("number"));
        JToken? number = cdpParameters["number"];
        Assert.NotNull(number);
        Assert.Equal(JTokenType.Integer, number.Type);
        Assert.Equal(4UL, number.Value<ulong>());

        Assert.True(cdpParameters.ContainsKey("nested"));
        JObject? nested = cdpParameters["nested"] as JObject;
        Assert.NotNull(nested);
        Assert.Single(nested);

        Assert.True(nested.ContainsKey("flag"));
        JToken? flag = nested["flag"];
        Assert.NotNull(flag);
        Assert.Equal(JTokenType.Boolean, flag.Type);
        Assert.True(flag.Value<bool>());
    }
}
