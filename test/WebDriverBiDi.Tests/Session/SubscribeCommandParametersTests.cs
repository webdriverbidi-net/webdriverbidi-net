namespace WebDriverBiDi.Session;

using System.Text.Json;
using Newtonsoft.Json.Linq;

public class SubscribeCommandParametersTests
{
    [Fact]
    public void TestCommandName()
    {
        SubscribeCommandParameters properties = new(["my.event"]);
        Assert.Equal("session.subscribe", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParametersWithASingleEvent()
    {
        SubscribeCommandParameters properties = new("some.event");
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("events"));
        JToken? eventsToken = serialized["events"];
        Assert.NotNull(eventsToken);
        Assert.Equal(JTokenType.Array, eventsToken.Type);
        Assert.Single(eventsToken);
        Assert.Equal("some.event", eventsToken[0]!.Value<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithEvents()
    {
        SubscribeCommandParameters properties = new(["some.event"]);
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("events"));
        JToken? eventsToken = serialized["events"];
        Assert.NotNull(eventsToken);
        Assert.Equal(JTokenType.Array, eventsToken.Type);
        Assert.Single(eventsToken);
        Assert.Equal("some.event", eventsToken[0]!.Value<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithBrowsingContextData()
    {
        SubscribeCommandParameters properties = new(["some.event"]);
        properties.BrowsingContextIds.Add("myContext");
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("events"));
        JToken? eventsToken = serialized["events"];
        Assert.NotNull(eventsToken);
        Assert.Equal(JTokenType.Array, eventsToken.Type);
        Assert.Single(eventsToken);
        Assert.Equal("some.event", eventsToken[0]!.Value<string>());

        Assert.True(serialized.ContainsKey("contexts"));
        JToken? contextsToken = serialized["contexts"];
        Assert.NotNull(contextsToken);
        Assert.Equal(JTokenType.Array, contextsToken.Type);
        Assert.Single(contextsToken);
        Assert.Equal("myContext", contextsToken[0]!.Value<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithUserContextData()
    {
        SubscribeCommandParameters properties = new(["some.event"]);
        properties.UserContextIds.Add("myUserContext");
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("events"));
        JToken? eventsToken = serialized["events"];
        Assert.NotNull(eventsToken);
        Assert.Equal(JTokenType.Array, eventsToken.Type);
        Assert.Single(eventsToken);
        Assert.Equal("some.event", eventsToken[0]!.Value<string>());

        Assert.True(serialized.ContainsKey("userContexts"));
        JToken? userContextsToken = serialized["userContexts"];
        Assert.NotNull(userContextsToken);
        Assert.Equal(JTokenType.Array, userContextsToken.Type);
        Assert.Single(userContextsToken);
        Assert.Equal("myUserContext", userContextsToken[0]!.Value<string>());
    }

    [Fact]
    public void TestSendsEmptyEventListForRemoteEndToReject()
    {
        SubscribeCommandParameters properties = new(Array.Empty<string>());
        Assert.Equal("""{"events":[]}""", JsonSerializer.Serialize(properties));
    }

    [Fact]
    public void TestSendsBothScopesForRemoteEndToReject()
    {
        SubscribeCommandParameters properties = new("some.event")
        {
            BrowsingContextIds = { "myContext" },
            UserContextIds = { "myUserContext" },
        };
        Assert.Equal("""{"events":["some.event"],"contexts":["myContext"],"userContexts":["myUserContext"]}""", JsonSerializer.Serialize(properties));
    }

    [Fact]
    public void TestCanConstructWithAdditionalEventNames()
    {
        SubscribeCommandParameters properties = new("some.event", "some.otherEvent", "third.event");
        Assert.Equal("""{"events":["some.event","some.otherEvent","third.event"]}""", JsonSerializer.Serialize(properties));
    }

    [Fact]
    public void TestCanConstructFromAnyEnumerable()
    {
        SubscribeCommandParameters properties = new(new[] { "event", "otherEvent" }.Select(name => $"some.{name}"));
        Assert.Equal("""{"events":["some.event","some.otherEvent"]}""", JsonSerializer.Serialize(properties));
    }
}
