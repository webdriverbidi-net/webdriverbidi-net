namespace WebDriverBiDi.Session;

using System.Text.Json;

public class UserPromptHandlerResultTests
{
    [Fact]
    public void TestCanDeserializeUserPromptHandlerResult()
    {
        string json = """
                      {
                        "browserName": "greatBrowser",
                        "browserVersion": "101.5b",
                        "platformName": "otherOS",
                        "userAgent": "WebDriverBidi.NET/1.0",
                        "acceptInsecureCerts": true,
                        "setWindowRect": true,
                        "unhandledPromptBehavior": {
                          "default": "accept",
                          "alert": "accept",
                          "confirm": "dismiss",
                          "prompt": "dismiss",
                          "beforeUnload": "ignore",
                          "file": "ignore"
                        }
                      }
                      """;
        CapabilitiesResult? result = JsonSerializer.Deserialize<CapabilitiesResult>(json);
        Assert.NotNull(result);
        UserPromptHandlerResult? handlerResult = result.UnhandledPromptBehavior;
        Assert.NotNull(handlerResult);

        Assert.Equal(UserPromptHandlerType.Accept, handlerResult.Default);
        Assert.Equal(UserPromptHandlerType.Accept, handlerResult.Alert);
        Assert.Equal(UserPromptHandlerType.Dismiss, handlerResult.Confirm);
        Assert.Equal(UserPromptHandlerType.Dismiss, handlerResult.Prompt);
        Assert.Equal(UserPromptHandlerType.Ignore, handlerResult.BeforeUnload);
        Assert.Equal(UserPromptHandlerType.Ignore, handlerResult.File);
    }

    [Fact]
    public void TestUserPromptHandlerResultCopySemantics()
    {
        string json = """
                      {
                        "browserName": "greatBrowser",
                        "browserVersion": "101.5b",
                        "platformName": "otherOS",
                        "userAgent": "WebDriverBidi.NET/1.0",
                        "acceptInsecureCerts": true,
                        "setWindowRect": true,
                        "unhandledPromptBehavior": {
                          "default": "accept",
                          "alert": "accept",
                          "confirm": "dismiss",
                          "prompt": "dismiss",
                          "beforeUnload": "ignore",
                          "file": "ignore"
                        }
                      }
                      """;
        CapabilitiesResult? result = JsonSerializer.Deserialize<CapabilitiesResult>(json);
        Assert.NotNull(result);
        UserPromptHandlerResult? handlerResult = result.UnhandledPromptBehavior;
        Assert.NotNull(handlerResult);
        UserPromptHandlerResult copy = handlerResult with { };
        Assert.Equal(handlerResult, copy);
    }

    [Fact]
    public void TestCanDeserialize()
    {
        string json = """
                      {
                      }
                      """;
        UserPromptHandlerResult? handler = JsonSerializer.Deserialize<UserPromptHandlerResult>(json);
        Assert.NotNull(handler);

        Assert.Null(handler.Default);
        Assert.Null(handler.Alert);
        Assert.Null(handler.Confirm);
        Assert.Null(handler.Prompt);
        Assert.Null(handler.BeforeUnload);
        Assert.Null(handler.File);
    }

    [Fact]
    public void TestCanDeserializeWithAllOptions()
    {
        string json = """
                      {
                        "default": "accept",
                        "alert": "accept",
                        "confirm": "dismiss",
                        "prompt": "dismiss",
                        "beforeUnload": "ignore",
                        "file": "ignore"
                      }
                      """;
        UserPromptHandlerResult? handler = JsonSerializer.Deserialize<UserPromptHandlerResult>(json);
        Assert.NotNull(handler);

        Assert.Equal(UserPromptHandlerType.Accept, handler.Default);
        Assert.Equal(UserPromptHandlerType.Accept, handler.Alert);
        Assert.Equal(UserPromptHandlerType.Dismiss, handler.Confirm);
        Assert.Equal(UserPromptHandlerType.Dismiss, handler.Prompt);
        Assert.Equal(UserPromptHandlerType.Ignore, handler.BeforeUnload);
        Assert.Equal(UserPromptHandlerType.Ignore, handler.File);
    }

