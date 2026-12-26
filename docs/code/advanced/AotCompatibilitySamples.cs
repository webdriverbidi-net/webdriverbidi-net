// <copyright file="AotCompatibilitySamples.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for license information.
// </copyright>
// Code snippets for docs/articles/advanced/aot-compatibility.md

#pragma warning disable CS8618, SYSLIB1038

namespace WebDriverBiDi.Docs.Code.Advanced;

using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;
using WebDriverBiDi.Docs.Code.CoreConcepts;
using WebDriverBiDi.Protocol;

/// <summary>
/// Snippets for AOT compatibility documentation.
/// </summary>
public static class AotCompatibilitySamples
{
    /// <summary>
    /// Built-in modules work in AOT with no extra setup.
    /// </summary>
    public static async Task BuiltInModulesInAot(string webSocketUrl, string contextId)
    {
        #region Built-inModulesinAOT
        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
        await driver.StartAsync(webSocketUrl);

        // All built-in modules work in AOT with no extra setup
        await driver.BrowsingContext.NavigateAsync(
            new NavigateCommandParameters(contextId, "https://example.com"));
        #endregion
    }

    /// <summary>
    /// Register custom resolver and connect.
    /// </summary>
    public static async Task RegisterAndConnect(string webSocketUrl)
    {
        #region RegisterandConnect
        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

        // Register your serialization metadata for AOT support
        driver.RegisterTypeInfoResolver(MyModuleJsonSerializerContext.Default);

        // Register your custom module
        MyCustomModule myModule = new MyCustomModule(driver);
        driver.RegisterModule(myModule);

        // Now connect — the transport will use both the built-in and your custom metadata
        await driver.StartAsync(webSocketUrl);
        #endregion
    }

    public static void MultipleContextsOptionARegistration(BiDiDriver driver)
    {
        #region MultipleCustomModulesOptionARegistration
        // Register once
        driver.RegisterTypeInfoResolver(AllCustomModulesJsonContext.Default);
        #endregion
    }

    public static void MultipleContextsOptionBRegistration(BiDiDriver driver)
    {
        #region MultipleCustomModulesOptionBRegistration
        // Option B: Separate contexts per module
        driver.RegisterTypeInfoResolver(ModuleAJsonContext.Default);
        driver.RegisterTypeInfoResolver(ModuleBJsonContext.Default);
        #endregion
    }

    /// <summary>
    /// A consumer creates a packaged module.
    /// </summary>
    public static async Task ConsumerCreatesModule(string webSocketUrl)
    {
        #region ConsumerCreatesModule
        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
        MyExtensionModule myExtension = new MyExtensionModule(driver);
        await driver.StartAsync(webSocketUrl);
        #endregion
    }
}

#region ModuleRegistersContext
[JsonSerializable(typeof(MyExtensionCommandParameters))]
internal partial class MyExtensionJsonSerializerContext : JsonSerializerContext { }

public class MyExtensionModule : Module
{
    public MyExtensionModule(IBiDiModuleHost driver) : base(driver)
    {
        driver.RegisterTypeInfoResolver(MyExtensionJsonSerializerContext.Default);
    }

    public override string ModuleName => "myExtension";
}
#endregion

public class MyExtensionCommandParameters : CommandParameters<CommandResult>
{
    [JsonIgnore]
    public override string MethodName => throw new NotImplementedException();

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;
}

public enum MyCustomEnum
{
    ValueA,
    ValueB,
}

/// <summary>
/// Sample enum for AOT enum rooting snippet.
/// </summary>
public enum AotSampleEnum
{
    ValueA,
    ValueB,
}

/// <summary>
/// Sample command parameters using enum - for AOT enum rooting snippet.
/// </summary>
public class AotSampleCommandParameters
{
    public AotSampleEnum MyEnum { get; set; }
}

public class ModuleACommandParameters : CommandParameters<ModuleACommandResult>
{
    [JsonIgnore]
    public override string MethodName => "moduleA.command";

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;
}

public record ModuleACommandResult : CommandResult
{
    [JsonIgnore]
    public override bool IsError => false;

    [JsonPropertyName("data")]
    public string Data { get; set; } = string.Empty;
}

public class ModuleBCommandParameters : CommandParameters<ModuleBCommandResult>
{
    [JsonIgnore]
    public override string MethodName => "moduleB.command";

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;
}

public record ModuleBCommandResult : CommandResult
{
    [JsonIgnore]
    public override bool IsError => false;

    [JsonPropertyName("data")]
    public string Data { get; set; } = string.Empty;
}

public record ModuleBEventArgs : WebDriverBiDiEventArgs
{
    [JsonPropertyName("detail")]
    public string Detail { get; set; } = string.Empty;
}

#region MultipleCustomModulesOptionA
// Option A: One context for everything
[JsonSerializable(typeof(ModuleACommandParameters))]
[JsonSerializable(typeof(ModuleACommandResult))]
[JsonSerializable(typeof(ModuleBCommandParameters))]
[JsonSerializable(typeof(ModuleBCommandResult))]
[JsonSerializable(typeof(ModuleBEventArgs))]
public partial class AllCustomModulesJsonContext : JsonSerializerContext { }
#endregion

[JsonSerializable(typeof(ModuleACommandParameters))]
public partial class ModuleAJsonContext : JsonSerializerContext { }

[JsonSerializable(typeof(ModuleBCommandParameters))]
public partial class ModuleBJsonContext : JsonSerializerContext { }

#region AdditionalDataUnderAot
// A value of a type the library's own context does not already register needs a context of its own.
public record ExtensionPayload
{
    [JsonPropertyName("detail")]
    public string Detail { get; set; } = string.Empty;
}

[JsonSerializable(typeof(ExtensionPayload))]
public partial class ExtensionPayloadJsonContext : JsonSerializerContext { }
#endregion
