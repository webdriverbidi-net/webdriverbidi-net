namespace WebDriverBiDi.Input;

using System.Text.Json;
using Newtonsoft.Json.Linq;
using WebDriverBiDi.Script;

public class ScrollIntoViewActionTests
{
    [Fact]
    public void TestCanSerializeParameters()
    {
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        ScrollIntoViewAction properties = new(sharedRef);
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("scrollIntoView", type.Value<string>());

        Assert.True(serialized.ContainsKey("element"));
        JToken? elementToken = serialized["element"];
        Assert.NotNull(elementToken);
        Assert.Equal(JTokenType.Object, elementToken.Type);
        JObject? element = elementToken.Value<JObject>();
        Assert.NotNull(element);

        Assert.True(element.ContainsKey("element"));
        JToken? elementOriginToken = element["element"];
        Assert.NotNull(elementOriginToken);
        Assert.Equal(JTokenType.Object, elementOriginToken.Type);
        JObject? elementOrigin = elementOriginToken.Value<JObject>();
        Assert.NotNull(elementOrigin);
        Assert.True(elementOrigin.ContainsKey("sharedId"));
        JToken? serializedElementRefToken = elementOrigin["sharedId"];
        Assert.NotNull(serializedElementRefToken);
        Assert.Equal("mySharedId", serializedElementRefToken.Value<string>());
    }

