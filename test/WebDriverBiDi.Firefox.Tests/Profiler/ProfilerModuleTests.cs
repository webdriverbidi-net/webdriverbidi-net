namespace WebDriverBiDi.Firefox.Profiler;

using WebDriverBiDi.Protocol;
using WebDriverBiDi.TestUtilities;

public class ProfilerModuleTests
{
    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public async Task TestIsActive(string activeJson, bool expected)
    {
        TestWebSocketConnection connection = RespondingConnection.Create($$"""{"active":{{activeJson}}}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        ProfilerModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        IsActiveCommandResult result = await module.IsActiveAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(expected, result.IsActive);
        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("moz:profiler.isActive", "{}"), connection.DataSent);
        Assert.Equal("moz:profiler", module.ModuleName);
    }

    [Fact]
    public async Task TestIsActiveWithExplicitParameters()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"active":true}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        ProfilerModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        IsActiveCommandParameters parameters = new();
        parameters.AdditionalData["extra"] = "value";

        await module.IsActiveAsync(parameters, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(connection.HasSent("moz:profiler.isActive", """{"extra":"value"}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestStartWithPreset()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("{}");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        ProfilerModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        StartCommandResult result = await module.StartAsync(new StartPresetCommandParameters("web-developer"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("moz:profiler.start", """{"preset":"web-developer"}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestStartWithOptions()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("{}");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        ProfilerModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);
        StartOptionsCommandParameters parameters = new(1000, 5) { ActiveBrowsingContextId = "myContext" };
        parameters.Features.Add("js");
        parameters.Threads.Add("GeckoMain");

        await module.StartAsync(parameters, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(connection.HasSent("moz:profiler.start", """{"entries":1000,"interval":5,"features":["js"],"threads":["GeckoMain"],"activeContext":"myContext"}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestStartWithOptionsSendsEmptyLists()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("{}");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        ProfilerModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await module.StartAsync(new StartOptionsCommandParameters(1000, 5), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(connection.HasSent("moz:profiler.start", """{"entries":1000,"interval":5,"features":[],"threads":[]}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestStopReturnsPathOfSavedProfile()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"path":"/downloads/profile.json"}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        ProfilerModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        StopCommandResult result = await module.StopAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("/downloads/profile.json", result.ProfilePath);
        Assert.Equal(result, result with { });
        Assert.True(connection.HasSent("moz:profiler.stop", "{}"), connection.DataSent);
    }

    [Fact]
    public async Task TestStopDiscardingRecording()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("""{"path":null}""");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        ProfilerModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        StopCommandResult result = await module.StopAsync(new StopCommandParameters() { DiscardRecording = true }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.ProfilePath);
        Assert.True(connection.HasSent("moz:profiler.stop", """{"discard":true}"""), connection.DataSent);
    }

    [Fact]
    public async Task TestMalformedResultThrows()
    {
        TestWebSocketConnection connection = RespondingConnection.Create("{}");
        await using BiDiDriver driver = new(TestTimeouts.SafetyBound, new Transport(connection));
        ProfilerModule module = new(driver);
        await driver.StartAsync("ws://localhost", TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(() => module.IsActiveAsync(cancellationToken: TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<WebDriverBiDiSerializationException>(() => module.StopAsync(cancellationToken: TestContext.Current.CancellationToken));
    }
}
