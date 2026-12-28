namespace WebDriverBiDi.Log;

using System.Text.Json;
using WebDriverBiDi.Script;
using WebDriverBiDi.TestUtilities;

public class EntryAddedEventArgsTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
    };

    [Fact]
    public async Task TestCanDeserializeWithNullText()
    {
        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "event",
                        "method": "log.entryAdded",
                        "params": {
                          "type": "generic",
                          "level": "debug",
                          "source": {
                            "realm": "realmId"
                          },
                          "text": null,
                          "timestamp": {{epochTimestamp}}
                        }
                      }
                      """;
        EntryAddedEventArgs? eventArgs = await this.GenerateEventArgs(json);
        Assert.NotNull(eventArgs);

        Assert.Equal("realmId", eventArgs.Source.RealmId);
        Assert.Null(eventArgs.Text);
        Assert.Equal(LogLevel.Debug, eventArgs.Level);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
        Assert.Equal("generic", eventArgs.Type);
        Assert.Equal((ulong)epochTimestamp, eventArgs.EpochTimestamp);
        Assert.IsType<GenericEntryAddedEventArgs>(eventArgs);
        Assert.Null(eventArgs.StackTrace);
    }

    [Fact]
    public async Task TestCanDeserializeConsoleEntry()
    {
        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "event",
                        "method": "log.entryAdded",
                        "params": {
                          "type": "console",
                          "level": "debug",
                          "source": {
                            "realm": "realmId"
                          },
                          "text": "my log message",
                          "timestamp": {{epochTimestamp}},
                          "method": "myMethod",
                          "args": [],
                          "stackTrace": {
                            "callFrames": []
                          }
                        }
                      }
                      """;
        EntryAddedEventArgs? eventArgs = await this.GenerateEventArgs(json);
        Assert.NotNull(eventArgs);

        Assert.Equal("realmId", eventArgs.Source.RealmId);
        Assert.Equal("my log message", eventArgs.Text);
        Assert.Equal(LogLevel.Debug, eventArgs.Level);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
        Assert.Equal("console", eventArgs.Type);
        ConsoleEntryAddedEventArgs consoleEventArgs = Assert.IsType<ConsoleEntryAddedEventArgs>(eventArgs);
        Assert.Equal("myMethod", consoleEventArgs.Method);
        Assert.Empty(consoleEventArgs.Arguments);
        Assert.NotNull(eventArgs.StackTrace);
    }

    [Fact]
    public async Task TestCanDeserializeConsoleEntryWithArgs()
    {
        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "event",
                        "method": "log.entryAdded",
                        "params": {
                          "type": "console",
                          "level": "debug",
                          "source": {
                            "realm": "realmId"
                          },
                          "text": "my log message",
                          "timestamp": {{epochTimestamp}},
                          "method": "myMethod",
                          "args": [
                            {
                              "type": "string",
                              "value": "argValue"
                            }
                          ], "stackTrace": {
                            "callFrames": []
                          }
                        }
                      }
                      """;
        EntryAddedEventArgs? eventArgs = await this.GenerateEventArgs(json);
        Assert.NotNull(eventArgs);

        Assert.Equal("realmId", eventArgs.Source.RealmId);
        Assert.Equal("my log message", eventArgs.Text);
        Assert.Equal(LogLevel.Debug, eventArgs.Level);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
        Assert.Equal("console", eventArgs.Type);
        ConsoleEntryAddedEventArgs consoleEventArgs = Assert.IsType<ConsoleEntryAddedEventArgs>(eventArgs);
        Assert.Equal("myMethod", consoleEventArgs.Method);
        Assert.Single(consoleEventArgs.Arguments);
        Assert.Equal(RemoteValueType.String, consoleEventArgs.Arguments[0].Type);
        Assert.Equal("argValue", consoleEventArgs.Arguments[0].As<StringRemoteValue>().Value);
        Assert.NotNull(eventArgs.StackTrace);
    }

    [Fact]
    public async Task TestCopySemantics()
    {
        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "event",
                        "method": "log.entryAdded",
                        "params": {
                          "type": "generic",
                          "level": "debug",
                          "source": {
                            "realm": "realmId"
                          },
                          "text": null,
                          "timestamp": {{epochTimestamp}}
                        }
                      }
                      """;
        EntryAddedEventArgs? eventArgs = await this.GenerateEventArgs(json);
        Assert.NotNull(eventArgs);
        EntryAddedEventArgs copy = eventArgs with { };
        Assert.Equal(eventArgs, copy);
    }

    [Fact]
    public void TestDeserializingWithInvalidLevelValueThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "invalid",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullLevelThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": null,
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingLevelThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidLevelTypeThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": {},
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingTypeThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullTypeThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": null,
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidTypeThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": {},
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingSourceThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "debug",
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidSourceTypeThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "debug",
                        "source": "realmId",
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullSourceThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "debug",
                        "source": null,
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingTextThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidTextThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": {},
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingTimestampThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidTimestampTypeThrows()
    {
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {}
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullTimestampThrows()
    {
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNonObjectThrows()
    {
        string json = @"[ ""invalid log entry"" ]";
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestCanCastToSubclassType()
    {
        EntryAddedEventArgs eventArgs = DeserializeJavaScriptEventArgs(this.options);
        Assert.Same(eventArgs, eventArgs.As<JavaScriptEntryAddedEventArgs>());
    }

    [Fact]
    public void TestCannotCastToImproperSubclassType()
    {
        EntryAddedEventArgs eventArgs = DeserializeJavaScriptEventArgs(this.options);
        Assert.Equal("EntryAddedEventArgs of type 'javascript' cannot be cast to type 'ConsoleEntryAddedEventArgs'", Assert.ThrowsAny<WebDriverBiDiException>(() => eventArgs.As<ConsoleEntryAddedEventArgs>()).Message);
    }

    [Fact]
    public void TestTryCastToSubclassTypeReturnsTrue()
    {
        EntryAddedEventArgs eventArgs = DeserializeJavaScriptEventArgs(this.options);
        bool result = eventArgs.TryAs(out JavaScriptEntryAddedEventArgs? javaScriptEventArgs);
        Assert.True(result);
        Assert.Same(eventArgs, javaScriptEventArgs);
    }

    [Fact]
    public void TestTryCastToImproperSubclassTypeReturnsFalse()
    {
        EntryAddedEventArgs eventArgs = DeserializeJavaScriptEventArgs(this.options);
        bool result = eventArgs.TryAs(out ConsoleEntryAddedEventArgs? consoleEventArgs);
        Assert.False(result);
        Assert.Null(consoleEventArgs);
    }

    private static EntryAddedEventArgs DeserializeJavaScriptEventArgs(JsonSerializerOptions options)
    {
        string json = """
                      {
                        "type": "javascript",
                        "level": "error",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my error",
                        "timestamp": 1735689600000
                      }
                      """;
        EntryAddedEventArgs? eventArgs = JsonSerializer.Deserialize<EntryAddedEventArgs>(json, options);
        Assert.NotNull(eventArgs);
        return eventArgs;
    }

    private async Task<EntryAddedEventArgs?> GenerateEventArgs(string json)
    {
        TestWebSocketConnection connection = new();
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new(connection));
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        EntryAddedEventArgs? eventArgs = null;
        using EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => eventArgs = e);

        observer.StartCapturingTasks();
        await connection.RaiseDataReceivedEventAsync(json);
        Assert.True(await observer.WaitForCapturedTasksCompleteAsync(1, TestTimeouts.SafetyBound, TestContext.Current.CancellationToken));
        return eventArgs;
    }
}
