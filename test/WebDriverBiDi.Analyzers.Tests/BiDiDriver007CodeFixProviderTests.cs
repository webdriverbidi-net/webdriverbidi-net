// <copyright file="BiDiDriver007CodeFixProviderTests.cs" company="WebDriverBiDi.NET Committers">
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
/// Tests for the BiDiDriver007 code fix provider.
/// </summary>
public class BiDiDriver007CodeFixProviderTests
{
    /// <summary>
    /// Tests that the code fix adds RunHandlerAsynchronously option.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithThreadSleep_CodeFixAddsRunHandlerAsynchronously()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            {|#0:Thread.Sleep(1000)|};
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            Thread.Sleep(1000);
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the fix names its argument when the call already passes one by name: a positional
    /// argument after a named one does not compile.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithNamedDescriptionArgument_CodeFixNamesTheOptionsArgument()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            {|#0:Thread.Sleep(1000)|};
                            return Task.CompletedTask;
                        }, description: "slow handler");
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            Thread.Sleep(1000);
                        }, description: "slow handler", handlerOptions: ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix replaces existing options parameter.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithExistingOptions_CodeFixReplacesWithRunHandlerAsynchronously()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            {|#0:Thread.Sleep(1000)|};
                            return Task.CompletedTask;
                        }, ObservableEventHandlerOptions.RunHandlerSynchronously);
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            Thread.Sleep(1000);
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix works with Task.Wait.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithTaskWait_CodeFixAddsRunHandlerAsynchronously()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            var task = Task.Delay(100);
                            {|#0:task.Wait()|};
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            var task = Task.Delay(100);
                            task.Wait();
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Wait()");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that when RunHandlerAsynchronously is already present on a non-async Task-returning lambda,
    /// the code fix converts the lambda to async (awaiting Task.Yield first) and keeps the option.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_NonAsyncTaskLambda_WithRunHandlerAsynchronously_CodeFixMakesHandlerAsync()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            {|#0:Thread.Sleep(1000)|};
                            return Task.CompletedTask;
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            Thread.Sleep(1000);
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Blocking operation 'Sleep()' detected in event handler. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' does not offload the synchronous body of a Task-returning handler; make the handler 'async' and await before the blocking work, or move the work into Task.Run.");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handler bound to the Action&lt;T&gt; overload only needs the option added, because the
    /// library queues the whole action to the thread pool.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_ActionLambda_CodeFixAddsRunHandlerAsynchronously()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            {|#0:Thread.Sleep(1000)|};
                        });
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            Thread.Sleep(1000);
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the async conversion rewrites nested 'return Task.CompletedTask;' to 'return;', nested
    /// 'return &lt;task&gt;;' to an awaited block, a trailing 'return &lt;task&gt;;' to 'await &lt;task&gt;;',
    /// and leaves nested lambdas and local functions untouched.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_NonAsyncTaskLambdaWithNestedReturns_CodeFixRewritesReturns()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            Func<Task> nested = () => { return Task.CompletedTask; };
                            Task Local() { return Task.CompletedTask; }
                            if (args == null)
                            {
                                return Task.CompletedTask;
                            }

                            if (args.ToString() == "skip")
                            {
                                return Task.Delay(1);
                            }

                            {|#0:Thread.Sleep(1000)|};
                            return nested();
                        });
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            Func<Task> nested = () => { return Task.CompletedTask; };
                            Task Local() { return Task.CompletedTask; }
                            if (args == null)
                            {
                                return;
                            }

                            if (args.ToString() == "skip")
                            {
                                {
                                    await Task.Delay(1);
                                    return;
                                }
                            }

                            Thread.Sleep(1000);
                            await nested();
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no code fix is offered (and no exception is thrown) when the diagnostic is reported
    /// inside a method passed as a method group, because the diagnostic is not enclosed by the
    /// AddObserver invocation; the provider is invoked directly because the diagnostic is non-local.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// Synthetic by necessity: this drives the code fix through <see cref="AnalyzerTestHelpers.AssertNoCodeActionAsync{TAnalyzer, TCodeFix}"/>,
    /// which builds an ad-hoc workspace that references only the base framework assemblies (not the real
    /// <c>WebDriverBiDi</c> assembly), so the analyzed source must supply its own stub types.
    /// </remarks>
    [Fact]
    public async Task EventHandler_AsyncMethodGroup_OffersNoCodeFix()
    {
        string source = BothOverloadStubs + """
            namespace TestApp
            {
                using System.Threading;
                using System.Threading.Tasks;
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(this.HandleAsync);
                    }

                    private async Task HandleAsync(LogEntryAddedEventArgs args)
                    {
                        await Task.Yield();
                        Thread.Sleep(1000);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(source, referenceWebDriverBiDi: false);
    }

    /// <summary>
    /// Tests that no code fix is offered for a method group resolving to a non-async Task-returning
    /// method (reported with the synchronous-body message), because the method declaration itself
    /// would have to change.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// Synthetic by necessity: this drives the code fix through <see cref="AnalyzerTestHelpers.AssertNoCodeActionAsync{TAnalyzer, TCodeFix}"/>,
    /// which builds an ad-hoc workspace that references only the base framework assemblies (not the real
    /// <c>WebDriverBiDi</c> assembly), so the analyzed source must supply its own stub types.
    /// </remarks>
    [Fact]
    public async Task EventHandler_NonAsyncTaskMethodGroup_OffersNoCodeFix()
    {
        string source = BothOverloadStubs + """
            namespace TestApp
            {
                using System.Threading;
                using System.Threading.Tasks;
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(this.Handle, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }

                    private Task Handle(LogEntryAddedEventArgs args)
                    {
                        Thread.Sleep(1000);
                        return Task.CompletedTask;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(source, referenceWebDriverBiDi: false);
    }

    /// <summary>
    /// In-source stand-ins for the driver, log module, and observable-event types used by the code-fix
    /// tests that run through <see cref="AnalyzerTestHelpers.GetCodeActionsAsync{TAnalyzer, TCodeFix}"/>.
    /// That helper builds an ad-hoc workspace referencing only the base framework assemblies, so those
    /// tests cannot use the real <c>WebDriverBiDi</c> assembly and rely on these stubs instead.
    /// </summary>
    private const string BothOverloadStubs = """
        using System;
        using System.Threading;
        using System.Threading.Tasks;

        namespace WebDriverBiDi
        {
            public class WebDriverBiDiEventArgs { }

            public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

            public enum ObservableEventHandlerOptions
            {
                None = 0,
                RunHandlerAsynchronously = 1
            }

            public class EventObserver<T> : IDisposable where T : WebDriverBiDiEventArgs
            {
                public void Dispose() { }
            }

            public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
            {
                public EventObserver<T> AddObserver(Action<T> handler, ObservableEventHandlerOptions options = ObservableEventHandlerOptions.None) => new EventObserver<T>();
                public EventObserver<T> AddObserver(Func<T, Task> handler, ObservableEventHandlerOptions options = ObservableEventHandlerOptions.None) => new EventObserver<T>();
            }

            public class LogModule
            {
                public ObservableEvent<LogEntryAddedEventArgs> OnEntryAdded { get; } = new ObservableEvent<LogEntryAddedEventArgs>();
            }

            public class BiDiDriver
            {
                public LogModule Log { get; } = new LogModule();
            }
        }

        """;

    /// <summary>
    /// Tests that an expression-bodied handler returning a conditional expression is rewritten to await the parenthesized conditional: <c>await cond ? a : b</c> would re-parse as <c>(await cond) ? a : b</c>.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_ExpressionBodiedConditional_CodeFixParenthesizesAwaitedExpression()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, Task<Task> pending)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => args == null ? Task.CompletedTask : {|#0:pending.Result|});
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, Task<Task> pending)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            await (args == null ? Task.CompletedTask : pending.Result);
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Result");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that <c>return cond ? Task.Delay(1) : Task.CompletedTask;</c> is awaited as a whole rather than being dropped because its text ends in <c>Task.CompletedTask</c>; also covers the binary, cast, switch and assignment operands that need parentheses under <c>await</c>, and the spellings of <c>Task.CompletedTask</c> that are dropped.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_ReturningConditionalWhoseSecondArmIsCompletedTask_CodeFixAwaitsWholeConditional()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    private static Task pending = Task.CompletedTask;

                    public void TestMethod(BiDiDriver driver, Task? maybe, object boxed, int mode)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            {|#0:Thread.Sleep(1)|};
                            if (mode == 1)
                            {
                                return mode > 0 ? Task.Delay(1) : Task.CompletedTask;
                            }

                            if (mode == 2)
                            {
                                return maybe ?? Task.CompletedTask;
                            }

                            if (mode == 3)
                            {
                                return (Task)boxed;
                            }

                            if (mode == 4)
                            {
                                return mode switch { 4 => Task.Delay(4), _ => Task.CompletedTask };
                            }

                            if (mode == 5)
                            {
                                return pending = Task.Delay(5);
                            }

                            if (mode == 6)
                            {
                                return (Task.CompletedTask);
                            }

                            if (mode == 7)
                            {
                                return System.Threading.Tasks.Task.CompletedTask;
                            }

                            if (mode == 8)
                            {
                                return TestApp.Holder.CompletedTask;
                            }

                            return Holder.CompletedTask;
                        });
                    }
                }

                public static class Holder
                {
                    public static Task CompletedTask => Task.CompletedTask;
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    private static Task pending = Task.CompletedTask;

                    public void TestMethod(BiDiDriver driver, Task? maybe, object boxed, int mode)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            Thread.Sleep(1);
                            if (mode == 1)
                            {
                                {
                                    await (mode > 0 ? Task.Delay(1) : Task.CompletedTask);
                                    return;
                                }
                            }

                            if (mode == 2)
                            {
                                {
                                    await (maybe ?? Task.CompletedTask);
                                    return;
                                }
                            }

                            if (mode == 3)
                            {
                                {
                                    await ((Task)boxed);
                                    return;
                                }
                            }

                            if (mode == 4)
                            {
                                {
                                    await (mode switch { 4 => Task.Delay(4), _ => Task.CompletedTask });
                                    return;
                                }
                            }

                            if (mode == 5)
                            {
                                {
                                    await (pending = Task.Delay(5));
                                    return;
                                }
                            }

                            if (mode == 6)
                            {
                                return;
                            }

                            if (mode == 7)
                            {
                                return;
                            }

                            if (mode == 8)
                            {
                                {
                                    await TestApp.Holder.CompletedTask;
                                    return;
                                }
                            }

                            await Holder.CompletedTask;
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }

                public static class Holder
                {
                    public static Task CompletedTask => Task.CompletedTask;
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no fix is offered for a handler passed as a method group declared in another file.
    /// The analyzer reports such a diagnostic at the AddObserver argument so that it appears where the
    /// handler was registered, which puts the argument -- not a lambda -- in front of the provider.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_CrossFileMethodGroup_OffersNoCodeFix()
    {
        string registrationSource = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public partial class Page
                {
                    public void Wire(BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(this.OnEntry);
                    }
                }
            }
            """;

        string handlerSource = """
            using System.Threading;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public partial class Page
                {
                    private void OnEntry(EntryAddedEventArgs args)
                    {
                        Thread.Sleep(1000);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(registrationSource, additionalSource: handlerSource);
    }

    /// <summary>
    /// Tests that for an async lambda with RunHandlerAsynchronously whose blocking call precedes its first await, the code fix inserts an await of Task.Yield() as the first statement.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambdaWithOption_BlockingBeforeFirstAwait_CodeFixAwaitsYieldFirst()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            {|#0:Thread.Sleep(1000)|};
                            await Task.Delay(10);
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            Thread.Sleep(1000);
                            await Task.Delay(10);
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Blocking operation 'Sleep()' can run before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') or move the work into Task.Run.");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that for an async lambda without the option whose blocking call precedes its first await, the code fix adds the option and inserts an await of Task.Yield() first, since the option alone would not move the call.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambdaWithoutOption_BlockingBeforeFirstAwait_CodeFixAwaitsYieldFirstAndAddsOption()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            {|#0:Thread.Sleep(1000)|};
                            await Task.Delay(10);
                        });
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            Thread.Sleep(1000);
                            await Task.Delay(10);
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that for an async lambda without the option whose blocking call follows its first await, the code fix only adds the option, which is enough to move the call off the dispatching thread.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambdaWithoutOption_BlockingAfterFirstAwait_CodeFixAddsOptionOnly()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Delay(10);
                            {|#0:Thread.Sleep(1000)|};
                        });
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Delay(10);
                            Thread.Sleep(1000);
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that for an expression-bodied async lambda with the option, the code fix converts the body to a block that awaits Task.Yield() and then evaluates the original expression, without awaiting it a second time.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncExpressionLambdaWithOption_BlockingInAwaitOperand_CodeFixConvertsToBlockAwaitingYieldFirst()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        Task<int> delay = Task.FromResult(10);
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args => await Task.Delay({|#0:delay.Result|}), ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        Task<int> delay = Task.FromResult(10);
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            await Task.Delay(delay.Result);
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Blocking operation 'Result' can run before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') or move the work into Task.Run.");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }
    /// <summary>
    /// Tests that the fix rewrites the handler when it is passed by name rather than positionally.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithNamedHandlerArgument_CodeFixRewritesThatHandler()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(handler: args =>
                        {
                            {|#0:Thread.Sleep(1000)|};
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(handler: async args =>
                        {
                            await Task.Yield();
                            Thread.Sleep(1000);
                        }, handlerOptions: ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the option the fix adds compiles in a file that has no using of the library's namespace.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_InFileWithoutLibraryUsing_CodeFixQualifiesTheOption()
    {
        string testCode = """
            using System.Threading;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(WebDriverBiDi.BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(args => {|#0:Thread.Sleep(10)|});
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(WebDriverBiDi.BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(args => Thread.Sleep(10), WebDriverBiDi.ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventHandler_WithOptionsInVariable_CodeFixKeepsTheVariable()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, ObservableEventHandlerOptions options)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            {|#0:Thread.Sleep(1000)|};
                            return Task.CompletedTask;
                        }, options);
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, ObservableEventHandlerOptions options)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            Thread.Sleep(1000);
                        }, options);
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Sleep()"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventHandler_ReturningTaskInsideLock_MakeAsyncNotOffered()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly object gate = new object();

                    public void TestMethod(BiDiDriver driver, Task pending)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            lock (this.gate)
                            {
                                Thread.Sleep(1000);
                                return pending;
                            }
                        });
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(testCode);
    }


    /// <summary>
    /// Tests that the fix is offered when the call is made through a conditional access, and when the
    /// handler lambda is written inside parentheses or a cast.
    /// </summary>
    /// <param name="call">The AddObserver call.</param>
    /// <param name="title">The title of the action expected.</param>
    /// <param name="expected">Text the fixed call must contain.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("maybe?.AddObserver(e => Thread.Sleep(1))", "Add RunHandlerAsynchronously option", "maybe?.AddObserver(e => Thread.Sleep(1), ")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver((Action<EntryAddedEventArgs>)(e => Thread.Sleep(1)))", "Add RunHandlerAsynchronously option", "(Action<EntryAddedEventArgs>)(e => Thread.Sleep(1)), ")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver((Func<EntryAddedEventArgs, Task>)(e => { Thread.Sleep(1); return Task.CompletedTask; }))", "Make handler async and add RunHandlerAsynchronously option", "(Func<EntryAddedEventArgs, Task>)(async e => { await ")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver((async e => { Thread.Sleep(1); await Task.Delay(1); }))", "Await Task.Yield() first and add RunHandlerAsynchronously option", "(async e => { await ")]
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

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(source, referenceWebDriverBiDi: true);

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
                        driver.Network.OnBeforeRequestSent.AddDataCollector(data => { task.Wait(); return true; });
                    });
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that the comments around the final return that the fix drops stay in the handler.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CommentsAroundTheReturnTheFixDrops_AreKept()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public void TestMethod(BiDiDriver driver, Task task)
                {
                    driver.Log.OnEntryAdded.AddObserver(e =>
                    {
                        Thread.Sleep(1);

                        // Nothing to wait for.
                        return Task.CompletedTask; // done
                    });
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("Thread.Sleep(1);\n\n            // Nothing to wait for.\n            // done\n        }", fixedText.ReplaceLineEndings("\n"));
    }

    /// <summary>
    /// Tests that a region or a pragma that ends at the final return the fix drops is still ended.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DirectivesAroundTheReturnTheFixDrops_AreKept()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public void TestMethod(BiDiDriver driver, Task task)
                {
                    driver.Log.OnEntryAdded.AddObserver(e =>
                    {
                        #region Work
                        Thread.Sleep(1);
                        #endregion
                        return Task.CompletedTask;
                    });
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("#endregion\n        }", fixedText.ReplaceLineEndings("\n"));
    }

    /// <summary>
    /// Tests that no fix is offered for a handler that returns by configuration, since only the active branch could
    /// be rewritten.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task HandlerWithConditionalDirective_OffersNoCodeFix()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public void TestMethod(BiDiDriver driver, Task task)
                {
                    driver.Log.OnEntryAdded.AddObserver(e =>
                    {
                        Thread.Sleep(1);
                        #if DEBUG
                        return task;
                        #else
                        return Task.CompletedTask;
                        #endif
                    });
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered where rewriting the handler would delete a comment.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("e => /* why */ Task.FromResult(task.Wait(1))")]
    [InlineData("e => Task.FromResult(task.Wait(1)) /* why */")]
    [InlineData("async e => /* why */ await Task.FromResult(task.Wait(1))")]
    [InlineData("e => { task.Wait(); return /* why */ Task.CompletedTask; }")]
    [InlineData("e => { if (task.IsCompleted) { return task /* why */; } task.Wait(); return Task.CompletedTask; }")]
    public async Task CommentTheFixWouldDelete_OffersNoCodeFix(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public void TestMethod(BiDiDriver driver, Task task)
                {
                    driver.Log.OnEntryAdded.AddObserver({{statement}});
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that an option that asks for the handler to run synchronously is replaced, and that the title says so.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("ObservableEventHandlerOptions.RunHandlerSynchronously")]
    public async Task HandlerWithAnExplicitSynchronousOption_GetsTheAsynchronousOption(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Script;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public void Run(BiDiDriver driver)
                {
                    driver.Log.OnEntryAdded.AddObserver(e => { Thread.Sleep(10); }, {{statement}});
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("{ Thread.Sleep(10); }, ObservableEventHandlerOptions.RunHandlerAsynchronously)", fixedText);
    }

    /// <summary>
    /// Tests that the title of a fix that only rewrites the handler does not say that it adds the option.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <param name="expected">Text the fixed code must contain.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("e => { Thread.Sleep(10); return Task.CompletedTask; }", "Make handler async")]
    [InlineData("async e => { Thread.Sleep(10); await Task.Delay(1); }", "Await Task.Yield() first")]
    public async Task HandlerThatHasTheOption_TitleDoesNotClaimToAddIt(string statement, string expected)
    {
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Script;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public void Run(BiDiDriver driver)
                {
                    driver.Log.OnEntryAdded.AddObserver({{statement}}, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        Assert.Equal(expected, Assert.Single(actions).Title);
        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("await Task.Yield();", fixedText);
    }

    /// <summary>
    /// Tests that no fix is offered for a handler that is not written at its own registration, when that registration
    /// is inside another handler: the fix would change the outer registration.
    /// </summary>
    /// <param name="handler">The declaration of the inner handler.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Func<BeforeRequestSentEventArgs, Task> inner = x => { Thread.Sleep(1); return Task.CompletedTask; };")]
    [InlineData("Func<BeforeRequestSentEventArgs, Task> inner = async x => { Thread.Sleep(1); await Task.Delay(1); };")]
    [InlineData("Task inner(BeforeRequestSentEventArgs x) { Thread.Sleep(1); return Task.CompletedTask; }")]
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

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that a handler whose body is a throw expression is given a throw statement.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("(Func<EntryAddedEventArgs, Task>)(e => throw new InvalidOperationException(pending.Result))")]
    [InlineData("async e => throw new InvalidOperationException(pending.Result)")]
    public async Task ThrowExpressionHandler_CodeFixWritesAThrowStatement(string handler)
    {
        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(CreateHandlerSource(handler), referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Matches(@"await Task\.Yield\(\);\s+throw new InvalidOperationException\(pending\.Result\);", fixedText);
    }

    /// <summary>
    /// Tests that no fix is offered for a handler that returns no task, which cannot be awaited.
    /// </summary>
    /// <param name="returned">The returned expression.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("null!")]
    [InlineData("default!")]
    public async Task HandlerReturningNoTask_OffersNoCodeFix(string returned)
    {
        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(CreateHandlerSource($"(Func<EntryAddedEventArgs, Task>)(e => {{ pending.Wait(); return {returned}; }})"));
    }

    private static string CreateHandlerSource(string handler)
    {
        return $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            public class TestClass
            {
                public void TestMethod(BiDiDriver driver, Task<string> pending)
                {
                    driver.Log.OnEntryAdded.AddObserver({{handler}});
                }
            }
            """;
    }

    /// <summary>
    /// Tests that a handler in a program written on one line, which has no line break to copy, is fixed.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="expected">The handler after the fix.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("e => { Thread.Sleep(1); return Task.CompletedTask; }", "async e => { await Task.Yield(); Thread.Sleep(1); }")]
    [InlineData("async e => Thread.Sleep(1)", "async e => { await Task.Yield(); Thread.Sleep(1); }")]
    public async Task ProgramOnOneLine_IsFixed(string handler, string expected)
    {
        string testCode = $"using System; using System.Threading; using System.Threading.Tasks; using WebDriverBiDi; BiDiDriver driver = new(); driver.Log.OnEntryAdded.AddObserver({handler});";

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains($"AddObserver({expected}", string.Join(" ", fixedText.Split((char[]?)null, System.StringSplitOptions.RemoveEmptyEntries)));
    }

    /// <summary>
    /// Tests that a comment in a handler does not keep the fix from being offered when it only adds the option, which
    /// leaves the handler as it is.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CommentInAHandlerTheFixDoesNotRewrite_IsKept()
    {
        string testCode = CreateHandlerSource("e => /* briefly */ pending.Wait()");

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("AddObserver(e => /* briefly */ pending.Wait(), ObservableEventHandlerOptions.RunHandlerAsynchronously)", fixedText);
    }
}
