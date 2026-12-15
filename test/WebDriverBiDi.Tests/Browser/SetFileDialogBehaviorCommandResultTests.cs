namespace WebDriverBiDi.Browser;

using System.Text.Json;

public class SetFileDialogBehaviorCommandResultTests
{
    [Fact]
    public void TestCanDeserialize()
    {
        SetFileDialogBehaviorCommandResult? result = JsonSerializer.Deserialize<SetFileDialogBehaviorCommandResult>("{}");
        Assert.NotNull(result);
        Assert.Empty(result.AdditionalData);
    }

    [Fact]
    public void TestCopySemantics()
    {
        SetFileDialogBehaviorCommandResult? result = JsonSerializer.Deserialize<SetFileDialogBehaviorCommandResult>("{}");
        Assert.NotNull(result);
        SetFileDialogBehaviorCommandResult copy = result with { };
        Assert.Equal(result, copy);
    }
}
