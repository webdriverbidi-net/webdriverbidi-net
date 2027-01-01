// <copyright file="StatementMoveTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Tests the code fixes that move a statement (BIDI001, BIDI002, BIDI003 and BIDI009) with the same code around it.
/// </summary>
public class StatementMoveTests
{
    /// <summary>
    /// Gets code that no statement can move across: what the moved statement reads, and what stands between it and the start.
    /// </summary>
    public static TheoryData<string, string> Obstacles => new()
    {
        // The code between writes the member that the moved statement reads.
        { "this.name", "this.name = \"x\";" },
        { "this.name", "(this.name) = \"x\";" },
        { "this.name", "this.name += \"x\";" },
        { "this.name", "(this.name, _) = (\"x\", 1);" },
        { "this.name", "Replace(ref this.name);" },
        { "this.name", "Get(out this.name);" },
        { "this.count.ToString()", "this.count++;" },
        { "this.count.ToString()", "--this.count;" },
        { "Config.Name", "Config.Name = \"x\";" },

        // The code between runs code of the project, which may write it.
        { "this.name", "this.Rename();" },
        { "Config.Name", "this.Rename();" },
        { "this.name", "this.renamed();" },
        { "this.name", "this.Alias = \"x\";" },
        { "this.Alias", "this.Rename();" },
        { "given", "this.Rename();" },
        { "local", "RenameLocal(); void RenameLocal() => local = \"x\";" },
        { "local", "Action rename = () => local = \"x\"; rename();" },
        { "string.Concat(names)", "AddName(); void AddName() => names.Add(\"x\");" },

        { "this.name", "this.RenameTwice();" },
        { "this.name", "this.OnRename();" },
        { "this.name", "this.OnReset();" },
        { "this.name", "this.reset.Reset();" },
        { "this.name", "Elsewhere.Rename();" },

        // The moved statement runs code of the project, which may read or write what the code between mentions.
        { "this.Next()", "this.name = \"x\";" },
        { "this.Next()", "Console.WriteLine(this.name);" },
        { "this.Next()", "this.Rename();" },

        // The code between may leave.
        { "\"a\"", "if (skip) { return; }" },
        { "\"a\"", "if (skip) { throw new InvalidOperationException(); }" },
        { "\"a\"", "string checkedUrl = url ?? throw new ArgumentNullException(nameof(url));" },
    };

    /// <summary>
    /// Gets code that a statement can move across.
    /// </summary>
    public static TheoryData<string, string> HarmlessCode => new()
    {
        { "this.name", "Console.WriteLine(this.name);" },
        { "this.name", "this.count = 1;" },
        { "this.name", "this.Automatic = \"x\";" },
        { "this.name", "Action rename = () => this.Rename();" },
        { "this.name", "Leave(); static void Leave() { return; }" },
        { "this.name", "Repeat(3);" },
        { "local", "this.Rename();" },
        { "url", "this.Rename();" },
        { "options.Name", "this.Rename();" },
        { "options?.Name", "this.Rename();" },
        { "((Options)options).Name", "this.Rename();" },
        { "nameof(Rename)", "this.Rename();" },
        { "\"a\"", "while (skip) { break; }" },
        { "\"a\"", "do { continue; } while (skip);" },
        { "\"a\"", "for (; ;) { break; }" },
        { "\"a\"", "foreach (char letter in url) { continue; }" },
        { "\"a\"", "foreach ((int first, int second) in new[] { (1, 2) }) { break; }" },
        { "\"a\"", "switch (url) { case \"a\": break; }" },
    };

    /// <summary>
    /// Tests that no fix is offered where moving the statement may change what the program does.
    /// </summary>
    /// <param name="read">The string that the moved statement reads.</param>
    /// <param name="between">The code between the statement and the start.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [MemberData(nameof(Obstacles))]
    public async Task MoveAcrossAnObstacle_IsNotOffered(string read, string between)
    {
        await VerifyAllAsync(read, between, expectFix: false);
    }

