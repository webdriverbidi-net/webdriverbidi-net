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
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("events"));
        JArray? events = serialized["events"] as JArray;
        Assert.NotNull(events);
        Assert.Empty(events);
    }

    [Fact]
    public void TestSendsBothScopesForRemoteEndToReject()
    {
        SubscribeCommandParameters properties = new("some.event")
        {
            BrowsingContextIds = { "myContext" },
            UserContextIds = { "myUserContext" },
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("events"));
        JArray? events = serialized["events"] as JArray;
        Assert.NotNull(events);
        Assert.Single(events);
        Assert.Equal(JTokenType.String, events[0].Type);
        Assert.Equal("some.event", events[0].Value<string>());

        Assert.True(serialized.ContainsKey("contexts"));
        JArray? contexts = serialized["contexts"] as JArray;
        Assert.NotNull(contexts);
        Assert.Single(contexts);
        Assert.Equal(JTokenType.String, contexts[0].Type);
        Assert.Equal("myContext", contexts[0].Value<string>());

        Assert.True(serialized.ContainsKey("userContexts"));
        JArray? userContexts = serialized["userContexts"] as JArray;
        Assert.NotNull(userContexts);
        Assert.Single(userContexts);
        Assert.Equal(JTokenType.String, userContexts[0].Type);
        Assert.Equal("myUserContext", userContexts[0].Value<string>());
    }

    [Fact]
    public void TestCanConstructWithAdditionalEventNames()
    {
        SubscribeCommandParameters properties = new("some.event", "some.otherEvent", "third.event");
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("events"));
        JArray? events = serialized["events"] as JArray;
        Assert.NotNull(events);
        Assert.Equal(3, events.Count);
        Assert.Equal(JTokenType.String, events[0].Type);
        Assert.Equal("some.event", events[0].Value<string>());
        Assert.Equal(JTokenType.String, events[1].Type);
        Assert.Equal("some.otherEvent", events[1].Value<string>());
        Assert.Equal(JTokenType.String, events[2].Type);
        Assert.Equal("third.event", events[2].Value<string>());
    }

    [Fact]
    public void TestCanConstructFromAnyEnumerable()
    {
        SubscribeCommandParameters properties = new(new[] { "event", "otherEvent" }.Select(name => $"some.{name}"));
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("events"));
        JArray? events = serialized["events"] as JArray;
        Assert.NotNull(events);
        Assert.Equal(2, events.Count);
        Assert.Equal(JTokenType.String, events[0].Type);
        Assert.Equal("some.event", events[0].Value<string>());
        Assert.Equal(JTokenType.String, events[1].Type);
        Assert.Equal("some.otherEvent", events[1].Value<string>());
    }
}
