namespace WebDriverBiDi.Browser;

using System.Text.Json;
using Newtonsoft.Json.Linq;

public class SetFileDialogBehaviorCommandParametersTests
{
    [Fact]
    public void TestCommandName()
    {
        SetFileDialogBehaviorCommandParameters properties = new();
        Assert.Equal("browser.setFileDialogBehavior", properties.MethodName);
    }

    [Fact]
    public void TestCanSerializeParameters()
    {
        SetFileDialogBehaviorCommandParameters properties = new();
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("fileDialogBehavior"));
        JToken? fileDialogBehavior = serialized["fileDialogBehavior"];
        Assert.NotNull(fileDialogBehavior);
        Assert.Equal(JTokenType.Null, fileDialogBehavior.Type);
    }

    [Fact]
    public void TestCanSerializeParametersWithContexts()
    {
        SetFileDialogBehaviorCommandParameters properties = new()
        {
            UserContextIds = { "myUserContext" },
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("fileDialogBehavior"));
        JToken? fileDialogBehavior = serialized["fileDialogBehavior"];
        Assert.NotNull(fileDialogBehavior);
        Assert.Equal(JTokenType.Null, fileDialogBehavior.Type);

        Assert.True(serialized.ContainsKey("userContexts"));
        JToken? userContexts = serialized["userContexts"];
        Assert.NotNull(userContexts);
        Assert.Equal(JTokenType.Array, userContexts.Type);
        JArray? contextsArray = serialized["userContexts"] as JArray;

        Assert.NotNull(contextsArray);
        Assert.Single(contextsArray);
        Assert.Equal(JTokenType.String, contextsArray[0].Type);
        Assert.Equal("myUserContext", contextsArray[0].Value<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithAcceptingFileDialogs()
    {
        SetFileDialogBehaviorCommandParameters properties = new()
        {
            FileDialogBehavior = new FileDialogBehaviorAccept("/path/to/file.txt"),
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("fileDialogBehavior"));
        JToken? fileDialogBehavior = serialized["fileDialogBehavior"];
        Assert.NotNull(fileDialogBehavior);
        Assert.Equal(JTokenType.Object, fileDialogBehavior.Type);

        JObject? behaviorObject = serialized["fileDialogBehavior"] as JObject;
        Assert.NotNull(behaviorObject);
        Assert.Equal(2, behaviorObject.Count);

        Assert.True(behaviorObject.ContainsKey("type"));
        JToken? type = behaviorObject["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("accept", type.Value<string>());

        Assert.True(behaviorObject.ContainsKey("paths"));
        JArray? paths = behaviorObject["paths"] as JArray;
        Assert.NotNull(paths);
        Assert.Single(paths);
        Assert.Equal(JTokenType.String, paths[0].Type);
        Assert.Equal("/path/to/file.txt", paths[0].Value<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithAcceptingFileDialogsWithMultiplePaths()
    {
        SetFileDialogBehaviorCommandParameters properties = new()
        {
            FileDialogBehavior = new FileDialogBehaviorAccept("/path/to/file.txt", "/path/to/second.txt", "/path/to/third.txt"),
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("fileDialogBehavior"));
        JToken? fileDialogBehavior = serialized["fileDialogBehavior"];
        Assert.NotNull(fileDialogBehavior);
        Assert.Equal(JTokenType.Object, fileDialogBehavior.Type);

        JObject? behaviorObject = serialized["fileDialogBehavior"] as JObject;
        Assert.NotNull(behaviorObject);
        Assert.Equal(2, behaviorObject.Count);

        Assert.True(behaviorObject.ContainsKey("type"));
        JToken? type = behaviorObject["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("accept", type.Value<string>());

        Assert.True(behaviorObject.ContainsKey("paths"));
        JArray? paths = behaviorObject["paths"] as JArray;
        Assert.NotNull(paths);
        Assert.Equal(3, paths.Count);
        Assert.Equal(JTokenType.String, paths[0].Type);
        Assert.Equal("/path/to/file.txt", paths[0].Value<string>());
        Assert.Equal(JTokenType.String, paths[1].Type);
        Assert.Equal("/path/to/second.txt", paths[1].Value<string>());
        Assert.Equal(JTokenType.String, paths[2].Type);
        Assert.Equal("/path/to/third.txt", paths[2].Value<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithAcceptingFileDialogsWithUserContexts()
    {
        SetFileDialogBehaviorCommandParameters properties = new()
        {
            FileDialogBehavior = new FileDialogBehaviorAccept("/path/to/file.txt"),
            UserContextIds = { "myUserContext" },
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("fileDialogBehavior"));
        JToken? fileDialogBehavior = serialized["fileDialogBehavior"];
        Assert.NotNull(fileDialogBehavior);
        Assert.Equal(JTokenType.Object, fileDialogBehavior.Type);

        JObject? behaviorObject = serialized["fileDialogBehavior"] as JObject;
        Assert.NotNull(behaviorObject);
        Assert.Equal(2, behaviorObject.Count);

        Assert.True(behaviorObject.ContainsKey("type"));
        JToken? type = behaviorObject["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("accept", type.Value<string>());

        Assert.True(behaviorObject.ContainsKey("paths"));
        JArray? paths = behaviorObject["paths"] as JArray;
        Assert.NotNull(paths);
        Assert.Single(paths);
        Assert.Equal(JTokenType.String, paths[0].Type);
        Assert.Equal("/path/to/file.txt", paths[0].Value<string>());

        Assert.True(serialized.ContainsKey("userContexts"));
        JToken? userContexts = serialized["userContexts"];
        Assert.NotNull(userContexts);
        Assert.Equal(JTokenType.Array, userContexts.Type);

        JArray? contextsArray = userContexts as JArray;
        Assert.NotNull(contextsArray);
        Assert.Single(contextsArray);
        Assert.Equal(JTokenType.String, contextsArray[0].Type);
        Assert.Equal("myUserContext", contextsArray[0].Value<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithDismissingFileDialogs()
    {
        SetFileDialogBehaviorCommandParameters properties = new()
        {
            FileDialogBehavior = new FileDialogBehaviorDismiss()
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Single(serialized);

        Assert.True(serialized.ContainsKey("fileDialogBehavior"));
        JToken? fileDialogBehavior = serialized["fileDialogBehavior"];
        Assert.NotNull(fileDialogBehavior);
        Assert.Equal(JTokenType.Object, fileDialogBehavior.Type);

        JObject? behaviorObject = serialized["fileDialogBehavior"] as JObject;
        Assert.NotNull(behaviorObject);
        Assert.Single(behaviorObject);

        Assert.True(behaviorObject.ContainsKey("type"));
        JToken? type = behaviorObject["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("dismiss", type.Value<string>());
    }

    [Fact]
    public void TestCanSerializeParametersWithDismissingFileDialogsWithUserContexts()
    {
        SetFileDialogBehaviorCommandParameters properties = new()
        {
            FileDialogBehavior = new FileDialogBehaviorDismiss(),
            UserContextIds = { "myUserContext" },
        };
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("fileDialogBehavior"));
        JToken? fileDialogBehavior = serialized["fileDialogBehavior"];
        Assert.NotNull(fileDialogBehavior);
        Assert.Equal(JTokenType.Object, fileDialogBehavior.Type);

        JObject? behaviorObject = serialized["fileDialogBehavior"] as JObject;
        Assert.NotNull(behaviorObject);
        Assert.Single(behaviorObject);

        Assert.True(behaviorObject.ContainsKey("type"));
        JToken? type = behaviorObject["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("dismiss", type.Value<string>());

        Assert.True(serialized.ContainsKey("userContexts"));
        JToken? userContexts = serialized["userContexts"];
        Assert.NotNull(userContexts);
        Assert.Equal(JTokenType.Array, userContexts.Type);

        JArray? contextsArray = userContexts as JArray;
        Assert.NotNull(contextsArray);
        Assert.Single(contextsArray);
        Assert.Equal(JTokenType.String, contextsArray[0].Type);
        Assert.Equal("myUserContext", contextsArray[0].Value<string>());
    }

    [Fact]
    public void TestCanGetResetParameters()
    {
        SetFileDialogBehaviorCommandParameters properties = SetFileDialogBehaviorCommandParameters.ResetFileDialogBehavior;
        Assert.NotNull(properties);

        Assert.Null(properties.FileDialogBehavior);
        Assert.Empty(properties.UserContextIds);
    }

    [Fact]
    public void TestResetParametersPropertyReturnsNewInstance()
    {
        SetFileDialogBehaviorCommandParameters firstInstance = SetFileDialogBehaviorCommandParameters.ResetFileDialogBehavior;
        SetFileDialogBehaviorCommandParameters secondInstance = SetFileDialogBehaviorCommandParameters.ResetFileDialogBehavior;
        Assert.NotSame(secondInstance, firstInstance);
    }

    [Fact]
    public void TestCanConstructAcceptBehaviorWithListOfPaths()
    {
        FileDialogBehaviorAccept properties = new(["/path/to/file.txt", "/path/to/second.txt"]);
        string json = JsonSerializer.Serialize(properties);
        JObject serialized = JObject.Parse(json);
        Assert.Equal(2, serialized.Count);

        Assert.True(serialized.ContainsKey("type"));
        JToken? type = serialized["type"];
        Assert.NotNull(type);
        Assert.Equal(JTokenType.String, type.Type);
        Assert.Equal("accept", type.Value<string>());

        Assert.True(serialized.ContainsKey("paths"));
        JArray? paths = serialized["paths"] as JArray;
        Assert.NotNull(paths);
        Assert.Equal(2, paths.Count);
        Assert.Equal(JTokenType.String, paths[0].Type);
        Assert.Equal("/path/to/file.txt", paths[0].Value<string>());
        Assert.Equal(JTokenType.String, paths[1].Type);
        Assert.Equal("/path/to/second.txt", paths[1].Value<string>());
    }
}