    [Fact]
    public void TestCanDeserializeWithOnlyDefault()
    {
        string json = """
                      {
                        "default": "accept"
                      }
                      """;
        UserPromptHandlerResult? handler = JsonSerializer.Deserialize<UserPromptHandlerResult>(json);
        Assert.NotNull(handler);

        Assert.Equal(UserPromptHandlerType.Accept, handler.Default);
        Assert.Null(handler.Alert);
        Assert.Null(handler.Confirm);
        Assert.Null(handler.Prompt);
        Assert.Null(handler.BeforeUnload);
        Assert.Null(handler.File);
    }

    [Fact]
    public void TestCanDeserializeWithOnlyAlert()
    {
        string json = """
                      {
                        "alert": "accept"
                      }
                      """;
        UserPromptHandlerResult? handler = JsonSerializer.Deserialize<UserPromptHandlerResult>(json);
        Assert.NotNull(handler);

        Assert.Null(handler.Default);
        Assert.Equal(UserPromptHandlerType.Accept, handler.Alert);
        Assert.Null(handler.Confirm);
        Assert.Null(handler.Prompt);
        Assert.Null(handler.BeforeUnload);
        Assert.Null(handler.File);
    }

    [Fact]
    public void TestCanDeserializeWithOnlyConfirm()
    {
        string json = """
                      {
                        "confirm": "accept"
                      }
                      """;
        UserPromptHandlerResult? handler = JsonSerializer.Deserialize<UserPromptHandlerResult>(json);
        Assert.NotNull(handler);

        Assert.Null(handler.Default);
        Assert.Null(handler.Alert);
        Assert.Equal(UserPromptHandlerType.Accept, handler.Confirm);
        Assert.Null(handler.Prompt);
        Assert.Null(handler.BeforeUnload);
        Assert.Null(handler.File);
    }

    [Fact]
    public void TestCanDeserializeWithOnlyPrompt()
    {
        string json = """
                      {
                        "prompt": "accept"
                      }
                      """;
        UserPromptHandlerResult? handler = JsonSerializer.Deserialize<UserPromptHandlerResult>(json);
        Assert.NotNull(handler);

        Assert.Null(handler.Default);
        Assert.Null(handler.Alert);
        Assert.Null(handler.Confirm);
        Assert.Equal(UserPromptHandlerType.Accept, handler.Prompt);
        Assert.Null(handler.BeforeUnload);
        Assert.Null(handler.File);
    }

    [Fact]
    public void TestCanDeserializeWithOnlyBeforeUnload()
    {
        string json = """
                      {
                        "beforeUnload": "accept"
                      }
                      """;
        UserPromptHandlerResult? handler = JsonSerializer.Deserialize<UserPromptHandlerResult>(json);
        Assert.NotNull(handler);

        Assert.Null(handler.Default);
        Assert.Null(handler.Alert);
        Assert.Null(handler.Confirm);
        Assert.Null(handler.Prompt);
        Assert.Equal(UserPromptHandlerType.Accept, handler.BeforeUnload);
        Assert.Null(handler.File);
    }

    [Fact]
    public void TestCanDeserializeWithOnlyFile()
    {
        string json = """
                      {
                        "file": "accept"
                      }
                      """;
        UserPromptHandlerResult? handler = JsonSerializer.Deserialize<UserPromptHandlerResult>(json);
        Assert.NotNull(handler);

        Assert.Null(handler.Default);
        Assert.Null(handler.Alert);
        Assert.Null(handler.Confirm);
        Assert.Null(handler.Prompt);
        Assert.Null(handler.BeforeUnload);
        Assert.Equal(UserPromptHandlerType.Accept, handler.File);
    }

    [Fact]
    public void TestDeserializingWithInvalidTypeValueThrows()
    {
        string json = """
                      {
                        "default": "invalid"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<UserPromptHandlerResult>(json));
    }
}
