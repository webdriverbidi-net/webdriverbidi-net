namespace WebDriverBiDi.Chromium.Storage;

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using WebDriverBiDi.Storage;

public class PartitionKeyExtensionsTests
{
    [Theory]
    [InlineData("""{"userContext":"default","goog:hasCrossSiteAncestor":true}""", true)]
    [InlineData("""{"userContext":"default","goog:hasCrossSiteAncestor":false}""", false)]
    [InlineData("""{"userContext":"default","goog:hasCrossSiteAncestor":"yes"}""", null)]
    [InlineData("""{"userContext":"default"}""", null)]
    public void TestCanReadHasCrossSiteAncestor(string json, bool? expected)
    {
        PartitionKey? target = JsonSerializer.Deserialize<PartitionKey>(json, new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
        Assert.NotNull(target);
        Assert.Equal(expected, target.HasCrossSiteAncestor);
    }
}
