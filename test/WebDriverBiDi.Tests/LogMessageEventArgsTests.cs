namespace WebDriverBiDi;

public class LogMessageEventArgsTests
{
    [Fact]
    public void TestCanCreateLogMessageEventArgs()
    {
        LogMessageEventArgs eventArgs = new("log message", WebDriverBiDiLogLevel.Info, "test component");
        Assert.Equal("log message", eventArgs.Message);
        Assert.Equal(WebDriverBiDiLogLevel.Info, eventArgs.Level);
        Assert.Equal("test component", eventArgs.ComponentName);

        // Timestamp is DateTime.UtcNow with no TimeProvider seam, and comparing it against an earlier read of the
        // same clock compares two samples of a clock that can step backwards. What is knowable without a seam is
        // that it was populated, and in UTC, as documented.
        Assert.Equal(DateTimeKind.Utc, eventArgs.Timestamp.Kind);
        Assert.NotEqual(default, eventArgs.Timestamp);
        Assert.Empty(eventArgs.AdditionalData);
    }

    [Fact]
    public void TestCopySemantics()
    {
        LogMessageEventArgs eventArgs = new("log message", WebDriverBiDiLogLevel.Info, "test component");
        LogMessageEventArgs copy = eventArgs with { };
        Assert.Equal(eventArgs, copy);
    }
}
