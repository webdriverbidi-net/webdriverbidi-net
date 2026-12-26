namespace WebDriverBiDi.Chromium.Network;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.Network;

public class RequestDataExtensionsTests
{
    [Fact]
    public void TestCanReadProperties()
    {
        RequestData? target = JsonSerializer.Deserialize<RequestData>(CreateJson(""","goog:hasPostData":true,"goog:postData":"a=b","goog:resourceType":"Document" """), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.True(target.HasPostData);
        Assert.Equal("a=b", target.PostData);
        Assert.Equal("Document", target.ResourceType);
    }

    [Fact]
    public void TestPropertiesAreNullWhenNotSent()
    {
        RequestData? target = JsonSerializer.Deserialize<RequestData>(CreateJson(string.Empty), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Null(target.HasPostData);
        Assert.Null(target.PostData);
        Assert.Null(target.ResourceType);
    }

    [Fact]
    public void TestPropertiesAreNullForUnknownValues()
    {
        RequestData? target = JsonSerializer.Deserialize<RequestData>(CreateJson(""","goog:hasPostData":"yes","goog:postData":1,"goog:resourceType":{} """), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Null(target.HasPostData);
        Assert.Null(target.PostData);
        Assert.Null(target.ResourceType);
    }

    private static string CreateJson(string additionalMembers) => $$"""{"request":"myRequest","url":"https://example.com","method":"POST","headers":[],"cookies":[],"headersSize":0,"bodySize":0,"destination":"document","initiatorType":"other","timings":{"timeOrigin":1,"requestTime":2,"redirectStart":3,"redirectEnd":4,"fetchStart":5,"dnsStart":6,"dnsEnd":7,"connectStart":8,"connectEnd":9,"tlsStart":10,"requestStart":11,"responseStart":12,"responseEnd":13}{{additionalMembers}}}""";
}
