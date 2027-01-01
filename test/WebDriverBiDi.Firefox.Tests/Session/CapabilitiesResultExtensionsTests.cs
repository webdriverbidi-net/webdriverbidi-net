namespace WebDriverBiDi.Firefox.Session;

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.Session;

public class CapabilitiesResultExtensionsTests
{
    [Fact]
    public void TestCanReadProperties()
    {
        CapabilitiesResult? target = JsonSerializer.Deserialize<CapabilitiesResult>(CreateJson(""","moz:buildID":"20261218144139","moz:headless":true,"moz:platformVersion":"27.3.0","moz:processID":1234,"moz:profile":"/profiles/myProfile","moz:shutdownTimeout":73000,"moz:userContext":"myUserContext" """), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Equal("20261218144139", target.BuildId);
        Assert.True(target.IsHeadless);
        Assert.Equal("27.3.0", target.PlatformVersion);
        Assert.Equal(1234, target.ProcessId);
        Assert.Equal("/profiles/myProfile", target.ProfilePath);
        Assert.Equal(TimeSpan.FromSeconds(73), target.ShutdownTimeout);
        Assert.Equal("myUserContext", target.UserContextId);
    }

    [Fact]
    public void TestPropertiesAreNullWhenNotSent()
    {
        CapabilitiesResult? target = JsonSerializer.Deserialize<CapabilitiesResult>(CreateJson(string.Empty), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Null(target.BuildId);
        Assert.Null(target.IsHeadless);
        Assert.Null(target.PlatformVersion);
        Assert.Null(target.ProcessId);
        Assert.Null(target.ProfilePath);
        Assert.Null(target.ShutdownTimeout);
        Assert.Null(target.UserContextId);
    }

    [Fact]
    public void TestPropertiesAreNullForUnknownValues()
    {
        CapabilitiesResult? target = JsonSerializer.Deserialize<CapabilitiesResult>(CreateJson(""","moz:buildID":1,"moz:headless":"yes","moz:platformVersion":27,"moz:processID":"1234","moz:profile":false,"moz:shutdownTimeout":"73000","moz:userContext":1 """), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Null(target.BuildId);
        Assert.Null(target.IsHeadless);
        Assert.Null(target.PlatformVersion);
        Assert.Null(target.ProcessId);
        Assert.Null(target.ProfilePath);
        Assert.Null(target.ShutdownTimeout);
        Assert.Null(target.UserContextId);
    }

    [Theory]
    [InlineData(922337203685477)]
    [InlineData(-922337203685477)]
    public void TestShutdownTimeoutCanBeLargestRepresentableTime(long milliseconds)
    {
        CapabilitiesResult? target = JsonSerializer.Deserialize<CapabilitiesResult>(CreateJson($""","moz:shutdownTimeout":{milliseconds.ToString(CultureInfo.InvariantCulture)} """), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Equal(new TimeSpan(milliseconds * TimeSpan.TicksPerMillisecond), target.ShutdownTimeout);
    }

    [Theory]
    [InlineData(922337203685478)]
    [InlineData(-922337203685478)]
    [InlineData(long.MaxValue)]
    [InlineData(long.MinValue)]
    public void TestShutdownTimeoutIsNullWhenTooLargeForTimeSpan(long milliseconds)
    {
        CapabilitiesResult? target = JsonSerializer.Deserialize<CapabilitiesResult>(CreateJson($""","moz:shutdownTimeout":{milliseconds.ToString(CultureInfo.InvariantCulture)} """), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Null(target.ShutdownTimeout);
    }

    private static string CreateJson(string additionalMembers) => $$"""{"acceptInsecureCerts":false,"browserName":"firefox","browserVersion":"162.0","platformName":"mac","setWindowRect":true,"userAgent":"myUserAgent"{{additionalMembers}}}""";
}
