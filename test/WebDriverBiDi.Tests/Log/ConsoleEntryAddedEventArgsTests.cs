namespace WebDriverBiDi.Log;

using System.Text.Json;
using WebDriverBiDi.Script;

public class ConsoleEntryAddedEventArgsTests
{
    private readonly JsonSerializerOptions options = new()
    {
        RespectNullableAnnotations = true,
    };

    [Fact]
    public void TestCanDeserialize()
    {
        ulong epochTimestamp = Convert.ToUInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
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
                      """;
        EntryAddedEventArgs? eventArgs = JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        Assert.IsType<ConsoleEntryAddedEventArgs>(eventArgs);
        ConsoleEntryAddedEventArgs? consoleEventArgs = eventArgs as ConsoleEntryAddedEventArgs;
        Assert.NotNull(consoleEventArgs);

        Assert.Equal(LogLevel.Debug, consoleEventArgs.Level);
        Assert.Equal("realmId", consoleEventArgs.Source.RealmId);
        Assert.NotNull(consoleEventArgs.Text);
        Assert.Equal("my log message", consoleEventArgs.Text);
        Assert.Equal(epochTimestamp, consoleEventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), consoleEventArgs.Timestamp);
        Assert.Equal("myMethod", consoleEventArgs.Method);
        Assert.Empty(consoleEventArgs.Arguments);
        Assert.NotNull(consoleEventArgs.StackTrace);
        Assert.Empty(consoleEventArgs.StackTrace.CallFrames);
    }

    [Fact]
    public void TestCanDeserializeWithArgs()
    {
        ulong epochTimestamp = Convert.ToUInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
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
                        ]
                      }
                      """;
        EntryAddedEventArgs? eventArgs = JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options);
        Assert.NotNull(eventArgs);
        Assert.IsType<ConsoleEntryAddedEventArgs>(eventArgs);
        ConsoleEntryAddedEventArgs? consoleEventArgs = eventArgs as ConsoleEntryAddedEventArgs;
        Assert.NotNull(consoleEventArgs);

        Assert.Equal(LogLevel.Debug, consoleEventArgs.Level);
        Assert.Equal("realmId", consoleEventArgs.Source.RealmId);
        Assert.NotNull(consoleEventArgs.Text);
        Assert.Equal("my log message", consoleEventArgs.Text);
        Assert.Equal(epochTimestamp, consoleEventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), consoleEventArgs.Timestamp);
        Assert.Equal("myMethod", consoleEventArgs.Method);
        Assert.Single(consoleEventArgs.Arguments);
        Assert.Equal(RemoteValueType.String, consoleEventArgs.Arguments[0].Type);
        Assert.Equal("argValue", consoleEventArgs.Arguments[0].As<StringRemoteValue>().Value);
    }

    [Fact]
    public void TestDeserializingWithMissingMethodThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "console",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}},
                        "args": []
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullMethodThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "console",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}},
                        "method": null,
                        "args": []
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidMethodThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "console",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}},
                        "method": {},
                        "args": []
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithMissingArgsThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "console",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}},
                        "method": "myMethod"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithNullArgsThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "console",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}},
                        "method": "myMethod",
                        "args": null
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidArgsThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "console",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}},
                        "method": "myMethod",
                        "args": "invalidArgs"
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }

    [Fact]
    public void TestDeserializingWithInvalidArgTypeThrows()
    {
        DateTime timestamp = DateTime.Now;
        long epochTimestamp = Convert.ToInt64((timestamp - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "console",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}},
                        "method": "myMethod",
                        "args": [ "invalidArgs" ]
                      }
                      """;
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EntryAddedEventArgs>(json, this.options));
    }
}
