namespace WebDriverBiDi.Network;

public class HeaderTests
{
    [Fact]
    public void TestCanConstructHeader()
    {
        Header header = new("name", "value");
        Assert.Equal("name", header.Name);
        Assert.Equal(BytesValue.FromString("value"), header.Value);
    }
}
