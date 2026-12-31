// <copyright file="BiDiDriver023CodeFixProviderTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver023 code fix provider.
/// </summary>
public class BiDiDriver023CodeFixProviderTests
{
    // Self-contained stand-in types used only by the method-group test below, which drives the code
    // fix provider through AnalyzerTestHelpers.GetCodeActionsAsync. That helper builds its own ad-hoc
    // compilation and does not reference the real WebDriverBiDi assembly, so the analyzed source must
    // declare the driver, module, and observable-event types it uses in-source.
    private const string CommonStubs = """
        namespace WebDriverBiDi
        {
            using System;
            using System.Threading.Tasks;

            public class WebDriverBiDiEventArgs { }
            public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

            public enum ObservableEventHandlerOptions { None = 0, RunHandlerAsynchronously = 1 }

            public class EventObserver<T> : IDisposable where T : WebDriverBiDiEventArgs
            {
                public void Dispose() { }
            }

            public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
            {
                public EventObserver<T> AddObserver(Func<T, Task> handler) => new EventObserver<T>();
                public EventObserver<T> AddObserver(Func<T, Task> handler, ObservableEventHandlerOptions options) => new EventObserver<T>();
            }

            public abstract class Module
            {
                protected Module(IBiDiModuleHost executor) { }
                public abstract string ModuleName { get; }
            }

            public interface IBiDiModuleHost { }

            public class NavigateCommandResult { }
            public class NavigateCommandParameters
            {
                public NavigateCommandParameters(string contextId, string url) { }
            }

            public class BrowsingContextModule : Module
            {
                public BrowsingContextModule(IBiDiModuleHost executor) : base(executor) { }
                public override string ModuleName => "browsingContext";
                public Task<NavigateCommandResult> NavigateAsync(NavigateCommandParameters parameters) => Task.FromResult(new NavigateCommandResult());
            }

            public class LogModule
            {
                public ObservableEvent<LogEntryAddedEventArgs> OnEntryAdded { get; } = new ObservableEvent<LogEntryAddedEventArgs>();
            }

            public class BiDiDriver : IBiDiModuleHost
            {
                public BrowsingContextModule BrowsingContext { get; } = new BrowsingContextModule(null!);
                public LogModule Log { get; } = new LogModule();
            }
        }
        """;

