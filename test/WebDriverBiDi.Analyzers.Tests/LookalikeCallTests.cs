// <copyright file="LookalikeCallTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

/// <summary>
/// Tests that each rule judges only the calls it is about, beside calls and types that resemble them.
/// </summary>
public class LookalikeCallTests
{
    /// <summary>
    /// Tests that a command is judged by the driver it is sent through, not by an object that exposes a driver's module.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("BiDiDriver driver = new(); await {|#0:driver.Session.StatusAsync()|};")]
    [InlineData("ModuleHolder holder = new(parameter); await holder.Session.StatusAsync();")]
    [InlineData("BiDiDriver driver = null!; await StartElsewhereAsync(driver); driver = new BiDiDriver(); await StartElsewhereAsync(driver); await driver.Session.StatusAsync();")]
    public async Task CommandBeforeStart(string statements)
    {
        await VerifyAsync<BiDiDriver009_CommandExecutionBeforeStartAnalyzer>(statements, Expect(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithArguments("StatusAsync"));
    }

    /// <summary>
    /// Tests that a discarded call is reported only when it is one of the library's asynchronous operations.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("{|#0:parameter.DisposeAsync()|};")]
    [InlineData("OwnResource resource = new(); resource.DisposeAsync();")]
    [InlineData("EventObserver<EntryAddedEventArgs> observer = parameter.Log.OnEntryAdded.AddObserver(e => { }); observer.StartCapturingTasks(); observer.StopCapturingTasks();")]
    public async Task DiscardedCall(string statements)
    {
        await VerifyAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer>(statements, Expect(BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithArguments("DisposeAsync"));
    }

    /// <summary>
    /// Tests that a missing cancellation token is reported only for an operation that runs long.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await {|#0:parameter.StartAsync(url)|};")]
    [InlineData("await parameter.ExecuteCommandAsync(new StatusCommandParameters());")]
    [InlineData("await ((parameter.ExecuteCommandAsync<StatusCommandResult>))(new StatusCommandParameters());")]
    public async Task OperationWithoutToken(string statements)
    {
        await VerifyAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(statements, Expect(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithArguments("StartAsync"));
    }

    /// <summary>
    /// Tests that a blocking wait is explained by what the registration does: without the option, the option is
    /// suggested; with it, that it does not offload what precedes the first await.
    /// </summary>
    /// <param name="options">The options argument, if any.</param>
    /// <param name="message">The message expected.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("", "Deadlock-prone pattern 'lock statement' detected in event handler. This can cause deadlocks in async contexts. Consider using async alternatives or ObservableEventHandlerOptions.RunHandlerAsynchronously.")]
    [InlineData(", ObservableEventHandlerOptions.RunHandlerAsynchronously", "Deadlock-prone pattern 'lock statement' can run before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') or move the work into Task.Run.")]
    public async Task LockInHandler(string options, string message)
    {
        await VerifyAsync<BiDiDriver016_DeadlockPronePatternInEventHandlerAnalyzer>(
            $$"""parameter.Log.OnEntryAdded.AddObserver(async e => { {|#0:lock (url) { }|} await Task.Yield(); }{{options}});""",
            Expect(BiDiDriver016_DeadlockPronePatternInEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithMessage(message));
    }

    /// <summary>
    /// Tests that a capture session that is never read is reported only on the library's observer.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("EventObserver<EntryAddedEventArgs> observer = parameter.Log.OnEntryAdded.AddObserver(e => { }); {|#0:observer.StartCapturingTasks()|};")]
    [InlineData("OwnObserver observer = new(); observer.StartCapturingTasks();")]
    public async Task CaptureNeverRead(string statements)
    {
        await VerifyAsync<BiDiDriver021_CaptureSessionOpenedButNeverReadAnalyzer>(statements, Expect(BiDiDriver021_CaptureSessionOpenedButNeverReadAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithArguments("observer"));
    }

    /// <summary>
    /// Tests that a handler that awaits one of the driver's own operations, rather than a command, is not reported.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("parameter.Log.OnEntryAdded.AddObserver(async e => { await {|#0:parameter.ExecuteCommandAsync(new StatusCommandParameters())|}; });")]
    [InlineData("parameter.Log.OnEntryAdded.AddObserver(async e => { await parameter.StopAsync(); });")]
    public async Task CommandInHandler(string statements)
    {
        await VerifyAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer>(statements, Expect(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithArguments("ExecuteCommandAsync"));
    }

    /// <summary>
    /// Tests that a method of the event that takes no handler is passed over.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("parameter.Log.OnEntryAdded.AddObserver({|#0:HandleEntry|});")]
    [InlineData("parameter.Log.OnEntryAdded.RemoveObserver(url);")]
    public async Task AsyncVoidHandler(string statements)
    {
        await VerifyAsync<BiDiDriver025_AsyncVoidEventHandlerAnalyzer>(statements, Expect(BiDiDriver025_AsyncVoidEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithArguments("HandleEntry"));
    }

    /// <summary>
    /// Tests that a second session is reported only on the library's observer, and whatever else was called on it since.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("EventObserver<EntryAddedEventArgs> observer = parameter.Log.OnEntryAdded.AddObserver(e => { }); observer.StartCapturingTasks(); observer.ToString(); {|#0:observer.StartCapturingTasks()|};")]
    [InlineData("OwnObserver observer = new(); observer.StartCapturingTasks(); observer.StartCapturingTasks();")]
    public async Task SecondCapture(string statements)
    {
        await VerifyAsync<BiDiDriver030_DuplicateCaptureSessionAnalyzer>(statements, Expect(BiDiDriver030_DuplicateCaptureSessionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithArguments("observer"));
    }

    /// <summary>
    /// Tests that an observer on another event of a connection a transport holds is not reported.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("WebSocketConnection connection = new(); Transport transport = new(connection); {|#0:connection.OnDataReceived.AddObserver(e => { })|};")]
    [InlineData("WebSocketConnection connection = new(); Transport transport = new(connection); connection.OnConnectionError.AddObserver(e => { });")]
    public async Task ObserverOnHeldConnection(string statements)
    {
        await VerifyAsync<BiDiDriver032_ConnectionDataReceivedObserverAnalyzer>(statements, Expect(BiDiDriver032_ConnectionDataReceivedObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithArguments("AddObserver", "connection"));
    }

    /// <summary>
    /// Tests that a string is taken for a connection string only when it is passed to <c>StartAsync</c>.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("BiDiDriver driver = new(); await driver.StartAsync({|#0:\"custom.event\"|});")]
    [InlineData("BiDiDriver driver = new(); driver.RegisterEvent<EntryAddedEventArgs>(\"custom.event\", info => Task.CompletedTask);")]
    public async Task InvalidConnectionString(string statements)
    {
        await VerifyAsync<BiDiDriver036_InvalidWebSocketConnectionStringAnalyzer>(statements, Expect(BiDiDriver036_InvalidWebSocketConnectionStringAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithArguments("custom.event"));
    }

    /// <summary>
    /// Tests that a consumer's own override of a transport's method, which need not check for disposal, is not reported.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("WebSocketConnection connection = new(); await connection.DisposeAsync(); await {|#0:connection.SendDataAsync(default)|};")]
    [InlineData("OwnTransport transport = new(new WebSocketConnection()); await transport.DisposeAsync(); await transport.ConnectAsync(default);")]
    public async Task UseAfterDisposal(string statements)
    {
        await VerifyAsync<BiDiDriver040_TransportOrConnectionUseAfterDisposalAnalyzer>(statements, Expect(BiDiDriver040_TransportOrConnectionUseAfterDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithArguments("SendDataAsync", "connection", "Connection"));
    }

    /// <summary>
    /// Tests that a member of one of a driver's modules, named like a disposal, does not count as disposing the driver.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("BiDiDriver {|#0:driver|} = new(); await driver.Session.DisposeAsync();")]
    [InlineData("BiDiDriver driver = new(); await driver.DisposeAsync();")]
    public async Task UndisposedDriver(string statements)
    {
        await VerifyAsync<BiDiDriver041_UndisposedDriverResourceAnalyzer>(statements, Expect(BiDiDriver041_UndisposedDriverResourceAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithArguments("BiDiDriver", "driver"));
    }

    /// <summary>
    /// Tests that sections of one <c>switch</c> statement are not taken to follow each other when a section leaves it
    /// through the loop around it.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await {|#0:parameter.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"))|}; {|#1:parameter.Log.OnEntryAdded.AddObserver(e => { })|};")]
    [InlineData("while (flag) { switch (which) { case 1: await parameter.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\")); continue; default: parameter.Log.OnEntryAdded.AddObserver(e => { }); break; } }")]
    public async Task SubscriptionBeforeObserver(string statements)
    {
        await VerifyAsync<BiDiDriver044_SubscriptionBeforeObserverAnalyzer>(statements, Expect(BiDiDriver044_SubscriptionBeforeObserverAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(1).WithArguments("log.entryAdded", "AddObserver"));
    }

    /// <summary>
    /// Tests that a missing subscription is still reported beside code that does not compile, which says nothing about
    /// the driver.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("BiDiDriver driver = new(); {|#0:driver.Log.OnEntryAdded.AddObserver(e => { })|}; driver.{|CS1061:Strat|}(url);")]
    [InlineData("BiDiDriver driver = new(); {|#0:driver.Log.OnEntryAdded.AddObserver(e => { })|}; parameter.RegisterModule(new {|CS0246:Missing|}(parameter));")]
    public async Task ObserverBesideCodeThatDoesNotCompile(string statements)
    {
        await VerifyAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(statements, Expect(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithArguments("log.entryAdded"));
    }

    private static DiagnosticResult Expect(string diagnosticId, DiagnosticSeverity severity)
    {
        return new DiagnosticResult(diagnosticId, severity).WithLocation(0);
    }

    private static async Task VerifyAsync<TAnalyzer>(string statements, DiagnosticResult expected)
        where TAnalyzer : DiagnosticAnalyzer, new()
    {
        string testCode = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver parameter, bool flag, int which, string url)
                {
                    {{statements}}
                    await Task.Yield();
                }

                private static Task StartElsewhereAsync(BiDiDriver driver) => driver.StartAsync("ws://localhost", CancellationToken.None);

                private static async void HandleEntry(EntryAddedEventArgs e) => await Task.Yield();
            }

            public class ModuleHolder(BiDiDriver driver)
            {
                public SessionModule Session => driver.Session;
            }

            public class OwnObserver
            {
                public void StartCapturingTasks()
                {
                }
            }

            public class OwnResource : IAsyncDisposable
            {
                public ValueTask DisposeAsync() => default;
            }

            public class OwnTransport(Connection connection) : Transport(connection)
            {
                public override Task ConnectAsync(string connectionString, CancellationToken cancellationToken = default) => Task.CompletedTask;
            }

            public static class ModuleExtensions
            {
                public static ValueTask DisposeAsync(this SessionModule module) => default;
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<TAnalyzer>(testCode, statements.Contains("{|#0:") ? [expected] : []);
    }
}
