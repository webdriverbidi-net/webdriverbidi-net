// <copyright file="BiDiDriver007AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Collections.Immutable;
using System.IO;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver007 analyzer that detects blocking operations in event handlers.
/// </summary>
public class BiDiDriver007AnalyzerTests
{
    /// <summary>
    /// Tests that an options argument whose type is named ObservableEventHandlerOptions but is not
    /// backed by <see cref="int"/> (a same-named type from another assembly) is not mistaken for the
    /// real option, so the blocking call is still reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// Synthetic by necessity: this keeps a hand-written stub because the real
    /// <c>ObservableEventHandlerOptions</c> is <see cref="int"/>-backed. A <c>long</c>-backed enum with
    /// the same name is the only way to drive the option resolution's <c>constantValue.Value is int and 1</c>
    /// defensive branch (a value of <c>long</c> 1 is not <c>int</c> 1), which cannot be reproduced against
    /// the real assembly.
    /// </remarks>
    [Fact]
    public async Task EventHandler_WithNonIntBackedOptionsType_ReportsWarning()
    {
        // The option resolution matches the options type by name and reads its constant value; a value
        // that is not an int (here a long-backed enum) must not be treated as RunHandlerAsynchronously.
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class WebDriverBiDiEventArgs { }

                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public enum ObservableEventHandlerOptions : long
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
                    public EventObserver<T> AddObserver(Func<T, Task> handler) => new EventObserver<T>();
                    public EventObserver<T> AddObserver(Func<T, Task> handler, ObservableEventHandlerOptions options) => new EventObserver<T>();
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

            namespace TestApp
            {
                using System.Threading;
                using WebDriverBiDi;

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

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        CSharpAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a blocking operation is still reported when the handler is registered with an explicit
    /// options value other than RunHandlerAsynchronously.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithExplicitNonAsyncOption_ReportsWarning()
    {
        // A handler registered with an options value that is a constant other than RunHandlerAsynchronously
        // (here RunHandlerSynchronously = 0) does not opt into asynchronous dispatch, so the blocking call
        // is still reported. This exercises the constant-but-not-1 path of the option resolution.
        string test = """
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

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Thread.Sleep in event handlers reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithThreadSleep_ReportsWarning()
    {
        string test = """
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

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Task.Wait in event handlers reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithTaskWait_ReportsWarning()
    {
        string test = """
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

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Wait()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that .Result property access in event handlers reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithTaskResult_ReportsWarning()
    {
        string test = """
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
                            var task = Task.FromResult(42);
                            var value = {|#0:task.Result|};
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Result");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a non-async Task-returning lambda with RunHandlerAsynchronously still reports blocking
    /// operations, using the message that explains the option does not offload a synchronous body.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_NonAsyncTaskLambda_WithRunHandlerAsynchronouslyOption_ReportsSynchronousBodyWarning()
    {
        string test = """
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

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Blocking operation 'Sleep()' detected in event handler. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' does not offload the synchronous body of a Task-returning handler; make the handler 'async' and await before the blocking work, or move the work into Task.Run.");
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an async lambda with RunHandlerAsynchronously does not report a diagnostic, because
    /// the blocking work runs in a continuation off the dispatching thread.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambda_WithRunHandlerAsynchronouslyOption_NoDiagnostic()
    {
        string test = """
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

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handler bound to the Action&lt;T&gt; overload with RunHandlerAsynchronously does not
    /// report a diagnostic, because the library queues the whole action to the thread pool.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_ActionLambda_WithRunHandlerAsynchronouslyOption_NoDiagnostic()
    {
        string test = """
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

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a method group resolving to an async method with RunHandlerAsynchronously does not
    /// report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncMethodGroup_WithRunHandlerAsynchronouslyOption_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(this.HandleAsync, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }

                    private async Task HandleAsync(EntryAddedEventArgs args)
                    {
                        await Task.Yield();
                        Thread.Sleep(1000);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a method group resolving to a non-async Task-returning method with RunHandlerAsynchronously
    /// still reports blocking operations in the method body.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_NonAsyncTaskMethodGroup_WithRunHandlerAsynchronouslyOption_ReportsSynchronousBodyWarning()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(this.Handle, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }

                    private Task Handle(EntryAddedEventArgs args)
                    {
                        {|#0:Thread.Sleep(1000)|};
                        return Task.CompletedTask;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Blocking operation 'Sleep()' detected in event handler. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' does not offload the synchronous body of a Task-returning handler; make the handler 'async' and await before the blocking work, or move the work into Task.Run.");
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a delegate-typed property passed as the handler with RunHandlerAsynchronously does not
    /// report a diagnostic, because neither the handler kind nor its body can be resolved.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_DelegateProperty_WithRunHandlerAsynchronouslyOption_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private Func<EntryAddedEventArgs, Task> Handler { get; } = args => Task.CompletedTask;

                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(this.Handler, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a non-async handler wrapped in a cast expression with RunHandlerAsynchronously is reported as the
    /// bare lambda is: the cast does not change the handler.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_CastLambda_WithRunHandlerAsynchronouslyOption_ReportsSynchronousBodyWarning()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver((Func<EntryAddedEventArgs, Task>)(args =>
                        {
                            {|#0:Thread.Sleep(1000)|};
                            return Task.CompletedTask;
                        }), ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Blocking operation 'Sleep()' detected in event handler. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' does not offload the synchronous body of a Task-returning handler; make the handler 'async' and await before the blocking work, or move the work into Task.Run."));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that GetAwaiter().GetResult() pattern reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithGetAwaiterGetResult_ReportsWarning()
    {
        string test = """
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
                            {|#0:task.GetAwaiter().GetResult()|};
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("GetResult()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a blocking operation in a data collector's filter is reported, with the message that
    /// fits a filter: it runs on the dispatching thread and takes no handler options.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddDataCollectorFilter_WithBlockingOperation_ReportsWarning()
    {
        string test = """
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
                        var collector = driver.Log.OnEntryAdded.AddDataCollector(args =>
                        {
                            {|#0:Thread.Sleep(1000)|};
                            return true;
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Blocking operation 'Sleep()' detected in a data collector filter. The filter decides whether to keep an event and runs on the thread dispatching it; it takes no handler options, so the work cannot be offloaded. Keep the filter to a test of the event data and do the work where the collected data is read.");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a filter that only tests the event data is not reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddDataCollectorFilter_WithoutBlockingOperation_NoDiagnostic()
    {
        string test = """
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
                        var collector = driver.Log.OnEntryAdded.AddDataCollector(args => args.Level == WebDriverBiDi.Log.LogLevel.Error);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a collector added with no filter at all is not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddDataCollectorWithoutFilter_NoDiagnostic()
    {
        string test = """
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
                        var collector = driver.Log.OnEntryAdded.AddDataCollector();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that method returning non-EventObserver is not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// Synthetic by necessity: the real <c>AddObserver</c> overloads always return
    /// <c>EventObserver&lt;T&gt;</c>. A stub whose <c>AddObserver</c> returns <c>void</c> is the only way to
    /// exercise the analyzer's <c>ReturnType is not INamedTypeSymbol { Name: "EventObserver" }</c> early-out,
    /// so it cannot be reproduced against the real assembly.
    /// </remarks>
    [Fact]
    public async Task MethodReturningNonEventObserver_NoDiagnostic()
    {
        string test = """
                using System;
                using System.Threading;
                using System.Threading.Tasks;

                namespace WebDriverBiDi
                {
                public class WebDriverBiDiEventArgs { }

                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public void AddObserver(Func<T, Task> handler) { }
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

            namespace TestApp
            {
                using System.Threading;
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            Thread.Sleep(1000);
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that parenthesized lambda expressions are analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParenthesizedLambda_WithBlockingOperation_ReportsWarning()
    {
        string test = """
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
                        var observer = driver.Log.OnEntryAdded.AddObserver((args) =>
                        {
                            {|#0:Thread.Sleep(1000)|};
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that multiple blocking operations report multiple warnings.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithMultipleBlockingOperations_ReportsMultipleWarnings()
    {
        string test = """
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
                            {|#0:Thread.Sleep(100)|};
                            var task = Task.FromResult(42);
                            var result = {|#1:task.Result|};
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected1 = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        DiagnosticResult expected2 = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(1)
            .WithArguments("Result");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected1);
        testState.ExpectedDiagnostics.Add(expected2);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that named methods with blocking operations report a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NamedMethod_WithThreadSleep_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private Task HandleLogEntry(EntryAddedEventArgs args)
                    {
                        {|#0:Thread.Sleep(1000)|};
                        return Task.CompletedTask;
                    }

                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(HandleLogEntry);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that named methods with Task.Wait report a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NamedMethod_WithTaskWait_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private Task HandleLogEntry(EntryAddedEventArgs args)
                    {
                        var task = Task.Delay(100);
                        {|#0:task.Wait()|};
                        return Task.CompletedTask;
                    }

                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(HandleLogEntry);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Wait()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that named methods with Task.Result report a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NamedMethod_WithTaskResult_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private Task HandleLogEntry(EntryAddedEventArgs args)
                    {
                        var task = Task.FromResult(42);
                        var value = {|#0:task.Result|};
                        return Task.CompletedTask;
                    }

                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(HandleLogEntry);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Result");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that named methods with no blocking operations do not report a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NamedMethod_WithNoBlockingOperations_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private async Task HandleLogEntry(EntryAddedEventArgs args)
                    {
                        Console.WriteLine(args.Text);
                        await Task.Delay(100);
                    }

                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(HandleLogEntry);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that member access method references with blocking operations report a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MemberAccessMethodReference_WithBlockingOperation_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private Task HandleLogEntry(EntryAddedEventArgs args)
                    {
                        {|#0:Thread.Sleep(500)|};
                        return Task.CompletedTask;
                    }

                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(this.HandleLogEntry);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests SupportedDiagnostics property.
    /// </summary>
    [Fact]
    public void SupportedDiagnostics_ContainsBIDI007()
    {
        BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer analyzer = new();
        System.Collections.Immutable.ImmutableArray<Microsoft.CodeAnalysis.DiagnosticDescriptor> diagnostics = analyzer.SupportedDiagnostics;

        // Four descriptors share the ID: the default message, the message used when
        // RunHandlerAsynchronously is present but the handler body is synchronous, the message used
        // when the option is present and the operation runs before an async handler's first await, and
        // the message for a data collector's filter, which has no such option.
        Assert.Equal(4, diagnostics.Length);
        Assert.All(diagnostics, descriptor => Assert.Equal(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, descriptor.Id));
    }

    /// <summary>
    /// Tests GetFixAllProvider property.
    /// </summary>
    [Fact]
    public void GetFixAllProvider_ReturnsBatchFixer()
    {
        BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider provider = new();
        Microsoft.CodeAnalysis.CodeFixes.FixAllProvider fixAllProvider = provider.GetFixAllProvider();

        Assert.NotNull(fixAllProvider);
        Assert.Equal(Microsoft.CodeAnalysis.CodeFixes.WellKnownFixAllProviders.BatchFixer, fixAllProvider);
    }

    /// <summary>
    /// Tests FixableDiagnosticIds property.
    /// </summary>
    [Fact]
    public void FixableDiagnosticIds_ContainsBIDI007()
    {
        BiDiDriver007_BlockingOperationsInEventHandlersCodeFixProvider provider = new();
        System.Collections.Immutable.ImmutableArray<string> ids = provider.FixableDiagnosticIds;

        Assert.Single(ids);
        Assert.Equal(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, ids[0]);
    }

    /// <summary>
    /// Tests that AddObserver invoked via delegate is not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// Synthetic by necessity: the real <c>AddObserver</c> overloads carry optional parameters, so the
    /// method group cannot convert to a single-argument <c>Func&lt;Func&lt;T, Task&gt;, EventObserver&lt;T&gt;&gt;</c>.
    /// A single-parameter stub overload is the only way to bind <c>AddObserver</c> to such a delegate and
    /// exercise the "invocation is not a member access" early-out.
    /// </remarks>
    [Fact]
    public async Task AddObserver_ViaDelegate_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class WebDriverBiDiEventArgs { }

                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class EventObserver<T> : IDisposable where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public EventObserver<T> AddObserver(Func<T, Task> handler) => new EventObserver<T>();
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

            namespace TestApp
            {
                using System.Threading;
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        Func<Func<LogEntryAddedEventArgs, Task>, EventObserver<LogEntryAddedEventArgs>> addObserverFunc = driver.Log.OnEntryAdded.AddObserver;
                        var observer = addObserverFunc(args =>
                        {
                            Thread.Sleep(1000);
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver with unresolved method symbol is not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// Synthetic by necessity: the real <c>ObservableEvent&lt;T&gt;</c> always exposes <c>AddObserver</c>, so
    /// the call always binds to a method symbol. A stub whose <c>ObservableEvent</c> declares no
    /// <c>AddObserver</c> is the only way to drive the "no method symbol" early-out (the call then reports
    /// CS1061), which cannot be reproduced against the real assembly.
    /// </remarks>
    [Fact]
    public async Task AddObserver_UnresolvedMethod_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class WebDriverBiDiEventArgs { }

                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class EventObserver<T> : IDisposable where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    // No AddObserver method defined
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

            namespace TestApp
            {
                using System.Threading;
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.{|CS1061:AddObserver|}(args =>
                        {
                            Thread.Sleep(1000);
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an <c>AddObserver</c> whose handler parameter is optional and omitted is not analyzed.
    /// </summary>
    /// <remarks>
    /// Synthetic for the same reason as the parameterless stub below: no real overload makes the handler
    /// optional, and a declared-but-absent handler argument is reachable no other way.
    /// </remarks>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OptionalHandlerOmitted_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class WebDriverBiDiEventArgs { }

                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class EventObserver<T> : IDisposable where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public EventObserver<T> AddObserver(Func<T, Task>? handler = null) => new EventObserver<T>();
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

            namespace TestApp
            {
                using System.Threading;
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver();
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver with no arguments is not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// Synthetic by necessity: every real <c>AddObserver</c> overload requires a handler argument, so a
    /// zero-argument call does not compile. A stub with a parameterless <c>AddObserver</c> is the only way
    /// to reach the analyzer's "no handler argument" early-out, which cannot be reproduced against the real
    /// assembly.
    /// </remarks>
    [Fact]
    public async Task AddObserver_NoArguments_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class WebDriverBiDiEventArgs { }

                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class EventObserver<T> : IDisposable where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public EventObserver<T> AddObserver() => new EventObserver<T>();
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

            namespace TestApp
            {
                using System.Threading;
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver();
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that handler with expression body method is analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ExpressionBodyMethod_WithBlockingOperation_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private Task HandleLogEntry(EntryAddedEventArgs args)
                    {
                        {|#0:Thread.Sleep(100)|};
                        return Task.CompletedTask;
                    }

                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(HandleLogEntry);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that local function with blocking operation reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task LocalFunction_WithBlockingOperation_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        Task HandleLogEntry(EntryAddedEventArgs args)
                        {
                            {|#0:Thread.Sleep(100)|};
                            return Task.CompletedTask;
                        }

                        var observer = driver.Log.OnEntryAdded.AddObserver(HandleLogEntry);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that invocations with unresolved method symbols in handler body are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task HandlerBody_WithUnresolvedMethodInvocation_NoDiagnostic()
    {
        string test = """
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
                            {|CS0103:NonExistentMethod|}();
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that simple lambda expression without block body is handled.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SimpleLambdaExpression_WithoutBlockBody_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that expression with Task.Result in simple expression body is detected.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SimpleLambda_WithExpressionBodyTaskResult_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var task = Task.FromResult(42);
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.FromResult({|#0:task.Result|}));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Result");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handler which is a method from a compiled assembly (no source, so no syntax
    /// references) does not report a diagnostic, exercising the guard in
    /// <c>GetMethodBodyFromSymbol</c> for an empty <c>DeclaringSyntaxReferences</c>.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// Synthetic by construction: it compiles a purpose-built assembly so the handler method symbol has
    /// no <c>DeclaringSyntaxReferences</c> when analyzed from the test project. That assembly declares
    /// its stand-in types in the <c>WebDriverBiDi</c> namespace, because the analyzer requires the
    /// library's own namespace before it will treat a type named <c>EventObserver</c> as this library's
    /// — which is exactly the situation being modelled: the library referenced as a compiled assembly.
    /// </remarks>
    [Fact]
    public async Task AddObserver_WithCompiledAssemblyMethodReference_DoesNotReportDiagnostic()
    {
        // Build a compiled assembly containing the handler method, so the symbol has
        // no DeclaringSyntaxReferences when analyzed from the test project.
        string librarySource = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class WebDriverBiDiEventArgs { }
                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class EventObserver<T> : IDisposable where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public EventObserver<T> AddObserver(Func<T, Task> handler) => new EventObserver<T>();
                }

                public class LogModule
                {
                    public ObservableEvent<LogEntryAddedEventArgs> OnEntryAdded { get; } = new();
                }

                public class BiDiDriver
                {
                    public LogModule Log { get; } = new();
                }

                public class HandlerHelper
                {
                    public static Task Handle(LogEntryAddedEventArgs e) => Task.CompletedTask;
                }
            }
            """;

        SyntaxTree tree = CSharpSyntaxTree.ParseText(librarySource, cancellationToken: TestContext.Current.CancellationToken);
        ImmutableArray<MetadataReference> netRefs = await ReferenceAssemblies.Net.Net100.ResolveAsync(LanguageNames.CSharp, TestContext.Current.CancellationToken);
        CSharpCompilation compilation = CSharpCompilation.Create(
            "FakeHandlerLib",
            [tree],
            netRefs,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using MemoryStream stream = new();
        compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
        stream.Position = 0;
        MetadataReference libRef = MetadataReference.CreateFromStream(stream);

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
                        // Handler is a method from a compiled assembly — no syntax references
                        using EventObserver<LogEntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(HandlerHelper.Handle);
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = testCode,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.TestState.AdditionalReferences.Add(libRef);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an expression-bodied local function reference as handler is analysed —
    /// exercises the LocalFunctionStatementSyntax ExpressionBody path of
    /// GetMethodBodyFromSymbol (AnalyzerSymbolHelpers line 113 false arm, ExpressionBody).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithExpressionBodiedLocalFunctionReference_NoBlockingOp_DoesNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        // Expression-bodied local function (null Body, non-null ExpressionBody).
                        Task Handle(EntryAddedEventArgs e) => Task.CompletedTask;

                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(Handle);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a late-bound <c>GetAwaiter().GetResult()</c> chain is not reported. Because the
    /// receiver is <c>dynamic</c>, the whole chain is late-bound, so the outer <c>GetResult</c>
    /// call itself binds to no method symbol and the rule stops before it inspects the receiver.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithGetResultOnDynamicGetAwaiter_DoesNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(async (e) =>
                            {
                                // Late-bound: neither GetAwaiter() nor GetResult() binds to a method.
                                dynamic d = Task.CompletedTask;
                                d.GetAwaiter().GetResult();
                                await Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Tests GetResult on non-GetAwaiter method (exercises false branch).</summary>
    [Fact]
    public async Task EventHandler_WithGetResultOnNonGetAwaiterMethod_DoesNotReportDiagnostic()
    {
        // GetResult called where the preceding call is NOT named "GetAwaiter" —
        // exercises getAwaiterSymbol?.Name != "GetAwaiter" (line 141 false branch).
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public struct CustomRunner
                {
                    public int GetResult() => 0;
                }

                public struct CustomHolder
                {
                    // Method is NOT named "GetAwaiter" — exercises line 141 false branch.
                    public CustomRunner PrepareResult() => new CustomRunner();
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(async (e) =>
                            {
                                // PrepareResult().GetResult() — predecessor method is NOT "GetAwaiter".
                                CustomHolder h = new CustomHolder();
                                int result = h.PrepareResult().GetResult();
                                await Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that accessing <c>.Result</c> on a <c>dynamic</c> receiver does not report a
    /// diagnostic. A <c>dynamic</c> expression does have a type symbol, but its name is "dynamic"
    /// rather than "Task", so the receiver-type check rejects it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithResultOnDynamicType_DoesNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(async (e) =>
                            {
                                // The receiver's type symbol is `dynamic`, which is not `Task`.
                                dynamic d = Task.FromResult(42);
                                var result = d.Result;
                                await Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Tests .Result on non-Task type (name not "Task" — false branch).</summary>
    [Fact]
    public async Task EventHandler_WithResultOnNonTaskType_DoesNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class Container
                {
                    public int Result { get; set; }
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(async (e) =>
                            {
                                // .Result on a Container (not Task) — expressionType.Name != "Task".
                                Container c = new Container();
                                int val = c.Result;
                                await Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a delegate variable as handler does not report a diagnostic.
    /// </summary>
    [Fact]
    public async Task AddObserver_WithDelegateVariable_DoesNotReportDiagnostic()
    {
        // The handler is a parameter of type Func<T, Task>, whose body this code cannot see, so
        // GetHandlerBody returns null.
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, Func<EntryAddedEventArgs, Task> handler)
                    {
                        // handler is a parameter — GetHandlerBody returns null for it.
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(handler);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that <c>Thread.Join()</c>, which blocks the calling thread until another thread ends,
    /// is reported like <c>Thread.Sleep()</c>.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithThreadJoin_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(async (e) =>
                            {
                                Thread thread = new Thread(() => { });
                                {|#0:thread.Join()|};
                                await Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Join()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Task.WaitAll (not Task.Wait) in a handler does not report a
    /// diagnostic — exercises the Task.methodName != "Wait" short-circuit (line 130).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithTaskDelay_DoesNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(async (e) =>
                            {
                                // Task.Delay (not Task.Wait) — exercises line 130 false branch.
                                await Task.Delay(1);
                            });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that calling AddObserver on a type that returns something other than
    /// EventObserver does not report a diagnostic — exercises the
    /// methodSymbol.ReturnType.Name != "EventObserver" branch (line 76).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// Synthetic by necessity: the real <c>AddObserver</c> overloads always return
    /// <c>EventObserver&lt;T&gt;</c>. A stub whose <c>AddObserver</c> returns a different named type
    /// (<c>SomeTracker</c>) is the only way to exercise the <c>ReturnType.Name != "EventObserver"</c> branch.
    /// </remarks>
    [Fact]
    public async Task AddObserver_ReturningNonObserverType_DoesNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class WebDriverBiDiEventArgs { }
                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class SomeTracker { }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    // Returns SomeTracker instead of EventObserver<T>.
                    public SomeTracker AddObserver(Func<T, Task> handler) => new SomeTracker();
                }

                public class LogModule
                {
                    public ObservableEvent<LogEntryAddedEventArgs> OnEntryAdded { get; } = new();
                }

                public class BiDiDriver
                {
                    public LogModule Log { get; } = new();
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(async (e) => {
                            await Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an expression-bodied method reference handler is analysed — exercises
    /// the MethodDeclarationSyntax expression-body path (Body == null, ExpressionBody != null)
    /// of GetMethodBodyFromSymbol (AnalyzerSymbolHelpers line 113/114).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithExpressionBodiedMethodReference_NoBlockingOp_DoesNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    // Expression-bodied method reference — MethodDeclarationSyntax with null Body.
                    private static Task HandleEntry(EntryAddedEventArgs e) => Task.CompletedTask;

                    public void TestMethod(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(HandleEntry);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a local-function method reference passed as handler is analysed for
    /// blocking operations — exercises the LocalFunctionStatementSyntax branch of
    /// GetMethodBodyFromSymbol (AnalyzerSymbolHelpers line 113).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithLocalFunctionReference_WithBlockingOp_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        // Local function as handler — exercises LocalFunctionStatementSyntax path.
                        async Task Handle(EntryAddedEventArgs e)
                        {
                            {|#0:Thread.Sleep(100)|};
                        }

                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(Handle);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handler resolved to a declaration with neither a block body nor an expression
    /// body (an interface method declaration) is skipped rather than crashing.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithInterfaceMethodReference_DoesNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public interface IHandler
                {
                    // A declaration only: Body and ExpressionBody are both null.
                    Task HandleAsync(EntryAddedEventArgs e);
                }

                public class TestClass
                {
                    public void Setup(BiDiDriver driver, IHandler handler)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(handler.HandleAsync);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a <c>GetResult()</c> call whose receiver is an invocation other than
    /// <c>GetAwaiter()</c>, and a <c>.Result</c> access on a type other than <c>Task</c>, are both
    /// left alone.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task LookalikeGetResultAndResultMembers_DoNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class Holder
                {
                    public string Result { get; } = string.Empty;

                    public void GetResult() { }
                }

                public class TestClass
                {
                    private static Holder GetHolder() => new Holder();

                    public void Setup(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(e =>
                            {
                                // GetResult() whose receiver is an invocation that is not GetAwaiter().
                                GetHolder().GetResult();

                                // A .Result access on a type that is not Task.
                                Holder holder = new Holder();
                                string value = holder.Result;
                                System.Console.WriteLine(value);
                                return Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a member access named <c>Result</c> whose qualifier is a namespace is skipped.
    /// The name check is purely syntactic, so the rule then asks for the qualifier's type, and a
    /// namespace has none.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ResultMemberOnNamespaceQualifier_DoesNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public static class Result
                {
                    public static string Value { get; } = string.Empty;
                }

                public class TestClass
                {
                    public void Setup(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(e =>
                            {
                                // Within `TestApp.Result.Value`, the inner member access is named
                                // "Result" and its qualifier is the TestApp namespace.
                                string value = TestApp.Result.Value;
                                System.Console.WriteLine(value);
                                return Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that <c>GetResult()</c> called on a function-pointer invocation is skipped. A function
    /// pointer call has a result type, so the outer <c>GetResult</c> binds, but the call itself has
    /// no method symbol for the rule to inspect.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task GetResultOnFunctionPointerInvocation_DoesNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class Holder
                {
                    public void GetResult() { }
                }

                public class TestClass
                {
                    private static Holder MakeHolder() => new Holder();

                    public unsafe void Setup(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(e =>
                            {
                                // A function-pointer invocation has a result type but no method symbol.
                                delegate*<Holder> factory = &MakeHolder;
                                factory().GetResult();
                                return Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.SolutionTransforms.Add((solution, projectId) =>
        {
            CSharpCompilationOptions options =
                (CSharpCompilationOptions)solution.GetProject(projectId)!.CompilationOptions!;
            return solution.WithProjectCompilationOptions(projectId, options.WithAllowUnsafe(true));
        });

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a method named AddObserver whose return type is not a named type does not crash the
    /// analyzer and reports nothing.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// Synthetic by necessity: the real <c>AddObserver</c> overloads return the named type
    /// <c>EventObserver&lt;T&gt;</c>. A name-only lookalike whose <c>AddObserver</c> returns an array is the
    /// only way to reach the <c>ReturnType is not INamedTypeSymbol</c> guard, so it cannot be reproduced
    /// against the real assembly.
    /// </remarks>
    [Fact]
    public async Task AddObserver_WithNonNamedReturnType_NoDiagnostic()
    {
        // A method named AddObserver whose return type is not a named type (here an array) must not
        // crash the analyzer (an unchecked cast to INamedTypeSymbol would surface as AD0001); it is
        // simply not the library's EventObserver-returning AddObserver, so nothing is reported.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class Widget
                {
                    public int[] AddObserver(Func<int, Task> handler) => new int[0];
                }

                public class TestClass
                {
                    public void TestMethod(Widget widget)
                    {
                        var result = widget.AddObserver(async x => { await Task.CompletedTask; });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an async handler whose RunHandlerAsynchronously option is passed through a variable is
    /// not falsely reported for blocking work after its first await.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncWithOptionViaVariable_NoDiagnostic()
    {
        // The RunHandlerAsynchronously option is passed through a local variable rather than a direct
        // member reference. The analyzer must still recognize the option (resolving it semantically,
        // not by source text) so an async handler is not falsely reported.
        string test = """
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
                        var options = ObservableEventHandlerOptions.RunHandlerAsynchronously;
                        var observer = driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            await Task.Yield();
                            Thread.Sleep(1000);
                        }, options);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a blocking call offloaded with <c>Task.Run</c> is not reported. Moving the blocking
    /// work off the dispatching thread is the remedy this rule recommends, so reporting inside the lambda
    /// would flag the fix itself. The lambda's body runs only when that delegate is invoked.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task BlockingCall_InsideTaskRunLambda_NoDiagnostic()
    {
        string test = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(async (e) =>
                        {
                            await Task.Run(() => Thread.Sleep(1000));
                        });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handler written as an anonymous method is inspected like a lambda. It is a legal
    /// spelling of the same handler and carries the same hazard.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WrittenAsAnonymousMethod_ReportsWarning()
    {
        string test = """
            using System.Threading;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(delegate (EntryAddedEventArgs args)
                        {
                            {|#0:Thread.Sleep(1000)|};
                        });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that synchronization primitives that block the calling thread are reported in a
    /// non-<c>async</c> handler, where BIDI016 does not apply.
    /// </summary>
    /// <param name="setup">Declarations the blocking call needs.</param>
    /// <param name="blockingCall">The blocking call.</param>
    /// <param name="operationName">The name the diagnostic reports.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("SemaphoreSlim gate = new(1, 1);", "gate.Wait()", "Wait()")]
    [InlineData("ManualResetEventSlim gate = new();", "gate.Wait()", "Wait()")]
    [InlineData("CountdownEvent gate = new(1);", "gate.Wait()", "Wait()")]
    [InlineData("ManualResetEvent gate = new(false);", "gate.WaitOne()", "WaitOne()")]
    [InlineData("object gate = new();", "Monitor.Enter(gate)", "Enter()")]
    [InlineData("object gate = new();", "Monitor.TryEnter(gate, 100)", "TryEnter()")]
    [InlineData("Task[] tasks = new Task[0];", "Task.WaitAll(tasks)", "WaitAll()")]
    [InlineData("Task[] tasks = new Task[0];", "Task.WaitAny(tasks)", "WaitAny()")]
    public async Task EventHandler_WithSynchronizationPrimitive_InNonAsyncHandler_ReportsWarning(string setup, string blockingCall, string operationName)
    {
        string test = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        {{setup}}
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(e =>
                            {
                                {|#0:{{blockingCall}}|};
                                return Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments(operationName);

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the <c>TryEnter</c> overload without a timeout is not reported in a
    /// non-<c>async</c> handler. It takes the lock or returns at once, so it never blocks.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithMonitorTryEnterWithoutTimeout_InNonAsyncHandler_ReportsNothing()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        object gate = new();
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(e =>
                            {
                                if (Monitor.TryEnter(gate))
                                {
                                    Monitor.Exit(gate);
                                }

                                return Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a <c>lock</c> statement in a non-<c>async</c> handler is reported as the blocking
    /// operation "lock".
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithLockStatement_InNonAsyncHandler_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly object gate = new();

                    public void TestMethod(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(e =>
                            {
                                {|#0:lock (this.gate)
                                {
                                    Console.WriteLine(e);
                                }|}

                                return Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("lock");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that synchronization primitives in an <c>async</c> lambda are left to BIDI016, so that
    /// the same line is not reported twice.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithSynchronizationPrimitive_InAsyncHandler_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly object gate = new();

                    public void TestMethod(BiDiDriver driver)
                    {
                        SemaphoreSlim semaphore = new(1, 1);
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(async e =>
                            {
                                semaphore.Wait();
                                Task.WaitAll(new Task[0]);
                                if (Monitor.TryEnter(this.gate, 100))
                                {
                                    Monitor.Exit(this.gate);
                                }

                                lock (this.gate)
                                {
                                    Console.WriteLine(e);
                                }

                                await Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that <c>ValueTask&lt;T&gt;.Result</c>, which blocks like <c>Task&lt;T&gt;.Result</c>, is reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithValueTaskResult_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, ValueTask<int> pending)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(e =>
                            {
                                Console.WriteLine({|#0:pending.Result|});
                                return Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Result");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a blocking call written as a conditional access is reported under the name of the
    /// method it binds to. The name comes from the bound symbol, not from the syntax, so a member
    /// binding (<c>task?.Wait()</c>) names the operation exactly as a plain member access does.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithConditionalAccessWait_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, Task pending)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(e =>
                            {
                                pending?{|#0:.Wait()|};
                                return Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Wait()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a blocking call that is the entire expression body of a handler is reported. The
    /// blocking operation is the handler body itself rather than something nested inside it, and it is
    /// written as a bare name through a <c>using static</c>, which no syntactic name recovery reads.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_WithExpressionBodyBlockingCall_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using static System.Threading.Thread;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(e => {|#0:Sleep(100)|});
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handler passed as a delegate's <c>Invoke</c> method group is analyzed without
    /// incident. That method group binds to a symbol whose declaring syntax is the delegate
    /// declaration, which has no body to inspect, so the handler is simply not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsDelegateInvokeMethodGroup_ReportsNothing()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public delegate void EntryHandler(EntryAddedEventArgs args);

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, EntryHandler handler)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(handler.Invoke);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a method-group handler declared in another file is still walked, and that the blocking
    /// operation found there is reported at the AddObserver argument in the file being analyzed rather
    /// than inside the other file. The body belongs to another syntax tree, so it must be queried
    /// through that tree's semantic model; asking the analyzed file's model about it throws.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MethodGroupHandlerDeclaredInAnotherFile_ReportsAtAddObserverArgument()
    {
        string registrationSource = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver({|#0:Handlers.OnEntry|});
                    }
                }
            }
            """;

        string handlerSource = """
            using System.Threading;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public static class Handlers
                {
                    public static void OnEntry(EntryAddedEventArgs args)
                    {
                        Thread.Sleep(500);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new();
        testState.TestState.Sources.Add(("/0/Registration.cs", registrationSource));
        testState.TestState.Sources.Add(("/0/Handlers.cs", handlerSource));
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a method-group handler declared in another file is reported once for each blocking operation it
    /// names, however often it repeats one: every report sits at the same AddObserver argument, so a repeat would be
    /// an identical diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MethodGroupHandlerDeclaredInAnotherFile_RepeatedOperation_ReportsOncePerOperationName()
    {
        string registrationSource = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver({|#0:Handlers.OnEntry|});
                    }
                }
            }
            """;

        string handlerSource = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public static class Handlers
                {
                    public static void OnEntry(EntryAddedEventArgs args)
                    {
                        Thread.Sleep(500);
                        Task.Delay(10).Wait();
                        Thread.Sleep(600);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new();
        testState.TestState.Sources.Add(("/0/Registration.cs", registrationSource));
        testState.TestState.Sources.Add(("/0/Handlers.cs", handlerSource));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Sleep()"));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Wait()"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a blocking call placed before an async handler's first await is reported with the option present, because it still runs on the dispatching thread.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambda_WithOption_BlockingBeforeFirstAwait_ReportsBeforeFirstAwaitWarning()
    {
        string test = """
            using System;
            using System.Collections.Generic;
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

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Blocking operation 'Sleep()' can run before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') or move the work into Task.Run.");
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a blocking operation inside the operand of the first await is reported, because the operand is evaluated before the handler yields.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambda_WithOption_BlockingInOperandOfFirstAwait_ReportsBeforeFirstAwaitWarning()
    {
        string test = """
            using System;
            using System.Collections.Generic;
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
                            await Task.Delay({|#0:delay.Result|});
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Blocking operation 'Result' can run before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') or move the work into Task.Run.");
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a blocking call that takes the value of the first await as its argument is not reported, because it runs only after the handler has yielded.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambda_WithOption_BlockingCallTakingAwaitedValue_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Collections.Generic;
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
                            Thread.Sleep(await Task.FromResult(10));
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an async handler with no await at all is reported in full, because it never yields.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambda_WithOption_NoAwait_ReportsBeforeFirstAwaitWarning()
    {
        string test = """
            using System;
            using System.Collections.Generic;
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
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Blocking operation 'Sleep()' can run before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') or move the work into Task.Run.");
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an await inside a nested lambda does not count as the handler's first await, because it does not make the handler yield.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambda_WithOption_AwaitOnlyInNestedLambdaBeforeBlocking_ReportsBeforeFirstAwaitWarning()
    {
        string test = """
            using System;
            using System.Collections.Generic;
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
                            Func<Task> later = async () => await Task.Yield();
                            {|#0:Thread.Sleep(1000)|};
                            await later();
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Blocking operation 'Sleep()' can run before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') or move the work into Task.Run.");
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a blocking call in the body of an await foreach is not reported, because the loop yields once its collection expression has been evaluated.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambda_WithOption_BlockingInAwaitForeachBody_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Collections.Generic;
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
                            await foreach (int value in Values())
                            {
                                Thread.Sleep(value);
                            }
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }

                    private static async IAsyncEnumerable<int> Values()
                    {
                        await Task.Yield();
                        yield return 1;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an ordinary foreach does not count as a yield, so a blocking call after it and before the first await is still reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambda_WithOption_BlockingAfterSynchronousForeach_ReportsBeforeFirstAwaitWarning()
    {
        string test = """
            using System;
            using System.Collections.Generic;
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
                            foreach (int value in new[] { 1 })
                            {
                            }

                            {|#0:Thread.Sleep(1000)|};
                            await Task.Yield();
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Blocking operation 'Sleep()' can run before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') or move the work into Task.Run.");
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the first yield is the await whose operand finishes earliest: an await nested in the operand of another yields first, so a blocking operation evaluated after it is not reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambda_WithOption_BlockingAfterNestedInnerAwait_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Collections.Generic;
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
                            await Task.WhenAll(Task.Delay(await Task.FromResult(1)), Task.Delay(delay.Result));
                        }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an async method group is judged the same way as an async lambda: a blocking call before its first await is reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncMethodGroup_WithOption_BlockingBeforeFirstAwait_ReportsBeforeFirstAwaitWarning()
    {
        string test = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(this.HandleAsync, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }

                    private async Task HandleAsync(WebDriverBiDi.Log.EntryAddedEventArgs args)
                    {
                        {|#0:Thread.Sleep(1000)|};
                        await Task.Yield();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithMessage("Blocking operation 'Sleep()' can run before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') or move the work into Task.Run.");
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a partial method passed as a handler is analyzed through its implementation, which is the
    /// part that has a body.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_PartialMethodGroup_WithThreadSleep_ReportsWarning()
    {
        string test = """
            using System.Threading;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public partial class TestClass
                {
                    partial void HandleEntry(EntryAddedEventArgs args);

                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(HandleEntry);
                    }
                }

                public partial class TestClass
                {
                    partial void HandleEntry(EntryAddedEventArgs args)
                    {
                        {|#0:Thread.Sleep(1000)|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an async partial method passed as a handler with RunHandlerAsynchronously is recognized as
    /// async through its implementation, so blocking work after its first await is not reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncPartialMethodGroup_WithRunHandlerAsynchronously_BlockingAfterAwait_NoDiagnostic()
    {
        string test = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public partial class TestClass
                {
                    private partial Task HandleEntryAsync(EntryAddedEventArgs args);

                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(HandleEntryAsync, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }

                public partial class TestClass
                {
                    private async partial Task HandleEntryAsync(EntryAddedEventArgs args)
                    {
                        await Task.Yield();
                        Thread.Sleep(1000);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handler held in a delegate-typed local initialized with a lambda is analyzed through that
    /// lambda.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_DelegateLocalInitializedWithLambda_WithThreadSleep_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        Action<EntryAddedEventArgs> handler = args => {|#0:Thread.Sleep(1000)|};
                        var observer = driver.Log.OnEntryAdded.AddObserver(handler);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a delegate-typed local that is assigned again is not resolved, because the handler it holds
    /// when it is passed cannot be known from its initializer.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_DelegateLocalReassigned_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, bool quiet)
                    {
                        Action<EntryAddedEventArgs> handler = args => Thread.Sleep(1000);
                        if (quiet)
                        {
                            handler = args => { };
                        }

                        var observer = driver.Log.OnEntryAdded.AddObserver(handler);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a delegate-typed local passed by reference is not resolved, because the callee may assign it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_DelegateLocalPassedByReference_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private static void Replace(ref Action<EntryAddedEventArgs> handler)
                    {
                        handler = args => { };
                    }

                    public void TestMethod(BiDiDriver driver)
                    {
                        Action<EntryAddedEventArgs> handler = args => Thread.Sleep(1000);
                        Replace(ref handler);
                        var observer = driver.Log.OnEntryAdded.AddObserver(handler);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a delegate-typed local not initialized with a lambda is not resolved.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_DelegateLocalInitializedWithMethodGroup_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, Action<EntryAddedEventArgs> supplied)
                    {
                        Action<EntryAddedEventArgs> handler = supplied;
                        var observer = driver.Log.OnEntryAdded.AddObserver(handler);
                        var other = driver.Log.OnEntryAdded.AddObserver(supplied);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that synchronization calls given an explicit zero timeout, which return at once rather than
    /// block, are not reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_ZeroTimeoutPolls_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly SemaphoreSlim semaphore = new(1, 1);
                    private readonly ManualResetEvent resetEvent = new(false);
                    private readonly ManualResetEventSlim slimEvent = new(false);
                    private readonly object gate = new();

                    public void TestMethod(BiDiDriver driver, Task pending, Thread worker)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            if (this.semaphore.Wait(0))
                            {
                                this.semaphore.Release();
                            }

                            bool signaled = this.resetEvent.WaitOne(TimeSpan.Zero);
                            bool set = this.slimEvent.Wait(millisecondsTimeout: 0);
                            bool done = pending.Wait(0);
                            bool joined = worker.Join(0);
                            bool entered = Monitor.TryEnter(this.gate, 0);
                            bool all = Task.WaitAll(new[] { pending }, 0);
                        });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a synchronization call with a timeout other than zero is still reported, as it blocks for
    /// up to that timeout.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_NonZeroTimeoutWait_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly SemaphoreSlim semaphore = new(1, 1);

                    public void TestMethod(BiDiDriver driver, int timeout, Task first, Task second)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args =>
                        {
                            {|#0:this.semaphore.Wait(100)|};
                            {|#1:this.semaphore.Wait(TimeSpan.FromSeconds(1))|};
                            {|#2:this.semaphore.Wait(timeout)|};
                            {|#3:this.semaphore.Wait(Timeout.InfiniteTimeSpan)|};
                            {|#4:Task.WaitAll(first, second)|};
                            {|#5:Thread.Sleep(0)|};
                        });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };
        string[] names = ["Wait()", "Wait()", "Wait()", "Wait()", "WaitAll()", "Sleep()"];
        for (int location = 0; location < names.Length; location++)
        {
            testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
                .WithLocation(location)
                .WithArguments(names[location]));
        }

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a delegate-typed local declared without an initializer is not resolved, because the handler it
    /// holds is given by a later assignment.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_DelegateLocalDeclaredWithoutInitializer_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        Action<EntryAddedEventArgs> handler;
                        handler = args => Thread.Sleep(1000);
                        var observer = driver.Log.OnEntryAdded.AddObserver(handler);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a delegate-typed foreach iteration variable is not resolved, because it holds a different handler
    /// on each iteration.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_DelegateForEachVariable_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Collections.Generic;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, List<Action<EntryAddedEventArgs>> handlers)
                    {
                        foreach (Action<EntryAddedEventArgs> handler in handlers)
                        {
                            var observer = driver.Log.OnEntryAdded.AddObserver(handler);
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handler held in a delegate-typed local of a top-level program is analyzed through its lambda.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_DelegateLocalInTopLevelProgram_WithThreadSleep_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            BiDiDriver driver = new BiDiDriver();
            Action<EntryAddedEventArgs> handler = args => {|#0:Thread.Sleep(1000)|};
            var observer = driver.Log.OnEntryAdded.AddObserver(handler);

            namespace TestApp
            {
                public class Helper
                {
                    public void Rebind(Action<EntryAddedEventArgs> handler)
                    {
                        handler = null;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        RealAssemblyAnalyzerTest<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer> testState = new()
        {
            TestCode = test,
            TestState = { OutputKind = OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }
    /// <summary>
    /// Tests that a user type named <c>Task</c> is not mistaken for the framework's: reading its
    /// <c>Result</c> blocks nothing.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UserTypeNamedTask_ResultRead_ReportsNothing()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class MyTask
                {
                    public string Result { get; set; } = string.Empty;
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, MyTask work)
                    {
                        driver.Log.OnEntryAdded.AddObserver(e =>
                        {
                            string value = work.Result;
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that the handler is analyzed when it is passed by name rather than positionally.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NamedHandlerArgument_WithBlockingCall_ReportsWarning()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(
                            handlerOptions: ObservableEventHandlerOptions.RunHandlerSynchronously,
                            handler: e =>
                            {
                                {|#0:Thread.Sleep(1000)|};
                                return Task.CompletedTask;
                            });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a user type named <c>Monitor</c> with an <c>Enter</c> method is not mistaken for the
    /// framework's synchronization primitive.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UserTypeNamedMonitor_EnterCall_ReportsNothing()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public static class Monitor
                {
                    public static void Enter(object value)
                    {
                    }
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        object gate = new object();
                        driver.Log.OnEntryAdded.AddObserver(e =>
                        {
                            Monitor.Enter(gate);
                            return Task.CompletedTask;
                        });
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(testCode);
    }


    /// <summary>
    /// Tests that a condition which does not test the task's completion does not make reading its result safe.
    /// </summary>
    /// <param name="statement">The statement in the handler, with the reported operation marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("if (flag) { _ = {|#0:task.Result|}; }")]
    [InlineData("_ = flag ? {|#0:task.Result|} : 0;")]
    [InlineData("_ = flag && {|#0:task.Result|} > 0;")]
    [InlineData("_ = ({|#0:task.Result|} > 0 && task.IsCompleted) && flag;")]
    [InlineData("if (other.IsCompleted) { _ = {|#0:task.Result|}; }")]
    public async Task TaskResultUnderUnrelatedCondition_ReportsWarning(string statement)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(
            GetTaskResultCode(statement),
            new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Result"));
    }

    /// <summary>
    /// Tests that members which only look like a blocking read of a task are not reported.
    /// </summary>
    /// <param name="statement">The statement in the handler.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("_ = new Lookalike.Task().Result;")]
    [InlineData("task.GetAwaiter().OnCompleted(() => { });")]
    public async Task MemberThatDoesNotBlock_DoesNotReportDiagnostic(string statement)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(GetTaskResultCode(statement));
    }

    [Fact]
    public async Task TaskResult_ReportedOnlyWhereItCanBlock()
    {
        // A task awaited by an earlier statement on the same path, directly or through Task.WhenAll, or guarded by
        // IsCompleted or IsCompletedSuccessfully, is complete; nameof reads nothing. A conditional access still blocks.
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, bool flag)
                    {
                        driver.Log.OnEntryAdded.AddObserver(async args =>
                        {
                            Task<int> first = Task.FromResult(1);
                            Task<int> second = Task.FromResult(2);
                            await Task.WhenAll(first, second);
                            int sum = first.Result + second.Result;

                            Task<int> awaited = Task.FromResult(3);
                            int uninitialized;
                            int direct = await (awaited);
                            int again = awaited.Result;

                            Task<int> configured = Task.FromResult(3);
                            Task<int> configuredToo = Task.FromResult(3);
                            await configured.ConfigureAwait(false);
                            int withoutContext = await (configuredToo).ConfigureAwait(false);
                            int afterBoth = configured.Result + configuredToo.Result;

                            Task<int> third = Task.FromResult(3);
                            await Task.WhenAll(third, configured).ConfigureAwait(false);
                            int afterAll = third.Result;

                            Task<int> guarded = Task.FromResult(4);
                            if (guarded.IsCompletedSuccessfully)
                            {
                                int inside = guarded.Result;
                            }

                            int chosen = guarded.IsCompleted ? guarded.Result : 0;
                            bool positive = (flag && guarded.IsCompleted) && guarded.Result > 0;
                            string name = nameof(guarded.Result);

                            if (guarded.IsCompleted && flag)
                            {
                                int both = guarded.Result;
                            }

                            if (guarded.IsCompleted)
                            {
                            }
                            else
                            {
                                int otherBranch = {|#4:guarded.Result|};
                            }

                            bool left = {|#5:guarded.Result|} > 0 && guarded.IsCompleted;

                            int unguarded = {|#0:guarded.Result|};
                            int other = guarded.IsCompleted ? 0 : {|#1:guarded.Result|};

                            Task<int> conditional = Task.FromResult(5);
                            if (flag)
                            {
                                await conditional;
                            }

                            int maybeAwaited = {|#2:conditional.Result|};

                            Task<int>? maybe = flag ? conditional : null;
                            int? bound = maybe?{|#3:.Result|};
                        });
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(
            test,
            new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Result"),
            new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(1).WithArguments("Result"),
            new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(2).WithArguments("Result"),
            new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(3).WithArguments("Result"),
            new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(4).WithArguments("Result"),
            new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(5).WithArguments("Result"));
    }

    /// <summary>
    /// Tests that a handler is analyzed when AddObserver is reached through a conditional access, and when the handler
    /// is written under a cast or in parentheses.
    /// </summary>
    /// <param name="registration">The registration, with the reported operation marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("maybe?.AddObserver(e => {|#0:Thread.Sleep(1)|})")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver((Action<EntryAddedEventArgs>)(e => {|#0:Thread.Sleep(1)|}))")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(((e) => {|#0:Thread.Sleep(1)|}))")]
    public async Task ConditionalReceiverOrWrappedHandler_ReportsWarning(string registration)
    {
        string testCode = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private static readonly object Gate = new object();

                    public void TestMethod(BiDiDriver driver, ObservableEvent<EntryAddedEventArgs>? maybe)
                    {
                        var observer = {{registration}};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Sleep()"));
    }

    /// <summary>
    /// Tests that, with the option present, a blocking call after an await that sits in a branch is reported, because the
    /// handler reaches it without awaiting when the branch is skipped, and that one after an await every path runs
    /// is not.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventHandler_AsyncLambda_WithOption_AwaitInsideBranch_ReportsOnlyWhatMayRunBeforeIt()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private static readonly object Gate = new object();

                    public void TestMethod(BiDiDriver driver, bool slow)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(
                            async args =>
                            {
                                if (slow)
                                {
                                    await Task.Delay(100);
                                }

                                {|#0:Thread.Sleep(50)|};
                                await Task.Yield();
                                Thread.Sleep(50);
                            },
                            ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
                .WithLocation(0)
                .WithMessage("Blocking operation 'Sleep()' can run before the handler has awaited anything, on the thread dispatching the event. 'ObservableEventHandlerOptions.RunHandlerAsynchronously' offloads only what follows the first 'await' the handler reaches; await first (for example 'await Task.Yield()') or move the work into Task.Run."));
    }

    /// <summary>
    /// Tests that an invocation that names no method, such as a call of a delegate a cast yields, is passed over.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InvocationThatNamesNoMethod_NoDiagnostic()
    {
        string testCode = """
            using System;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        ((Action)(() => { }))();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a handler registered more than once is reported once, and that a registration judged by another rule
    /// text still gets its own report.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task HandlerRegisteredTwice_ReportsEachProblemOnce()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver = new BiDiDriver();

                    public void TestMethod(BiDiDriver second)
                    {
                        this.driver.Log.OnEntryAdded.AddObserver(HandleEntry);
                        second.Log.OnEntryAdded.AddObserver(this.HandleEntry);
                        second.Log.OnEntryAdded.AddObserver(this.HandleEntryAsync);
                        second.Log.OnEntryAdded.AddObserver(this.HandleEntryAsync, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                    }

                    private void HandleEntry(EntryAddedEventArgs e)
                    {
                        {|#0:BAD|};
                    }

                    private Task HandleEntryAsync(EntryAddedEventArgs e)
                    {
                        {|#1:BAD|};
                        return Task.CompletedTask;
                    }
                }
            }
            """.Replace("BAD", "Thread.Sleep(50)", StringComparison.Ordinal);

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithArguments("Sleep()");
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(testCode, expected.WithLocation(0), expected.WithLocation(1), expected.WithLocation(1));
    }

    /// <summary>
    /// Tests that a handler written as a delegate construction is read as the lambda it holds.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(new Action<EntryAddedEventArgs>(e => {|#0:Thread.Sleep(1)|}));")]
    [InlineData("Action<EntryAddedEventArgs> handler = new Action<EntryAddedEventArgs>(e => {|#0:Thread.Sleep(1)|}); driver.Log.OnEntryAdded.AddObserver(handler);")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(new Action<EntryAddedEventArgs>((e => {|#0:Thread.Sleep(1)|})!));")]
    public async Task HandlerWrittenAsDelegateConstruction_ReportsWarning(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                private readonly object gate = new();

                public void TestMethod(BiDiDriver driver)
                {
                    {{statement}}
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Sleep()");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a handler local that a deconstruction or a reference may replace is not read as the lambda it was
    /// initialized with.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("(handler, _) = (e => { }, 1);")]
    [InlineData("Replace(ref handler!);")]
    [InlineData("ref Action<EntryAddedEventArgs> alias = ref handler; alias = e => { };")]
    public async Task HandlerLocalReplacedThroughAnotherConstruct_NoDiagnostic(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Threading;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            public class TestClass
            {
                public void TestMethod(BiDiDriver driver)
                {
                    Action<EntryAddedEventArgs> handler = e => Thread.Sleep(1);
                    {{statement}}
                    driver.Log.OnEntryAdded.AddObserver(handler);
                }

                private static void Replace(ref Action<EntryAddedEventArgs> handler) => handler = e => { };
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that work after an await that every path runs is not reported: one in the left operand of a short-
    /// circuiting operator, or in a finally clause.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("bool passes = await check && flag;")]
    [InlineData("bool passes = await check || flag;")]
    [InlineData("try { flag = !flag; } catch (Exception) { flag = false; } finally { await Task.Delay(1); }")]
    public async Task WorkAfterAnAwaitThatEveryPathRuns_NoDiagnostic(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public void Run(BiDiDriver driver, bool flag, Task<bool> check)
                {
                    driver.Log.OnEntryAdded.AddObserver(async e => { {{statement}} Thread.Sleep(10); }, ObservableEventHandlerOptions.RunHandlerAsynchronously);
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a zero timeout is recognized by the name it is passed under, whatever its position.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task PollWithTheZeroTimeoutPassedByName_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public void Run(BiDiDriver driver, Task task)
                {
                    driver.Log.OnEntryAdded.AddObserver(e => { task.Wait(cancellationToken: CancellationToken.None, millisecondsTimeout: 0); });
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a handler held in a local of a switch section is not judged when another section, which shares its
    /// scope, assigns it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task HandlerLocalOfASwitchSectionAssignedInAnother_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public void Run(BiDiDriver driver, int kind)
                {
                    switch (kind)
                    {
                        case 0:
                            Action<EntryAddedEventArgs> handler = e => Thread.Sleep(10);
                            driver.Log.OnEntryAdded.AddObserver(handler);
                            break;
                        default:
                            handler = e => { };
                            driver.Log.OnEntryAdded.AddObserver(handler);
                            break;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a call that runs a delegate on another thread and waits for it is reported, except in an inline
    /// <c>async</c> handler, where BIDI016 reports it, and that one that does not wait is not.
    /// </summary>
    /// <param name="handler">The handler, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("e => {|#0:synchronization.Send(_ => { }, null)|}")]
    [InlineData("e => synchronization.Post(_ => { }, null)")]
    [InlineData("async e => { synchronization.Send(_ => { }, null); await Task.Yield(); }")]
    public async Task SynchronizationContextSend_ReportsWarningOutsideAnInlineAsyncHandler(string handler)
    {
        string testCode = $$"""
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public void TestMethod(BiDiDriver driver, SynchronizationContext synchronization)
                {
                    driver.Log.OnEntryAdded.AddObserver({{handler}});
                }
            }
            """;

        DiagnosticResult[] expected = handler.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Send()")]
            : [];

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a handler declared in a referenced project, whose body this compilation cannot analyze, is not
    /// reported even though it blocks.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task HandlerDeclaredInReferencedProject_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;

            public class TestClass
            {
                public void TestMethod(BiDiDriver driver)
                {
                    driver.Log.OnEntryAdded.AddObserver(SharedHandlers.OnEntryAdded);
                }
            }
            """;

        string referencedProjectCode = """
            using System.Threading;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            public static class SharedHandlers
            {
                public static BiDiDriver Driver { get; } = new();

                public static void OnEntryAdded(EntryAddedEventArgs e)
                {
                    Thread.Sleep(100);
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerWithReferencedProjectAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(testCode, referencedProjectCode);
    }

    /// <summary>
    /// Tests that code in a LINQ query, which runs when the query is enumerated, is not judged where it is written.
    /// </summary>
    /// <param name="statements">The statements under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("IEnumerable<int> results = from task in tasks select task.Result;")]
    [InlineData("IEnumerable<Task<int>> positive = from task in tasks where task.GetAwaiter().GetResult() > 0 select task;")]
    public async Task BlockingOperationInQuery_NoDiagnostic(string statements)
    {
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver driver, List<Task<int>> tasks)
                {
                    driver.Log.OnEntryAdded.AddObserver(e =>
                    {
                        {{statements}}
                    });
                    await Task.Yield();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(testCode);
    }

    private static string GetTaskResultCode(string statement)
    {
        return $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace Lookalike
            {
                public class Task
                {
                    public int Result => 0;
                }
            }

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, Task<int> task, Task<int> other, bool flag)
                    {
                        driver.Log.OnEntryAdded.AddObserver(e =>
                        {
                            {{statement}}
                        });
                    }
                }
            }
            """;
    }

    /// <summary>
    /// Tests that a wait whose timeout is written as zero, in whatever way, is reported neither here nor by BIDI016.
    /// </summary>
    /// <param name="wait">The wait.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("gate.Wait(default(int))")]
    [InlineData("gate.Wait(default(TimeSpan))")]
    [InlineData("gate.Wait((TimeSpan)default)")]
    [InlineData("gate.Wait(TimeSpan.FromSeconds(0))")]
    [InlineData("gate.Wait((TimeSpan.FromMilliseconds(0)))")]
    [InlineData("gate.Wait(TimeSpan.FromSeconds(0.0))")]
    [InlineData("gate.Wait(TimeSpan.FromTicks(0L))")]
    [InlineData("gate.Wait(TimeSpan.FromMinutes(0, 0))")]
    [InlineData("gate.Wait(new TimeSpan(0))")]
    [InlineData("gate.Wait(new TimeSpan())")]
    [InlineData("gate.Wait(new TimeSpan { })")]
    [InlineData("gate.Wait(new TimeSpan(0, 0, 0))")]
    [InlineData("handle.WaitOne(TimeSpan.Zero)")]
    [InlineData("handle.WaitOne(timeout: default)")]
    public async Task WaitWithTimeoutWrittenAsZero_NoDiagnostic(string wait)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(CreateWaitSource("e => { " + wait + "; }"));
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver016_DeadlockPronePatternInEventHandlerAnalyzer>(CreateWaitSource("async e => { " + wait + "; await Task.Yield(); }"));
    }

    /// <summary>
    /// Tests that a wait whose timeout is not known to be zero is reported here and by BIDI016.
    /// </summary>
    /// <param name="wait">The wait.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("gate.Wait(TimeSpan.FromSeconds(1))")]
    [InlineData("gate.Wait(TimeSpan.FromSeconds(seconds))")]
    [InlineData("gate.Wait(TimeSpan.FromMinutes(0, 1))")]
    [InlineData("gate.Wait(new TimeSpan(1))")]
    [InlineData("gate.Wait(new TimeSpan(0, 0, 1))")]
    [InlineData("gate.Wait(TimeSpan.MaxValue)")]
    [InlineData("gate.Wait(TimeSpan.Parse(\"0\"))")]
    [InlineData("gate.Wait(Timeouts.FromSeconds(0))")]
    [InlineData("gate.Wait(Timeouts.Zero)")]
    [InlineData("gate.Wait(seconds)")]
    public async Task WaitWithTimeoutNotKnownToBeZero_ReportsWarning(string wait)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(
            CreateWaitSource("e => { {|#0:" + wait + "|}; }"),
            new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0));
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver016_DeadlockPronePatternInEventHandlerAnalyzer>(
            CreateWaitSource("async e => { {|#0:" + wait + "|}; await Task.Yield(); }"),
            new DiagnosticResult(BiDiDriver016_DeadlockPronePatternInEventHandlerAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0));
    }

    /// <summary>
    /// Tests that reading the result of a task that is complete wherever it is read is not reported.
    /// </summary>
    /// <param name="statements">The statements of the handler.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Task<int> done = await Task.WhenAny(first, second); Use(done.Result);")]
    [InlineData("Task<int> done = await Task.WhenAny(first, second).ConfigureAwait(false); Use(done.Result);")]
    [InlineData("Task<int> done; done = await Task.WhenAny(first, second); Use(done.Result);")]
    [InlineData("Use((await Task.WhenAny(first, second)).Result);")]
    [InlineData("await Task.WhenAny(first); Use(first.Result);")]
    [InlineData("await Task.WhenAll([first, second]); Use(first.Result + second.Result);")]
    [InlineData("await Task.WhenAll(new[] { first, second }); Use(second.Result);")]
    [InlineData("await Task.WhenAll(new Task[] { first, second }); Use(second.Result);")]
    [InlineData("int value = await first; Use(first.Result);")]
    [InlineData("int value; value = await first; Use(first.Result);")]
    [InlineData("int value = await first, other = 0; Use(first.Result);")]
    [InlineData("if (!first.IsCompleted) return; Use(first.Result);")]
    [InlineData("if (!first.IsCompletedSuccessfully || flag) { return; } Use(first.Result);")]
    [InlineData("if (!(first.IsCompleted)) throw new InvalidOperationException(); Use(first.Result);")]
    [InlineData("if (!first.IsCompleted) { Use(0); } else { Use(first.Result); }")]
    [InlineData("Use(!first.IsCompleted ? 0 : first.Result);")]
    [InlineData("Use(!first.IsCompleted || first.Result > 0 ? 1 : 0);")]
    [InlineData("if (await Task.WhenAny(first, Task.Delay(1000)) == first) { Use(first.Result); }")]
    [InlineData("if (first == await Task.WhenAny(first, Task.Delay(1000))) { Use(first.Result); }")]
    [InlineData("if (await Task.WhenAny(first, Task.Delay(1000)) != first) { return; } Use(first.Result);")]
    [InlineData("Task done = await Task.WhenAny(first, second); if (done == first) { Use(first.Result); }")]
    [InlineData("Task done = await Task.WhenAny(first, second); Use(first != done ? 0 : first.Result);")]
    [InlineData("switch (count) { case 0: await first; Use(first.Result); break; }")]
    public async Task ResultOfCompleteTask_NoDiagnostic(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(CreateResultSource(statements));
    }

    /// <summary>
    /// Tests that reading the result of a task that may not be complete is reported.
    /// </summary>
    /// <param name="statements">The statements of the handler.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await Task.WhenAny(first, second); Use({|#0:first.Result|});")]
    [InlineData("await Task.WhenAny([first, .. others]); Use({|#0:first.Result|});")]
    [InlineData("Task<int> done = await Task.WhenAny(first, second); Use({|#0:first.Result|});")]
    [InlineData("await Task.WhenAll([.. others]); Use({|#0:first.Result|});")]
    [InlineData("await Task.WhenAll(second); Use({|#0:first.Result|});")]
    [InlineData("Task pending = Task.WhenAll(first); Use({|#0:first.Result|});")]
    [InlineData("if (!first.IsCompleted) { Use(0); } Use({|#0:first.Result|});")]
    [InlineData("if (!first.IsCompleted) { return; } else { Use(0); } Use(first == second ? 0 : {|#0:second.Result|});")]
    [InlineData("if (first.IsCompleted) { return; } Use({|#0:first.Result|});")]
    [InlineData("if (!first.IsCompleted && flag) { return; } Use({|#0:first.Result|});")]
    [InlineData("if (!second.IsCompleted) { return; } Use({|#0:first.Result|});")]
    [InlineData("if (!first.IsFaulted) { return; } Use({|#0:first.Result|});")]
    [InlineData("if (!flag) { return; } Use({|#0:first.Result|});")]
    [InlineData("if (!first.IsCompleted) { Use({|#0:first.Result|}); }")]
    [InlineData("if (first == second) { Use({|#0:first.Result|}); }")]
    [InlineData("if (await Task.WhenAny(first, second) != first) { Use({|#0:first.Result|}); }")]
    [InlineData("if (await Task.WhenAny(first, second) == second) { Use({|#0:first.Result|}); }")]
    [InlineData("if (await Task.WhenAll(others) == null) { Use({|#0:first.Result|}); }")]
    [InlineData("if ({|#0:first.Result|} > 0) { Use(0); }")]
    [InlineData("Use({|#0:Create().Result|});")]
    [InlineData("Use({|#0:(await Wrap(first)).Result|});")]
    [InlineData("Task<Task<int>> outer = Wrap(first); Use({|#0:(await outer).Result|});")]
    [InlineData("switch (count) { case 0: Use({|#0:first.Result|}); await first; break; }")]
    public async Task ResultOfTaskThatMayNotBeComplete_ReportsWarning(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer>(
            CreateResultSource(statements),
            new DiagnosticResult(BiDiDriver007_BlockingOperationsInEventHandlersAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Result"));
    }

    private static string CreateWaitSource(string handler)
    {
        return $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public void TestMethod(BiDiDriver driver, SemaphoreSlim gate, WaitHandle handle, int seconds)
                {
                    driver.Log.OnEntryAdded.AddObserver({{handler}});
                }
            }

            public static class Timeouts
            {
                public static readonly TimeSpan Zero = TimeSpan.MaxValue;

                public static TimeSpan FromSeconds(int seconds) => TimeSpan.MaxValue;
            }
            """;
    }

    private static string CreateResultSource(string statements)
    {
        return $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public void TestMethod(BiDiDriver driver, Task<int>[] others, bool flag, int count)
                {
                    driver.Log.OnEntryAdded.AddObserver(async e =>
                    {
                        Task<int> first = Create();
                        Task<int> second = Create();
                        await Task.Yield();
                        {{statements}}
                    });
                }

                private static Task<int> Create() => Task.FromResult(1);

                private static Task<Task<int>> Wrap(Task<int> task) => Task.FromResult(task);

                private static void Use(int value)
                {
                }
            }
            """;
    }
}
