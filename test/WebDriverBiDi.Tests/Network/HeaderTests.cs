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

    [Fact]
    public void TestCanConstructHeaderWithBytesValue()
    {
        BytesValue value = BytesValue.FromByteArray([0x41, 0x42, 0x43]);
        Header header = new("name", value);
        Assert.Equal("name", header.Name);
        Assert.Equal(value, header.Value);
    }

    [Fact]
    public void TestCanSetProperties()
    {
        BytesValue value = BytesValue.FromByteArray([0x41, 0x42, 0x43]);
        Header header = new("name", "value") { Name = "otherName", Value = value };
        Assert.Equal("otherName", header.Name);
        Assert.Equal(value, header.Value);
    }
}
