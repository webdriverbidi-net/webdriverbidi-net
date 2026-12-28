namespace WebDriverBiDi.Log;

using System.Text.Json;

public class GenericEntryAddedEventArgsTests
{
    [Fact]
    public void TestCanDeserializeWithNullText()
    {
        long epochTimestamp = Convert.ToInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": null,
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        EntryAddedEventArgs? eventArgs = JsonSerializer.Deserialize<EntryAddedEventArgs>(json);
        Assert.NotNull(eventArgs);
        Assert.IsType<GenericEntryAddedEventArgs>(eventArgs);

        Assert.Equal(LogLevel.Debug, eventArgs.Level);
        Assert.Equal("realmId", eventArgs.Source.RealmId);
        Assert.Null(eventArgs.Text);
        Assert.Equal((ulong)((ulong)(epochTimestamp)), eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
    }

    [Fact]
    public void TestCanDeserializeWithDebugLogLevel()
    {
        ulong epochTimestamp = Convert.ToUInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        EntryAddedEventArgs? eventArgs = JsonSerializer.Deserialize<EntryAddedEventArgs>(json);
        Assert.NotNull(eventArgs);
        Assert.IsType<GenericEntryAddedEventArgs>(eventArgs);

        Assert.Equal(LogLevel.Debug, eventArgs.Level);
        Assert.Equal("realmId", eventArgs.Source.RealmId);
        Assert.NotNull(eventArgs.Text);
        Assert.Equal("my log message", eventArgs.Text);
        Assert.Equal(epochTimestamp, eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
    }

    [Fact]
    public void TestCanDeserializeWithInfoLogLevel()
    {
        ulong epochTimestamp = Convert.ToUInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "info",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        EntryAddedEventArgs? eventArgs = JsonSerializer.Deserialize<EntryAddedEventArgs>(json);
        Assert.NotNull(eventArgs);
        Assert.IsType<GenericEntryAddedEventArgs>(eventArgs);

        Assert.Equal(LogLevel.Info, eventArgs.Level);
        Assert.Equal("realmId", eventArgs.Source.RealmId);
        Assert.NotNull(eventArgs.Text);
        Assert.Equal("my log message", eventArgs.Text);
        Assert.Equal(epochTimestamp, eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
    }

    [Fact]
    public void TestCanDeserializeWithWarnLogLevel()
    {
        ulong epochTimestamp = Convert.ToUInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "warn",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        EntryAddedEventArgs? eventArgs = JsonSerializer.Deserialize<EntryAddedEventArgs>(json);
        Assert.NotNull(eventArgs);
        Assert.IsType<GenericEntryAddedEventArgs>(eventArgs);
        Assert.Equal(LogLevel.Warn, eventArgs.Level);

        Assert.Equal("realmId", eventArgs.Source.RealmId);
        Assert.NotNull(eventArgs.Text);
        Assert.Equal("my log message", eventArgs.Text);
        Assert.Equal(epochTimestamp, eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
    }

    [Fact]
    public void TestCanDeserializeWithErrorLogLevel()
    {
        ulong epochTimestamp = Convert.ToUInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "error",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{epochTimestamp}}
                      }
                      """;
        EntryAddedEventArgs? eventArgs = JsonSerializer.Deserialize<EntryAddedEventArgs>(json);
        Assert.NotNull(eventArgs);
        Assert.IsType<GenericEntryAddedEventArgs>(eventArgs);

        Assert.Equal(LogLevel.Error, eventArgs.Level);
        Assert.Equal("realmId", eventArgs.Source.RealmId);
        Assert.NotNull(eventArgs.Text);
        Assert.Equal("my log message", eventArgs.Text);
        Assert.Equal(epochTimestamp, eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
    }

    [Theory]
    [InlineData(253402300800000UL)]
    [InlineData(ulong.MaxValue)]
    public void TestTimestampBeyondDateTimeRangeIsClampedToMaxValue(ulong timestamp)
    {
        // The protocol's js-uint permits values far beyond what DateTime can represent; a
        // conforming remote end must not cause the log entry to fail to deserialize.
        string json = $$"""
                      {
                        "type": "generic",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": {{timestamp}}
                      }
                      """;
        EntryAddedEventArgs? eventArgs = JsonSerializer.Deserialize<EntryAddedEventArgs>(json);
        Assert.NotNull(eventArgs);
        Assert.Equal(timestamp, eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.MaxValue, eventArgs.Timestamp);
        Assert.Equal(DateTimeKind.Utc, eventArgs.Timestamp.Kind);
    }

    [Fact]
    public void TestTimestampAtLastRepresentableMillisecondIsConverted()
    {
        string json = """
                      {
                        "type": "generic",
                        "level": "debug",
                        "source": {
                          "realm": "realmId"
                        },
                        "text": "my log message",
                        "timestamp": 253402300799999
                      }
                      """;
        EntryAddedEventArgs? eventArgs = JsonSerializer.Deserialize<EntryAddedEventArgs>(json);
        Assert.NotNull(eventArgs);
        Assert.Equal(253402300799999UL, eventArgs.EpochTimestamp);
        Assert.Equal(new DateTime(9999, 12, 31, 23, 59, 59, 999, DateTimeKind.Utc), eventArgs.Timestamp);
    }
}