    [Fact]
    public void TestCanSerializeWithOptionalParameters()
    {
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        ScrollIntoViewAction properties = new(sharedRef)
        {
            OnlyIfNecessary = true,
            Block = ScrollIntoViewAlignment.Nearest,
            Inline = ScrollIntoViewAlignment.Center,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(5, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("scrollIntoView", type.Value<string>());

        Assert.True(serialized.ContainsKey("element"));
        JToken? elementToken = serialized["element"];
        Assert.NotNull(elementToken);
        Assert.Equal(JTokenType.Object, elementToken.Type);
        JObject? element = elementToken.Value<JObject>();
        Assert.NotNull(element);

        Assert.True(element.ContainsKey("element"));
        JToken? elementOriginToken = element["element"];
        Assert.NotNull(elementOriginToken);
        Assert.Equal(JTokenType.Object, elementOriginToken.Type);
        JObject? elementOrigin = elementOriginToken.Value<JObject>();
        Assert.NotNull(elementOrigin);
        Assert.True(elementOrigin.ContainsKey("sharedId"));
        JToken? serializedElementRefToken = elementOrigin["sharedId"];
        Assert.NotNull(serializedElementRefToken);
        Assert.Equal("mySharedId", serializedElementRefToken.Value<string>());

        Assert.True(serialized.ContainsKey("onlyIfNecessary"));
        JToken? onlyIfNecessaryToken = serialized["onlyIfNecessary"];
        Assert.NotNull(onlyIfNecessaryToken);
        Assert.Equal(JTokenType.Boolean, onlyIfNecessaryToken.Type);
        Assert.True(onlyIfNecessaryToken.Value<bool>());

        Assert.True(serialized.ContainsKey("block"));
        JToken? blockAlignmentToken = serialized["block"];
        Assert.NotNull(blockAlignmentToken);
        Assert.Equal(JTokenType.String, blockAlignmentToken.Type);
        Assert.Equal("nearest", blockAlignmentToken.Value<string>());

        Assert.True(serialized.ContainsKey("inline"));
        JToken? inlineAlignmentToken = serialized["inline"];
        Assert.NotNull(inlineAlignmentToken);
        Assert.Equal(JTokenType.String, inlineAlignmentToken.Type);
        Assert.Equal("center", inlineAlignmentToken.Value<string>());
    }

    [Fact]
    public void TestSettingElementOrigin()
    {
        ElementOrigin initialSharedRef = new(new SharedReference("myInitialSharedId"));
        ScrollIntoViewAction properties = new(initialSharedRef);
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        properties.Element = sharedRef;
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("scrollIntoView", type.Value<string>());

        Assert.True(serialized.ContainsKey("element"));
        JToken? elementToken = serialized["element"];
        Assert.NotNull(elementToken);
        Assert.Equal(JTokenType.Object, elementToken.Type);
        JObject? element = elementToken.Value<JObject>();
        Assert.NotNull(element);

        Assert.True(element.ContainsKey("element"));
        JToken? elementOriginToken = element["element"];
        Assert.NotNull(elementOriginToken);
        Assert.Equal(JTokenType.Object, elementOriginToken.Type);
        JObject? elementOrigin = elementOriginToken.Value<JObject>();
        Assert.NotNull(elementOrigin);
        Assert.True(elementOrigin.ContainsKey("sharedId"));
        JToken? serializedElementRefToken = elementOrigin["sharedId"];
        Assert.NotNull(serializedElementRefToken);
        Assert.Equal("mySharedId", serializedElementRefToken.Value<string>());
    }

    [Fact]
    public void TestCanSerializeWithOnlyIfNecessaryTrue()
    {
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        ScrollIntoViewAction properties = new(sharedRef)
        {
            OnlyIfNecessary = true,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("scrollIntoView", type.Value<string>());

        Assert.True(serialized.ContainsKey("element"));
        JToken? elementToken = serialized["element"];
        Assert.NotNull(elementToken);
        Assert.Equal(JTokenType.Object, elementToken.Type);
        JObject? element = elementToken.Value<JObject>();
        Assert.NotNull(element);

        Assert.True(element.ContainsKey("element"));
        JToken? elementOriginToken = element["element"];
        Assert.NotNull(elementOriginToken);
        Assert.Equal(JTokenType.Object, elementOriginToken.Type);
        JObject? elementOrigin = elementOriginToken.Value<JObject>();
        Assert.NotNull(elementOrigin);
        Assert.True(elementOrigin.ContainsKey("sharedId"));
        JToken? serializedElementRefToken = elementOrigin["sharedId"];
        Assert.NotNull(serializedElementRefToken);
        Assert.Equal("mySharedId", serializedElementRefToken.Value<string>());

        Assert.True(serialized.ContainsKey("onlyIfNecessary"));
        JToken? onlyIfNecessaryToken = serialized["onlyIfNecessary"];
        Assert.NotNull(onlyIfNecessaryToken);
        Assert.Equal(JTokenType.Boolean, onlyIfNecessaryToken.Type);
        Assert.True(onlyIfNecessaryToken.Value<bool>());
    }

    [Fact]
    public void TestCanSerializeWithOnlyIfNecessaryFalse()
    {
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        ScrollIntoViewAction properties = new(sharedRef)
        {
            OnlyIfNecessary = false,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("scrollIntoView", type.Value<string>());

        Assert.True(serialized.ContainsKey("element"));
        JToken? elementToken = serialized["element"];
        Assert.NotNull(elementToken);
        Assert.Equal(JTokenType.Object, elementToken.Type);
        JObject? element = elementToken.Value<JObject>();
        Assert.NotNull(element);

        Assert.True(element.ContainsKey("element"));
        JToken? elementOriginToken = element["element"];
        Assert.NotNull(elementOriginToken);
        Assert.Equal(JTokenType.Object, elementOriginToken.Type);
        JObject? elementOrigin = elementOriginToken.Value<JObject>();
        Assert.NotNull(elementOrigin);
        Assert.True(elementOrigin.ContainsKey("sharedId"));
        JToken? serializedElementRefToken = elementOrigin["sharedId"];
        Assert.NotNull(serializedElementRefToken);
        Assert.Equal("mySharedId", serializedElementRefToken.Value<string>());

        Assert.True(serialized.ContainsKey("onlyIfNecessary"));
        JToken? onlyIfNecessaryToken = serialized["onlyIfNecessary"];
        Assert.NotNull(onlyIfNecessaryToken);
        Assert.Equal(JTokenType.Boolean, onlyIfNecessaryToken.Type);
        Assert.False(onlyIfNecessaryToken.Value<bool>());
    }

    [Fact]
    public void TestCanSerializeWithBlockStart()
    {
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        ScrollIntoViewAction properties = new(sharedRef)
        {
            Block = ScrollIntoViewAlignment.Start,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("scrollIntoView", type.Value<string>());

        Assert.True(serialized.ContainsKey("element"));
        JToken? elementToken = serialized["element"];
        Assert.NotNull(elementToken);
        Assert.Equal(JTokenType.Object, elementToken.Type);
        JObject? element = elementToken.Value<JObject>();
        Assert.NotNull(element);

        Assert.True(element.ContainsKey("element"));
        JToken? elementOriginToken = element["element"];
        Assert.NotNull(elementOriginToken);
        Assert.Equal(JTokenType.Object, elementOriginToken.Type);
        JObject? elementOrigin = elementOriginToken.Value<JObject>();
        Assert.NotNull(elementOrigin);
        Assert.True(elementOrigin.ContainsKey("sharedId"));
        JToken? serializedElementRefToken = elementOrigin["sharedId"];
        Assert.NotNull(serializedElementRefToken);
        Assert.Equal("mySharedId", serializedElementRefToken.Value<string>());

        Assert.True(serialized.ContainsKey("block"));
        JToken? blockAlignmentToken = serialized["block"];
        Assert.NotNull(blockAlignmentToken);
        Assert.Equal(JTokenType.String, blockAlignmentToken.Type);
        Assert.Equal("start", blockAlignmentToken.Value<string>());
    }

    [Fact]
    public void TestCanSerializeWithBlockEnd()
    {
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        ScrollIntoViewAction properties = new(sharedRef)
        {
            Block = ScrollIntoViewAlignment.End,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("scrollIntoView", type.Value<string>());

        Assert.True(serialized.ContainsKey("element"));
        JToken? elementToken = serialized["element"];
        Assert.NotNull(elementToken);
        Assert.Equal(JTokenType.Object, elementToken.Type);
        JObject? element = elementToken.Value<JObject>();
        Assert.NotNull(element);

        Assert.True(element.ContainsKey("element"));
        JToken? elementOriginToken = element["element"];
        Assert.NotNull(elementOriginToken);
        Assert.Equal(JTokenType.Object, elementOriginToken.Type);
        JObject? elementOrigin = elementOriginToken.Value<JObject>();
        Assert.NotNull(elementOrigin);
        Assert.True(elementOrigin.ContainsKey("sharedId"));
        JToken? serializedElementRefToken = elementOrigin["sharedId"];
        Assert.NotNull(serializedElementRefToken);
        Assert.Equal("mySharedId", serializedElementRefToken.Value<string>());

        Assert.True(serialized.ContainsKey("block"));
        JToken? blockAlignmentToken = serialized["block"];
        Assert.NotNull(blockAlignmentToken);
        Assert.Equal(JTokenType.String, blockAlignmentToken.Type);
        Assert.Equal("end", blockAlignmentToken.Value<string>());
    }

    [Fact]
    public void TestCanSerializeWithBlockCenter()
    {
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        ScrollIntoViewAction properties = new(sharedRef)
        {
            Block = ScrollIntoViewAlignment.Center,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("scrollIntoView", type.Value<string>());

        Assert.True(serialized.ContainsKey("element"));
        JToken? elementToken = serialized["element"];
        Assert.NotNull(elementToken);
        Assert.Equal(JTokenType.Object, elementToken.Type);
        JObject? element = elementToken.Value<JObject>();
        Assert.NotNull(element);

        Assert.True(element.ContainsKey("element"));
        JToken? elementOriginToken = element["element"];
        Assert.NotNull(elementOriginToken);
        Assert.Equal(JTokenType.Object, elementOriginToken.Type);
        JObject? elementOrigin = elementOriginToken.Value<JObject>();
        Assert.NotNull(elementOrigin);
        Assert.True(elementOrigin.ContainsKey("sharedId"));
        JToken? serializedElementRefToken = elementOrigin["sharedId"];
        Assert.NotNull(serializedElementRefToken);
        Assert.Equal("mySharedId", serializedElementRefToken.Value<string>());

        Assert.True(serialized.ContainsKey("block"));
        JToken? blockAlignmentToken = serialized["block"];
        Assert.NotNull(blockAlignmentToken);
        Assert.Equal(JTokenType.String, blockAlignmentToken.Type);
        Assert.Equal("center", blockAlignmentToken.Value<string>());
    }

    [Fact]
    public void TestCanSerializeWithBlockNearest()
    {
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        ScrollIntoViewAction properties = new(sharedRef)
        {
            Block = ScrollIntoViewAlignment.Nearest,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("scrollIntoView", type.Value<string>());

        Assert.True(serialized.ContainsKey("element"));
        JToken? elementToken = serialized["element"];
        Assert.NotNull(elementToken);
        Assert.Equal(JTokenType.Object, elementToken.Type);
        JObject? element = elementToken.Value<JObject>();
        Assert.NotNull(element);

        Assert.True(element.ContainsKey("element"));
        JToken? elementOriginToken = element["element"];
        Assert.NotNull(elementOriginToken);
        Assert.Equal(JTokenType.Object, elementOriginToken.Type);
        JObject? elementOrigin = elementOriginToken.Value<JObject>();
        Assert.NotNull(elementOrigin);
        Assert.True(elementOrigin.ContainsKey("sharedId"));
        JToken? serializedElementRefToken = elementOrigin["sharedId"];
        Assert.NotNull(serializedElementRefToken);
        Assert.Equal("mySharedId", serializedElementRefToken.Value<string>());

        Assert.True(serialized.ContainsKey("block"));
        JToken? blockAlignmentToken = serialized["block"];
        Assert.NotNull(blockAlignmentToken);
        Assert.Equal(JTokenType.String, blockAlignmentToken.Type);
        Assert.Equal("nearest", blockAlignmentToken.Value<string>());
    }

    [Fact]
    public void TestCanSerializeWithInlineStart()
    {
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        ScrollIntoViewAction properties = new(sharedRef)
        {
            Inline = ScrollIntoViewAlignment.Start,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("scrollIntoView", type.Value<string>());

        Assert.True(serialized.ContainsKey("element"));
        JToken? elementToken = serialized["element"];
        Assert.NotNull(elementToken);
        Assert.Equal(JTokenType.Object, elementToken.Type);
        JObject? element = elementToken.Value<JObject>();
        Assert.NotNull(element);

        Assert.True(element.ContainsKey("element"));
        JToken? elementOriginToken = element["element"];
        Assert.NotNull(elementOriginToken);
        Assert.Equal(JTokenType.Object, elementOriginToken.Type);
        JObject? elementOrigin = elementOriginToken.Value<JObject>();
        Assert.NotNull(elementOrigin);
        Assert.True(elementOrigin.ContainsKey("sharedId"));
        JToken? serializedElementRefToken = elementOrigin["sharedId"];
        Assert.NotNull(serializedElementRefToken);
        Assert.Equal("mySharedId", serializedElementRefToken.Value<string>());

        Assert.True(serialized.ContainsKey("inline"));
        JToken? inlineAlignmentToken = serialized["inline"];
        Assert.NotNull(inlineAlignmentToken);
        Assert.Equal(JTokenType.String, inlineAlignmentToken.Type);
        Assert.Equal("start", inlineAlignmentToken.Value<string>());
    }

    [Fact]
    public void TestCanSerializeWithInlineEnd()
    {
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        ScrollIntoViewAction properties = new(sharedRef)
        {
            Inline = ScrollIntoViewAlignment.End,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("scrollIntoView", type.Value<string>());

        Assert.True(serialized.ContainsKey("element"));
        JToken? elementToken = serialized["element"];
        Assert.NotNull(elementToken);
        Assert.Equal(JTokenType.Object, elementToken.Type);
        JObject? element = elementToken.Value<JObject>();
        Assert.NotNull(element);

        Assert.True(element.ContainsKey("element"));
        JToken? elementOriginToken = element["element"];
        Assert.NotNull(elementOriginToken);
        Assert.Equal(JTokenType.Object, elementOriginToken.Type);
        JObject? elementOrigin = elementOriginToken.Value<JObject>();
        Assert.NotNull(elementOrigin);
        Assert.True(elementOrigin.ContainsKey("sharedId"));
        JToken? serializedElementRefToken = elementOrigin["sharedId"];
        Assert.NotNull(serializedElementRefToken);
        Assert.Equal("mySharedId", serializedElementRefToken.Value<string>());

        Assert.True(serialized.ContainsKey("inline"));
        JToken? inlineAlignmentToken = serialized["inline"];
        Assert.NotNull(inlineAlignmentToken);
        Assert.Equal(JTokenType.String, inlineAlignmentToken.Type);
        Assert.Equal("end", inlineAlignmentToken.Value<string>());
    }

    [Fact]
    public void TestCanSerializeWithInlineCenter()
    {
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        ScrollIntoViewAction properties = new(sharedRef)
        {
            Inline = ScrollIntoViewAlignment.Center,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("scrollIntoView", type.Value<string>());

        Assert.True(serialized.ContainsKey("element"));
        JToken? elementToken = serialized["element"];
        Assert.NotNull(elementToken);
        Assert.Equal(JTokenType.Object, elementToken.Type);
        JObject? element = elementToken.Value<JObject>();
        Assert.NotNull(element);

        Assert.True(element.ContainsKey("element"));
        JToken? elementOriginToken = element["element"];
        Assert.NotNull(elementOriginToken);
        Assert.Equal(JTokenType.Object, elementOriginToken.Type);
        JObject? elementOrigin = elementOriginToken.Value<JObject>();
        Assert.NotNull(elementOrigin);
        Assert.True(elementOrigin.ContainsKey("sharedId"));
        JToken? serializedElementRefToken = elementOrigin["sharedId"];
        Assert.NotNull(serializedElementRefToken);
        Assert.Equal("mySharedId", serializedElementRefToken.Value<string>());

        Assert.True(serialized.ContainsKey("inline"));
        JToken? inlineAlignmentToken = serialized["inline"];
        Assert.NotNull(inlineAlignmentToken);
        Assert.Equal(JTokenType.String, inlineAlignmentToken.Type);
        Assert.Equal("center", inlineAlignmentToken.Value<string>());
    }

    [Fact]
    public void TestCanSerializeWithInlineNearest()
    {
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        ScrollIntoViewAction properties = new(sharedRef)
        {
            Inline = ScrollIntoViewAlignment.Nearest,
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(3, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("scrollIntoView", type.Value<string>());

        Assert.True(serialized.ContainsKey("element"));
        JToken? elementToken = serialized["element"];
        Assert.NotNull(elementToken);
        Assert.Equal(JTokenType.Object, elementToken.Type);
        JObject? element = elementToken.Value<JObject>();
        Assert.NotNull(element);

        Assert.True(element.ContainsKey("element"));
        JToken? elementOriginToken = element["element"];
        Assert.NotNull(elementOriginToken);
        Assert.Equal(JTokenType.Object, elementOriginToken.Type);
        JObject? elementOrigin = elementOriginToken.Value<JObject>();
        Assert.NotNull(elementOrigin);
        Assert.True(elementOrigin.ContainsKey("sharedId"));
        JToken? serializedElementRefToken = elementOrigin["sharedId"];
        Assert.NotNull(serializedElementRefToken);
        Assert.Equal("mySharedId", serializedElementRefToken.Value<string>());

        Assert.True(serialized.ContainsKey("inline"));
        JToken? inlineAlignmentToken = serialized["inline"];
        Assert.NotNull(inlineAlignmentToken);
        Assert.Equal(JTokenType.String, inlineAlignmentToken.Type);
        Assert.Equal("nearest", inlineAlignmentToken.Value<string>());
    }

    [Fact]
    public void TestCreateActionWithNullElementOriginThrows()
    {
        Assert.Contains("Element origin must not be null", Assert.ThrowsAny<ArgumentNullException>(() => new ScrollIntoViewAction(null!)).Message);
    }

    [Fact]
    public void TestSettingNullElementOriginThrows()
    {
        ElementOrigin sharedRef = new(new SharedReference("mySharedId"));
        ScrollIntoViewAction properties = new(sharedRef);
        Assert.Contains("Element origin must not be null", Assert.ThrowsAny<ArgumentNullException>(() => properties.Element = null!).Message);
    }
}
