namespace WebDriverBiDi.Log;

using System.Text.Json;

public class JavaScriptEntryAddedEventArgsTests
{
    [Fact]
    public void TestCanDeserialize()
    {
        ulong epochTimestamp = Convert.ToUInt64((DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds);
        string json = $$"""
                      {
                        "type": "javascript",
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
        Assert.IsType<JavaScriptEntryAddedEventArgs>(eventArgs);

        Assert.Equal(LogLevel.Debug, eventArgs.Level);
        Assert.Equal("realmId", eventArgs.Source.RealmId);
        Assert.NotNull(eventArgs.Text);
        Assert.Equal("my log message", eventArgs.Text);
        Assert.Equal(epochTimestamp, eventArgs.EpochTimestamp);
        Assert.Equal(DateTime.UnixEpoch.AddMilliseconds(epochTimestamp), eventArgs.Timestamp);
    }
}
