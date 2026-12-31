// <copyright file="HelperCommandTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

using System.Text.Json.Nodes;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Input;
using WebDriverBiDi.Script;
using WebDriverBiDi.Session;
using WebDriverBiDi.TestUtilities;

// Each helper is called with every argument given, and again with only those it requires, and the whole command it sends
// is compared, so that an argument that is dropped or altered fails here.
public class HelperCommandTests
{
    private static readonly SharedReference Element = new("element-1");
    private static readonly SharedReference OtherElement = new("element-2");

    public static TheoryData<Func<BiDiDriver, CancellationToken, Task>, string, string> ModuleHelpers => new()
    {
        { (d, c) => d.Session.SubscribeAsync(["log.entryAdded"], ["context-1", "context-2"], cancellationToken: c), "session.subscribe", """{"events":["log.entryAdded"],"contexts":["context-1","context-2"]}""" },
        { (d, c) => d.Session.SubscribeAsync(["log.entryAdded"], cancellationToken: c), "session.subscribe", """{"events":["log.entryAdded"]}""" },
        { (d, c) => d.Session.UnsubscribeAsync("subscription-1", cancellationToken: c), "session.unsubscribe", """{"subscriptions":["subscription-1"]}""" },
        { (d, c) => d.BrowsingContext.CloseAsync("context-1", cancellationToken: c), "browsingContext.close", """{"context":"context-1"}""" },
        { (d, c) => d.BrowsingContext.GetTopLevelBrowsingContextsAsync(cancellationToken: c), "browsingContext.getTree", """{"maxDepth":0}""" },
        { (d, c) => d.BrowsingContext.NavigateAsync("context-1", "https://example.com/", ReadinessState.Interactive, cancellationToken: c), "browsingContext.navigate", """{"context":"context-1","url":"https://example.com/","wait":"interactive"}""" },
        { (d, c) => d.BrowsingContext.NavigateAsync("context-1", "https://example.com/", cancellationToken: c), "browsingContext.navigate", """{"context":"context-1","url":"https://example.com/"}""" },
        { (d, c) => d.BrowsingContext.CaptureScreenshotAsync("context-1", ScreenshotOrigin.Document, cancellationToken: c), "browsingContext.captureScreenshot", """{"context":"context-1","origin":"document"}""" },
        { (d, c) => d.BrowsingContext.CaptureScreenshotAsync("context-1", cancellationToken: c), "browsingContext.captureScreenshot", """{"context":"context-1","origin":"viewport"}""" },
        { (d, c) => d.BrowsingContext.LocateNodesByCssSelectorAsync("context-1", "p", [Element, OtherElement], cancellationToken: c), "browsingContext.locateNodes", """{"context":"context-1","locator":{"type":"css","value":"p"},"startNodes":[{"sharedId":"element-1"},{"sharedId":"element-2"}]}""" },
        { (d, c) => d.BrowsingContext.LocateNodesByCssSelectorAsync("context-1", "p", cancellationToken: c), "browsingContext.locateNodes", """{"context":"context-1","locator":{"type":"css","value":"p"}}""" },
        { (d, c) => d.BrowsingContext.LocateNodesByXPathAsync("context-1", ".//p", [Element], cancellationToken: c), "browsingContext.locateNodes", """{"context":"context-1","locator":{"type":"xpath","value":".//p"},"startNodes":[{"sharedId":"element-1"}]}""" },
        { (d, c) => d.BrowsingContext.LocateNodesByAccessibleRoleAsync("context-1", "button", "Submit", [Element], cancellationToken: c), "browsingContext.locateNodes", """{"context":"context-1","locator":{"type":"accessibility","value":{"role":"button","name":"Submit"}},"startNodes":[{"sharedId":"element-1"}]}""" },
        { (d, c) => d.BrowsingContext.LocateNodesByAccessibleRoleAsync("context-1", "button", cancellationToken: c), "browsingContext.locateNodes", """{"context":"context-1","locator":{"type":"accessibility","value":{"role":"button"}}}""" },
        { (d, c) => d.BrowsingContext.LocateNodesByVisibleTextAsync("context-1", "Hello", false, true, [Element], cancellationToken: c), "browsingContext.locateNodes", """{"context":"context-1","locator":{"type":"innerText","value":"Hello","ignoreCase":false,"matchType":"full"},"startNodes":[{"sharedId":"element-1"}]}""" },
        { (d, c) => d.BrowsingContext.LocateNodesByVisibleTextAsync("context-1", "Hello", cancellationToken: c), "browsingContext.locateNodes", """{"context":"context-1","locator":{"type":"innerText","value":"Hello","ignoreCase":true,"matchType":"partial"}}""" },
        { (d, c) => d.Script.AddPreloadScriptAsync("(channel) => {}", [new ChannelValue(new ChannelProperties("channel-1"))], "sandbox-1", cancellationToken: c), "script.addPreloadScript", """{"functionDeclaration":"(channel) => {}","arguments":[{"type":"channel","value":{"channel":"channel-1"}}],"sandbox":"sandbox-1"}""" },
        { (d, c) => d.Script.AddPreloadScriptAsync("() => {}", cancellationToken: c), "script.addPreloadScript", """{"functionDeclaration":"() => {}"}""" },
        { (d, c) => d.Script.RemovePreloadScriptAsync("preload-script-1", cancellationToken: c), "script.removePreloadScript", """{"script":"preload-script-1"}""" },
        { (d, c) => d.Script.CallFunctionAsync("context-1", "(x) => x", [LocalValue.Number(1)], "sandbox-1", cancellationToken: c), "script.callFunction", """{"functionDeclaration":"(x) => x","target":{"context":"context-1","sandbox":"sandbox-1"},"awaitPromise":true,"arguments":[{"type":"number","value":1}]}""" },
        { (d, c) => d.Script.CallFunctionAsync("context-1", "() => 1", cancellationToken: c), "script.callFunction", """{"functionDeclaration":"() => 1","target":{"context":"context-1"},"awaitPromise":true}""" },
        { (d, c) => d.Script.CallFunctionAsync<NumberRemoteValue>("context-1", "(x) => x", [LocalValue.Number(1)], "sandbox-1", cancellationToken: c), "script.callFunction", """{"functionDeclaration":"(x) => x","target":{"context":"context-1","sandbox":"sandbox-1"},"awaitPromise":true,"arguments":[{"type":"number","value":1}]}""" },
        { (d, c) => d.Input.ReleaseActionsAsync("context-1", cancellationToken: c), "input.releaseActions", """{"context":"context-1"}""" },
    };

