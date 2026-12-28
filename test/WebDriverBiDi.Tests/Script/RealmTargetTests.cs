namespace WebDriverBiDi.Script;

using System.Text.Json;
using Newtonsoft.Json.Linq;

public class RealmTargetTests
{
    [Fact]
    public void TestCanSerialize()
    {
        Target target = new RealmTarget("myRealm");
        string json = JsonSerializer.Serialize(target);
        JObject deserialized = JObject.Parse(json);
        Assert.Single(deserialized);
        Assert.True(deserialized.ContainsKey("realm"));
        JToken? realmValue = deserialized.GetValue("realm");
        Assert.NotNull(realmValue);

        Assert.Equal(JTokenType.String, realmValue.Type);
        Assert.Equal("myRealm", (string?)realmValue);
    }

    [Fact]
    public void TestCanChangeRealmId()
    {
        Target target = new RealmTarget("first") { RealmId = "second" };
        Assert.Equal("""{"realm":"second"}""", JsonSerializer.Serialize(target));
    }
}
