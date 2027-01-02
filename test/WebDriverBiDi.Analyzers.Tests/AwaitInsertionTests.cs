// <copyright file="AwaitInsertionTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.IO;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Emit;
using Xunit;

/// <summary>
/// Tests that a fix that puts an <c>await</c> into code offers nothing where a reference would have to be kept across
/// it, which the compiler reports only when it emits the code.
/// </summary>
public class AwaitInsertionTests
{
    /// <summary>
    /// Tests the fix that awaits a discarded command, which stands at COMMAND.
    /// </summary>
    /// <param name="body">The body of the member.</param>
    /// <param name="isOffered">Whether the fix is offered.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Span<int> values = new int[2]; COMMAND values[0] = 1;", false)]
    [InlineData("ref int value = ref data[0]; COMMAND value = 1;", false)]
    [InlineData("Read(out Span<int> values); COMMAND values[0] = 1;", false)]
    [InlineData("Span<int> values = new int[2]; while (flag) { values[0] = 1; COMMAND }", false)]
    [InlineData("Span<int> values = new int[2]; do { values[0] = 1; COMMAND } while (flag);", false)]
    [InlineData("Span<int> values = new int[2]; for (int i = 0; i < 2; i++) { values[0] = 1; COMMAND }", false)]
    [InlineData("Span<int> values = new int[2]; foreach (int value in data) { values[0] = 1; COMMAND }", false)]
    [InlineData("Span<int> values = new int[2]; foreach ((int first, int second) in new[] { (1, 2) }) { values[0] = 1; COMMAND }", false)]
    [InlineData("foreach (int value in data.AsSpan()) { COMMAND }", false)]
    [InlineData("using Resource resource = new Resource(); COMMAND", false)]
    [InlineData("using (Resource resource = new Resource()) { COMMAND }", false)]
    [InlineData("using (new Resource()) { COMMAND }", false)]
    [InlineData("Func<Task> run = async () => { Span<int> values = new int[2]; COMMAND values[0] = 1; };", false)]
    [InlineData("async Task RunAsync() { Span<int> values = new int[2]; COMMAND values[0] = 1; } await RunAsync();", false)]
    [InlineData("Span<int> values = new int[2]; values[0] = 1; COMMAND", true)]
    [InlineData("COMMAND Span<int> values = new int[2]; values[0] = 1;", true)]
    [InlineData("while (flag) { Span<int> values = new int[2]; values[0] = 1; COMMAND }", true)]
    [InlineData("Span<int> values = new int[2]; Func<Task> run = async () => { COMMAND }; values[0] = 1;", true)]
    [InlineData("do { Span<int> values = new int[2]; values[0] = 1; COMMAND } while (flag);", true)]
    [InlineData("foreach (int value in data) { COMMAND data[0] = value; }", true)]
    [InlineData("foreach (NotAType value in data.NotAMember) { COMMAND }", true)]
    [InlineData("using (new MemoryStream()) { COMMAND }", true)]
    [InlineData("using MemoryStream stream = new MemoryStream(); COMMAND stream.Flush();", true)]
    public async Task DiscardedCommand_IsAwaitedOnlyWhereNoReferenceIsKept(string body, bool isOffered)
    {
        await VerifyAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider>(
            body.Replace("COMMAND", "driver.Session.StatusAsync();"),
            isOffered,
            body.Contains("NotAType"));
    }

    /// <summary>
    /// Tests the fixes that stop a driver before it is disposed, move a command and make a handler asynchronous.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OtherFixesThatAwait_AreNotOfferedWhereAReferenceIsKept()
    {
        const string collect = "driver.TransportConfiguration.ProtocolErrorBehavior = WebDriverBiDi.Protocol.TransportErrorBehavior.Collect; ";
        await VerifyAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>(
            collect + "await using BiDiDriver local = new BiDiDriver(); await local.StartAsync(text); Span<int> values = new int[2]; values[0] = 1;", true);
        await VerifyAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>(
            collect + "async Task<int> RunAsync() { await using BiDiDriver local = new BiDiDriver(); await local.StartAsync(text); Span<int> values = new int[2]; return values[0]; } await RunAsync();", false);
        await VerifyAsync<BiDiDriver043_StopAsyncBeforeDisposeAsyncAnalyzer, BiDiDriver043_StopAsyncBeforeDisposeAsyncCodeFixProvider>(
            collect + "BiDiDriver local = new BiDiDriver(); await local.StartAsync(text); Span<int> values = new int[2]; local.DisposeAsync().AsTask().Wait(); values[0] = 1;", false);
        await VerifyAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer, BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider>(
            "BiDiDriver local = new BiDiDriver(); await local.Session.StatusAsync(); Span<int> values = new int[2]; local.StartAsync(text).Wait(); values[0] = 1;", false);
        await VerifyAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer, BiDiDriver023_ModuleCommandInEventHandlerCodeFixProvider>(
            "driver.Log.OnEntryAdded.AddObserver(e => { Span<int> values = new int[2]; try { return driver.Session.EndAsync(); } finally { values[0] = 1; } });", false);
    }

    private static async Task VerifyAsync<TAnalyzer, TCodeFix>(string body, bool isOffered, bool hasErrors = false)
        where TAnalyzer : DiagnosticAnalyzer, new()
        where TCodeFix : CodeFixProvider, new()
    {
        string source = $$"""
            using System;
            using System.IO;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver driver, int[] data, bool flag, string text)
                {
                    await Task.Yield();
                    {{body}}
                }

                private static void Read(out Span<int> values) => values = new int[2];
            }

            public ref struct Resource
            {
                public void Dispose() { }
            }
            """;
        AnalyzerTestHelpers.CodeActionsResult result = await AnalyzerTestHelpers.GetCodeActionsAsync<TAnalyzer, TCodeFix>(source, referenceWebDriverBiDi: true);
        Assert.True(isOffered == result.Actions.Count > 0, $"{typeof(TCodeFix).Name}: {body}");

        // What is offered compiles all the way.
        foreach (CodeAction action in result.Actions.Where(_ => !hasErrors))
        {
            Document changed = result.Document.WithText(Microsoft.CodeAnalysis.Text.SourceText.From(await AnalyzerTestHelpers.ApplyCodeActionAsync(action, result.Document)));
            Compilation compilation = (await changed.Project.GetCompilationAsync(TestContext.Current.CancellationToken))!;
            EmitResult emitted = compilation.Emit(Stream.Null, cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(emitted.Success, $"{body}: {string.Join(Environment.NewLine, emitted.Diagnostics)}");
        }
    }
}