    public static TheoryData<Func<BiDiDriver, CancellationToken, Task>, string> InputHelpers => new()
    {
        { (d, c) => d.Input.ClickElementAsync("context-1", Element, cancellationToken: c), Pointer(MoveTo("element-1"), Down(0), Up(0)) },
        { (d, c) => d.Input.SendKeysAsync("context-1", "ab", cancellationToken: c), Keyboard("""{"type":"keyDown","value":"a"},{"type":"keyUp","value":"a"},{"type":"keyDown","value":"b"},{"type":"keyUp","value":"b"}""") },
        { Perform(builder => builder.AddClickOnElementAction(Element, PointerButton.Right)), Pointer(MoveTo("element-1"), Down(2), Up(2)) },
        { Perform(builder => builder.AddDoubleClickOnElementAction(Element)), Pointer(MoveTo("element-1"), Down(0), Up(0), Down(0), Up(0)) },
        { Perform(builder => builder.AddDragAndDropAction(Element, OtherElement)), Pointer(MoveTo("element-1"), Down(0), MoveTo("element-2"), Up(0)) },
        { Perform(builder => builder.AddSendKeysToActiveElementAction("ab", TimeSpan.FromMilliseconds(50))), Keyboard("""{"type":"keyDown","value":"a"},{"type":"keyUp","value":"a"},{"type":"pause","duration":50},{"type":"keyDown","value":"b"},{"type":"keyUp","value":"b"}""") },
        { Perform(builder => builder.AddKeyChordAction("a", "b")), Keyboard("""{"type":"keyDown","value":"a"},{"type":"keyDown","value":"b"},{"type":"keyUp","value":"b"},{"type":"keyUp","value":"a"}""") },
        { Perform(builder => builder.AddScrollAction(-50, 300, Element)), Wheel("""{"type":"scroll","x":0,"y":0,"deltaX":-50,"deltaY":300,"origin":{"type":"element","element":{"sharedId":"element-1"}}}""") },
        { Perform(builder => builder.AddScrollAction(-50, 300)), Wheel("""{"type":"scroll","x":0,"y":0,"deltaX":-50,"deltaY":300}""") },
    };

