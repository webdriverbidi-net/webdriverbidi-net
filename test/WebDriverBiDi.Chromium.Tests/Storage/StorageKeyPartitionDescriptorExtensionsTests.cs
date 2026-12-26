namespace WebDriverBiDi.Chromium.Storage;

using WebDriverBiDi.Storage;

public class StorageKeyPartitionDescriptorExtensionsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TestCanSetHasCrossSiteAncestor(bool value)
    {
        StorageKeyPartitionDescriptor target = new();
        Assert.Null(target.HasCrossSiteAncestor);

        target.HasCrossSiteAncestor = value;
        Assert.Equal(value, target.HasCrossSiteAncestor);
        KeyValuePair<string, object?> entry = Assert.Single(target.AdditionalData);
        Assert.Equal("goog:hasCrossSiteAncestor", entry.Key);
        Assert.Equal(value, entry.Value);

        target.HasCrossSiteAncestor = null;
        Assert.Null(target.HasCrossSiteAncestor);
        Assert.Empty(target.AdditionalData);
    }
}
