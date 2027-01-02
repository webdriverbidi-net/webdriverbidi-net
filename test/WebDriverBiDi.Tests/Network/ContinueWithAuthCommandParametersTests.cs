namespace WebDriverBiDi.Network;

using System.Text.Json;
using Newtonsoft.Json.Linq;

public class ContinueWithAuthCommandParametersTests
{
    [Fact]
    public void TestCommandName()
    {
        ContinueWithAuthCommandParameters credentialsParameters = new ContinueWithAuthCredentialsCommandParameters("requestId", new AuthCredentials("myUserName", "myPassword"));
        Assert.Equal("network.continueWithAuth", credentialsParameters.MethodName);
        ContinueWithAuthCommandParameters noCredentialsParameters = new ContinueWithAuthNoCredentialsCommandParameters("requestId", ContinueWithAuthNoCredentialsAction.Default);
        Assert.Equal("network.continueWithAuth", noCredentialsParameters.MethodName);
    }

    [Theory]
    [InlineData(ContinueWithAuthNoCredentialsAction.Default, "default")]
    [InlineData(ContinueWithAuthNoCredentialsAction.Cancel, "cancel")]
    public void TestCanSerializeNoCredentialsParameters(ContinueWithAuthNoCredentialsAction noCredentialsAction, string expected)
    {
        ContinueWithAuthNoCredentialsCommandParameters properties = new("requestId", noCredentialsAction);
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);

        Assert.Equal(2, serialized.Count);
        Assert.True(serialized.ContainsKey("request"));
        JToken? request = serialized["request"];
        Assert.NotNull(request);
        Assert.Equal(JTokenType.String, request.Type);
        Assert.Equal("requestId", request.Value<string>());

        Assert.True(serialized.ContainsKey("action"));
        JToken? action = serialized["action"];
        Assert.NotNull(action);
        Assert.Equal(JTokenType.String, action.Type);
        Assert.Equal(expected, action.Value<string>());
    }

    [Fact]
    public void TestCanSerializeCredentialsParameters()
    {
        ContinueWithAuthCredentialsCommandParameters properties = new("requestId", new AuthCredentials("myUserName", "myPassword"));
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);

        Assert.Equal(3, serialized.Count);
        Assert.True(serialized.ContainsKey("request"));
        JToken? request = serialized["request"];
        Assert.NotNull(request);
        Assert.Equal(JTokenType.String, request.Type);
        Assert.Equal("requestId", request.Value<string>());

        Assert.True(serialized.ContainsKey("action"));
        JToken? action = serialized["action"];
        Assert.NotNull(action);
        Assert.Equal(JTokenType.String, action.Type);
        Assert.Equal("provideCredentials", action.Value<string>());

        Assert.True(serialized.ContainsKey("credentials"));
        JToken? credentialsToken = serialized["credentials"];
        Assert.NotNull(credentialsToken);
        Assert.Equal(JTokenType.Object, credentialsToken.Type);
        JObject? credentialsObject = credentialsToken as JObject;
        Assert.NotNull(credentialsObject);
        Assert.Equal(3, credentialsObject.Count);
        Assert.True(credentialsObject.ContainsKey("type"));
        JToken? credType = credentialsObject["type"];
        Assert.NotNull(credType);
        Assert.Equal(JTokenType.String, credType.Type);
        Assert.Equal("password", credType.Value<string>());
        Assert.True(credentialsObject.ContainsKey("username"));
        JToken? username = credentialsObject["username"];
        Assert.NotNull(username);
        Assert.Equal(JTokenType.String, username.Type);
        Assert.Equal("myUserName", username.Value<string>());
        Assert.True(credentialsObject.ContainsKey("password"));
        JToken? password = credentialsObject["password"];
        Assert.NotNull(password);
        Assert.Equal(JTokenType.String, password.Type);
        Assert.Equal("myPassword", password.Value<string>());
    }

    [Fact]
    public void TestCanModifyPropertiesInNoCredentialsParameters()
    {
        ContinueWithAuthNoCredentialsCommandParameters properties = new("requestId", ContinueWithAuthNoCredentialsAction.Default)
        {
            RequestId = "otherRequestId",
            Action = ContinueWithAuthNoCredentialsAction.Cancel,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);

        Assert.Equal(2, serialized.Count);
        Assert.True(serialized.ContainsKey("request"));
        JToken? request = serialized["request"];
        Assert.NotNull(request);
        Assert.Equal(JTokenType.String, request.Type);
        Assert.Equal("otherRequestId", request.Value<string>());

        Assert.True(serialized.ContainsKey("action"));
        JToken? action = serialized["action"];
        Assert.NotNull(action);
        Assert.Equal(JTokenType.String, action.Type);
        Assert.Equal("cancel", action.Value<string>());
    }

    [Fact]
    public void TestCanModifyPropertiesInCredentialsParameters()
    {
        ContinueWithAuthCredentialsCommandParameters properties = new("requestId", new AuthCredentials("myUserName", "myPassword"))
        {
            RequestId = "otherRequestId",
            Credentials = new AuthCredentials("otherUserName", "otherPassword"),
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);

        Assert.Equal(3, serialized.Count);
        Assert.True(serialized.ContainsKey("request"));
        JToken? request = serialized["request"];
        Assert.NotNull(request);
        Assert.Equal(JTokenType.String, request.Type);
        Assert.Equal("otherRequestId", request.Value<string>());

        Assert.True(serialized.ContainsKey("action"));
        JToken? action = serialized["action"];
        Assert.NotNull(action);
        Assert.Equal(JTokenType.String, action.Type);
        Assert.Equal("provideCredentials", action.Value<string>());

        Assert.True(serialized.ContainsKey("credentials"));
        JToken? credentialsToken = serialized["credentials"];
        Assert.NotNull(credentialsToken);
        Assert.Equal(JTokenType.Object, credentialsToken.Type);
        JObject? credentialsObject = credentialsToken as JObject;
        Assert.NotNull(credentialsObject);
        Assert.Equal(3, credentialsObject.Count);
        Assert.True(credentialsObject.ContainsKey("type"));
        JToken? credType = credentialsObject["type"];
        Assert.NotNull(credType);
        Assert.Equal(JTokenType.String, credType.Type);
        Assert.Equal("password", credType.Value<string>());
        Assert.True(credentialsObject.ContainsKey("username"));
        JToken? username = credentialsObject["username"];
        Assert.NotNull(username);
        Assert.Equal(JTokenType.String, username.Type);
        Assert.Equal("otherUserName", username.Value<string>());
        Assert.True(credentialsObject.ContainsKey("password"));
        JToken? password = credentialsObject["password"];
        Assert.NotNull(password);
        Assert.Equal(JTokenType.String, password.Type);
        Assert.Equal("otherPassword", password.Value<string>());
    }
}