    /// <summary>
    /// Tests that the fix is still offered where the code passed over cannot affect the moved statement.
    /// </summary>
    /// <param name="read">The string that the moved statement reads.</param>
    /// <param name="between">The code between the statement and the start.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [MemberData(nameof(HarmlessCode))]
    public async Task MoveAcrossHarmlessCode_IsOffered(string read, string between)
    {
        await VerifyAllAsync(read, between, expectFix: true);
    }

    /// <summary>
    /// Tests that a call between counts as changing a variable that a function declared elsewhere in the method changes.
    /// </summary>
    /// <param name="read">The string that the moved statement reads.</param>
    /// <param name="function">The function, which stands before the driver.</param>
    /// <param name="between">The code between the statement and the start.</param>
    /// <param name="expectFix">Whether a fix is expected.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("local", "Action change = () => local = \"x\";", "change();", false)]
    [InlineData("local", "void Change() => local = \"x\";", "Change();", false)]
    [InlineData("local", "void Change() => local = \"x\";", "this.renamed();", false)]
    [InlineData("url", "void Change() => url = \"x\";", "Change();", false)]
    [InlineData("string.Concat(names)", "Action change = () => names.Add(\"x\");", "change();", false)]
    [InlineData("local", "Action change = () => url = \"x\";", "change();", true)]
    public async Task MoveAcrossACallOfAFunctionDeclaredElsewhere_IsJudgedByWhatItChanges(string read, string function, string between, bool expectFix)
    {
        await VerifyAllAsync(read, between, expectFix, function: function);
    }

    /// <summary>
    /// Tests that no fix is offered where the code between yields to the caller, which may not come back.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MoveAcrossAYield_IsNotOffered()
    {
        await VerifyAllAsync("\"a\"", "yield return url;", expectFix: false, returnType: "IAsyncEnumerable<string>");
    }

    /// <summary>
    /// Tests that a command in a loop does not move past code that may leave the iteration or the block it would move
    /// into, or past the header of a statement that runs code that changes what the command reads.
    /// </summary>
    /// <param name="read">The string that the command reads.</param>
    /// <param name="start">The code that starts the driver.</param>
    /// <param name="expectFix">Whether a fix is expected.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("\"a\"", "try { if (skip) { return; } await driver.StartAsync(url); } finally { }", false)]
    [InlineData("\"a\"", "if (skip) { return; } try { await driver.StartAsync(url); } finally { }", false)]
    [InlineData("this.name", "using (this.Open()) { await driver.StartAsync(url); }", false)]
    [InlineData("this.name", "try { await driver.StartAsync(url); } finally { this.Rename(); }", true)]
    [InlineData("\"a\"", "try { await driver.StartAsync(url); return; } finally { }", true)]
    [InlineData("\"a\"", "if (skip) { break; } await driver.StartAsync(url);", false)]
    [InlineData("\"a\"", "if (skip) { continue; } await driver.StartAsync(url);", false)]
    [InlineData("\"a\"", "switch (url) { case \"a\": continue; } await driver.StartAsync(url);", false)]
    [InlineData("\"a\"", "switch (url) { case \"a\": break; } await driver.StartAsync(url);", true)]
    public async Task CommandInALoop_IsJudgedByWhatItPasses(string read, string start, bool expectFix)
    {
        await VerifyAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider>($"foreach (int attempt in new[] {{ 1, 2 }}) {{ BiDiDriver driver = new BiDiDriver(); {CreateCommand(read)} {start} }}", expectFix, "async Task");
    }