    /// <summary>
    /// Tests that when RunHandlerAsynchronously is not yet present and the async handler issues the command
    /// before its first await, the code fix adds the option and inserts an await of Task.Yield() first,
    /// because the option alone would leave the command on the dispatching thread.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithModuleCommand_CodeFixAddsRunHandlerAsynchronously()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};
                        });
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyCodeFixTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer, BiDiDriver023_ModuleCommandInEventHandlerCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix replaces an existing options argument with RunHandlerAsynchronously, and
    /// inserts an await of Task.Yield() first because the command is issued before the handler's first await.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithExistingSynchronousOption_CodeFixReplacesWithRunHandlerAsynchronously()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};
                        }, ObservableEventHandlerOptions.RunHandlerSynchronously);
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyCodeFixTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer, BiDiDriver023_ModuleCommandInEventHandlerCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests FixableDiagnosticIds contains BIDI023.
    /// </summary>
    [Fact]
    public void FixableDiagnosticIds_ContainsBIDI023()
    {
        BiDiDriver023_ModuleCommandInEventHandlerCodeFixProvider provider = new();
        System.Collections.Immutable.ImmutableArray<string> ids = provider.FixableDiagnosticIds;

        Assert.Single(ids);
        Assert.Equal(BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId, ids[0]);
    }

    /// <summary>
    /// Tests GetFixAllProvider returns the batch fixer.
    /// </summary>
    [Fact]
    public void GetFixAllProvider_ReturnsBatchFixer()
    {
        BiDiDriver023_ModuleCommandInEventHandlerCodeFixProvider provider = new();
        Microsoft.CodeAnalysis.CodeFixes.FixAllProvider fixAllProvider = provider.GetFixAllProvider();

        Assert.NotNull(fixAllProvider);
        Assert.Equal(Microsoft.CodeAnalysis.CodeFixes.WellKnownFixAllProviders.BatchFixer, fixAllProvider);
    }

    /// <summary>
    /// Tests that when RunHandlerAsynchronously is already present on a non-async, expression-bodied
    /// Task-returning lambda, the code fix converts it to an async block lambda that awaits
    /// Task.Yield before issuing the command, and keeps the option.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_NonAsyncExpressionLambda_WithRunHandlerAsynchronously_CodeFixMakesHandlerAsync()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(
                            args => {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|},
                            ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(
                            async args =>
                            {
                                await Task.Yield();
                                await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                            },
                            ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Module command 'NavigateAsync' is called inside an event handler. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' does not offload the synchronous body of a Task-returning handler; make the handler 'async' so the command is issued from a continuation rather than on the dispatching thread.");

        RealAssemblyCodeFixTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer, BiDiDriver023_ModuleCommandInEventHandlerCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no code fix is offered (and no exception is thrown) when the module command is
    /// reported inside a method passed as a method group, because the diagnostic is not enclosed by
    /// the AddObserver invocation; the provider is invoked directly because the diagnostic is non-local.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_MethodGroup_OffersNoCodeFix()
    {
        string source = $$"""
            {{CommonStubs}}

            namespace TestApp
            {
                using System.Threading.Tasks;
                using WebDriverBiDi;

                public class TestClass
                {
                    private readonly BiDiDriver driver = new BiDiDriver();

                    public void TestMethod()
                    {
                        var observer = this.driver.Log.OnEntryAdded.AddObserver(this.HandleAsync);
                    }

                    private async Task HandleAsync(LogEntryAddedEventArgs args)
                    {
                        await this.driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer, BiDiDriver023_ModuleCommandInEventHandlerCodeFixProvider>(source, referenceWebDriverBiDi: false);
    }

    /// <summary>
    /// Tests that for an expression-bodied async lambda with RunHandlerAsynchronously that awaits a module
    /// command directly, the code fix converts the body to a block that awaits Task.Yield() first and keeps
    /// the command's await as written.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncExpressionLambda_WithRunHandlerAsynchronously_CodeFixAwaitsYieldFirst()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(
                            async args => await {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|},
                            ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(
                            async args =>
                            {
                                await Task.Yield();
                                await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                            },
                            ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver023_ModuleCommandInEventHandlerAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Module command 'NavigateAsync' can be issued before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') so the command is issued from a continuation.");

        RealAssemblyCodeFixTest<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer, BiDiDriver023_ModuleCommandInEventHandlerCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }


    /// <summary>
    /// Tests that the fix is offered when the call is made through a conditional access, and when the
    /// handler lambda is written inside parentheses or a cast, and that a handler that already awaits before its
    /// command is given only the option.
    /// </summary>
    /// <param name="call">The AddObserver call.</param>
    /// <param name="title">The title of the action expected.</param>
    /// <param name="expected">Text the fixed call must contain.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("maybe?.AddObserver(e => driver.Session.StatusAsync())", "Make handler async and add RunHandlerAsynchronously option", "maybe?.AddObserver(async e =>")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver((Func<EntryAddedEventArgs, Task>)(e => driver.Session.StatusAsync()))", "Make handler async and add RunHandlerAsynchronously option", "(Func<EntryAddedEventArgs, Task>)(async e =>")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(((Func<EntryAddedEventArgs, Task>)(async e => await driver.Session.StatusAsync())))", "Await Task.Yield() first and add RunHandlerAsynchronously option", "((Func<EntryAddedEventArgs, Task>)(async e =>")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(async e => { await Task.Delay(1); await driver.Session.StatusAsync(); })", "Add RunHandlerAsynchronously option", "async e => { await Task.Delay(1); await driver.Session.StatusAsync(); }, ")]
    public async Task ConditionalAccessCallOrWrappedLambda_IsFixed(string call, string title, string expected)
    {
        string source = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, ObservableEvent<EntryAddedEventArgs>? maybe)
                    {
                        {{call}};
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer, BiDiDriver023_ModuleCommandInEventHandlerCodeFixProvider>(source, referenceWebDriverBiDi: true);

        CodeAction action = Assert.Single(actions);
        Assert.Equal(title, action.Title);
        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(action, document);
        Assert.Contains(expected, fixedText);
        Assert.Contains("ObservableEventHandlerOptions.RunHandlerAsynchronously)", fixedText);
    }

    /// <summary>
    /// Tests that no fix is offered for an operation in a data collector filter, which takes no handler options, when
    /// the collector is created inside a handler.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OperationInFilterNestedInHandler_OffersNoCodeFix()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public void TestMethod(BiDiDriver driver, Task task)
                {
                    driver.Log.OnEntryAdded.AddObserver(e =>
                    {
                        driver.Network.OnBeforeRequestSent.AddDataCollector(data => { driver.Session.StatusAsync(); return true; });
                    });
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer, BiDiDriver023_ModuleCommandInEventHandlerCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered for a handler that is not written at its own registration, when that registration
    /// is inside another handler: the fix would change the outer registration.
    /// </summary>
    /// <param name="handler">The declaration of the inner handler.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Func<BeforeRequestSentEventArgs, Task> inner = x => { _ = driver.Session.StatusAsync(); return Task.CompletedTask; };")]
    [InlineData("Func<BeforeRequestSentEventArgs, Task> inner = async x => { _ = driver.Session.StatusAsync(); await Task.Delay(1); };")]
    [InlineData("Task inner(BeforeRequestSentEventArgs x) { _ = driver.Session.StatusAsync(); return Task.CompletedTask; }")]
    public async Task HandlerDeclaredInsideAnotherHandler_OffersNoCodeFix(string handler)
    {
        string testCode = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Network;

            public class TestClass
            {
                public void TestMethod(BiDiDriver driver)
                {
                    driver.Log.OnEntryAdded.AddObserver(e =>
                    {
                        {{handler}}
                        driver.Network.OnBeforeRequestSent.AddObserver(inner);
                    });
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer, BiDiDriver023_ModuleCommandInEventHandlerCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that a handler is made asynchronous only where awaiting what it returned does the same: its own
    /// <c>catch</c> did not see the failure of a returned task, and a captured task held the command's result.
    /// </summary>
    /// <param name="statements">The statements that register the handler.</param>
    /// <param name="isOffered">Whether the fix is offered.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { try { return driver.Session.EndAsync(); } catch (Exception) { return Task.CompletedTask; } });", false)]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { try { if (flag) { return driver.Session.EndAsync(); } } catch (Exception) { } return Task.CompletedTask; });", false)]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { try { return Task.CompletedTask; } catch (Exception) { return driver.Session.EndAsync(); } });", true)]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { try { return driver.Session.EndAsync(); } finally { Console.WriteLine(); } });", true)]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { try { Console.WriteLine(); } catch (Exception) { } return driver.Session.EndAsync(); });", true)]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => driver.Session.StatusAsync());", true)]
    [InlineData("_ = driver.Log.OnEntryAdded.AddObserver(e => driver.Session.StatusAsync());", true)]
    [InlineData("var observer = driver.Log.OnEntryAdded.AddObserver(e => driver.Session.StatusAsync()); observer.Dispose();", true)]
    [InlineData("var observer = driver.Log.OnEntryAdded.AddObserver(e => driver.Session.StatusAsync()); observer?.Dispose();", true)]
    [InlineData("using var observer = (driver.Log.OnEntryAdded.AddObserver(e => driver.Session.StatusAsync()))!;", true)]
    [InlineData("using (var observer = driver?.Log.OnEntryAdded.AddObserver(e => driver.Session.StatusAsync())) { }", true)]
    [InlineData("var observer = driver.Log.OnEntryAdded.AddObserver(e => driver.Session.StatusAsync()); observer.StartCapturingTasks();", false)]
    [InlineData("var observer = driver.Log.OnEntryAdded.AddObserver(e => { return driver.Session.StatusAsync(); }); observer.StartCapturingTasks();", false)]
    [InlineData("var observer = driver.Log.OnEntryAdded.AddObserver(e => flag ? driver.Session.StatusAsync() : Task.CompletedTask); observer?.StartCapturingTasks();", false)]
    [InlineData("var observer = driver.Log.OnEntryAdded.AddObserver(e => driver.Session.StatusAsync()); Keep(observer);", false)]
    [InlineData("this.kept = driver.Log.OnEntryAdded.AddObserver(e => driver.Session.StatusAsync());", false)]
    [InlineData("var observer = driver.Log.OnEntryAdded.AddObserver(e => { _ = driver.Session.StatusAsync(); return Task.Delay(1); }); observer.StartCapturingTasks();", true)]
    public async Task HandlerIsMadeAsynchronous_OnlyWhereReturningAndAwaitingDoTheSame(string statements, bool isOffered)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            public class TestClass
            {
                private EventObserver<EntryAddedEventArgs> kept;

                public void TestMethod(BiDiDriver driver, bool flag)
                {
                    {{statements}}
                }

                private static void Keep(EventObserver<EntryAddedEventArgs> observer) { }
            }
            """;

        AnalyzerTestHelpers.CodeActionsResult result = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver023_ModuleCommandInEventHandlerAnalyzer, BiDiDriver023_ModuleCommandInEventHandlerCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        Assert.Equal(isOffered ? 1 : 0, result.Actions.Count);
    }
}