    [Theory]
    [MemberData(nameof(ModuleHelpers))]
    public async Task ModuleHelperSendsItsArguments(Func<BiDiDriver, CancellationToken, Task> call, string method, string expectedParameters)
    {
        JsonNode parameters = await GetSentParametersAsync(call, method);

        AssertEqualJson(expectedParameters, parameters);
    }

    [Theory]
    [MemberData(nameof(InputHelpers))]
    public async Task InputHelperSendsItsArguments(Func<BiDiDriver, CancellationToken, Task> call, string expectedSource)
    {
        JsonNode parameters = await GetSentParametersAsync(call, "input.performActions");

        // The ID of a source is generated.
        JsonObject source = Assert.Single(parameters["actions"]!.AsArray())!.AsObject();
        Assert.True(source.Remove("id"));
        AssertEqualJson($$"""{"context":"context-1","actions":[{{expectedSource}}]}""", parameters);
    }

    private static async Task<JsonNode> GetSentParametersAsync(Func<BiDiDriver, CancellationToken, Task> call, string method)
    {
        FakeRemoteEnd.ConnectedDriver connected = await FakeRemoteEnd.ConnectAsync();
        await using BiDiDriver driver = connected.Driver;
        connected.RemoteEnd.AnswerWith("browsingContext.navigate", new JsonObject() { ["navigation"] = "navigation-1", ["url"] = "https://example.com/" });
        connected.RemoteEnd.AnswerWith("browsingContext.captureScreenshot", new JsonObject() { ["data"] = string.Empty });
        connected.RemoteEnd.AnswerWith("browsingContext.locateNodes", new JsonObject() { ["nodes"] = new JsonArray() });
        connected.RemoteEnd.AnswerWith("script.callFunction", new JsonObject() { ["type"] = "success", ["realm"] = "realm-1", ["result"] = new JsonObject() { ["type"] = "number", ["value"] = 1 } });

        await call(driver, TestContext.Current.CancellationToken);

        JsonObject command = Assert.Single(connected.RemoteEnd.SentCommands);
        Assert.Equal(method, (string?)command["method"]);
        return command["params"]!;
    }

    private static void AssertEqualJson(string expected, JsonNode actual)
    {
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), actual), $"Expected {expected}, but got {actual.ToJsonString()}");
    }

    private static Func<BiDiDriver, CancellationToken, Task> Perform(Func<InputBuilder, InputBuilder> addAction) => (driver, cancellationToken) => driver.Input.PerformActionsAsync("context-1", addAction(new InputBuilder()), cancellationToken: cancellationToken);

    private static string Pointer(params string[] actions) => $$"""{"type":"pointer","parameters":{"pointerType":"mouse"},"actions":[{{string.Join(",", actions)}}]}""";

    private static string Keyboard(string actions) => $$"""{"type":"key","actions":[{{actions}}]}""";

    private static string Wheel(string actions) => $$"""{"type":"wheel","actions":[{{actions}}]}""";

    private static string MoveTo(string sharedId) => $$$$"""{"type":"pointerMove","x":0,"y":0,"origin":{"type":"element","element":{"sharedId":"{{{{sharedId}}}}"}}}""";

    private static string Down(int button) => $$"""{"type":"pointerDown","button":{{button}}}""";

    private static string Up(int button) => $$"""{"type":"pointerUp","button":{{button}}}""";
}