    private static async Task VerifyAllAsync(string read, string between, bool expectFix, string returnType = "Task", string function = "")
    {
        const string Start = "await driver.StartAsync(url);";
        string create = $"{function} BiDiDriver driver = new BiDiDriver();";
        returnType = $"async {returnType}";
        await VerifyAsync<BiDiDriver001_ModuleRegistrationAfterStartAnalyzer, BiDiDriver001_ModuleRegistrationAfterStartCodeFixProvider>($"{create} {Start} {between} driver.RegisterModule(new CustomModule(driver, {read}));", expectFix, returnType);
        await VerifyAsync<BiDiDriver002_EventRegistrationAfterStartAnalyzer, BiDiDriver002_EventRegistrationAfterStartCodeFixProvider>($"{create} {Start} {between} driver.RegisterEvent<string>({read}, eventInfo => Task.CompletedTask);", expectFix, returnType);
        await VerifyAsync<BiDiDriver003_TypeInfoResolverRegistrationAfterStartAnalyzer, BiDiDriver003_TypeInfoResolverRegistrationAfterStartCodeFixProvider>($"{create} {Start} {between} driver.RegisterTypeInfoResolver(new CustomResolver({read}));", expectFix, returnType);
        await VerifyAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider>($"{create} {CreateCommand(read)} {between} {Start}", expectFix, returnType);
    }

    private static string CreateCommand(string read) => $"await driver.Session.SubscribeAsync(new SubscribeCommandParameters({read}));";

    private static async Task VerifyAsync<TAnalyzer, TCodeFix>(string statements, bool expectFix, string returnType)
        where TAnalyzer : DiagnosticAnalyzer, new()
        where TCodeFix : CodeFixProvider, new()
    {
        string source = $$"""
            using System;
            using System.Collections.Generic;
            using System.Text.Json;
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            public class TestClass(string given) : TestBase
            {
                private readonly Action renamed = () => { };
                private readonly IReset reset = null!;
                private string name = "name";
                private int count;

                public string Automatic { get; set; } = "";

                public string Alias { get => this.name; set => this.name = value; }

                public {{returnType}} Run(string url, bool skip)
                {
                    string local = "local";
                    List<string> names = new();
                    Options options = new();
                    {{statements}}
                }

                private static void Replace(ref string value) => value = "x";

                private static void Get(out string value) => value = "x";

                private void Rename()
                {
                    given = "x";
                    this.name = "x";
                    Config.Name = "x";
                }

                private void RenameTwice()
                {
                    this.Rename();
                    this.Rename();
                }

                private static void Repeat(int count)
                {
                    if (count > 0)
                    {
                        Repeat(count - 1);
                    }
                }

                protected virtual void OnRename() { }

                protected override void OnReset() { }

                private string Next() => this.name += "x";

                private IDisposable Open()
                {
                    this.Rename();
                    return null!;
                }
            }

            public abstract class TestBase
            {
                protected abstract void OnReset();
            }

            public interface IReset
            {
                void Reset();
            }

            public static class Config
            {
                public static string Name = "name";
            }

            public class Options
            {
                public string Name { get; set; } = "";
            }

            public class CustomModule : Module
            {
                public CustomModule(IBiDiModuleHost driver, string? name) : base(driver) { }

                public override string ModuleName => "custom";
            }

            public class CustomResolver : IJsonTypeInfoResolver
            {
                public CustomResolver(string? name) { }

                public JsonTypeInfo? GetTypeInfo(Type type, JsonSerializerOptions options) => null;
            }
            """;

        AnalyzerTestHelpers.CodeActionsResult result = await AnalyzerTestHelpers.GetCodeActionsAsync<TAnalyzer, TCodeFix>(source, referenceWebDriverBiDi: true, additionalSource: "public static class Elsewhere { public static void Rename() { } }");
        Compilation compilation = (await result.Document.Project.GetCompilationAsync(TestContext.Current.CancellationToken))!;
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        IReadOnlyList<CodeAction> actions = result.Actions;
        Assert.True(actions.Count == (expectFix ? 1 : 0), $"{typeof(TAnalyzer).Name} offered {actions.Count} fixes for: {statements}");
    }
}
