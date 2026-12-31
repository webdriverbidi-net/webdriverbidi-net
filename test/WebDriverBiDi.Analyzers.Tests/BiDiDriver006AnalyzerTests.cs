// <copyright file="BiDiDriver006AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver006 analyzer that detects undisposed EventObservers.
/// </summary>
public class BiDiDriver006AnalyzerTests
{
    /// <summary>
    /// Tests that EventObserver without disposal reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_WithoutDisposal_ReportsWarning()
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
                        var {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        // observer is never disposed
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer handed off to a collection (the CompositeDisposable pattern,
    /// disposables.Add(observer)) is treated as an ownership transfer and not reported as a leak.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_AddedToDisposablesCollection_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly List<IDisposable> disposables = new List<IDisposable>();

                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        this.disposables.Add(observer);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that EventObserver with using statement does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_WithUsingStatement_NoDiagnostic()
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
                        using var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        // using statement handles disposal
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that EventObserver with explicit Unobserve call does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_WithUnobserveCall_NoDiagnostic()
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
                        // Do something with observer
                        observer.Unobserve();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that EventObserver with Dispose call does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_WithDisposeCall_NoDiagnostic()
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
                        // Do something with observer
                        observer.Dispose();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that EventObserver with DisposeAsync call does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_WithDisposeAsyncCall_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        // Do something with observer
                        await observer.DisposeAsync();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that EventObserver with traditional using statement does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_WithTraditionalUsingStatement_NoDiagnostic()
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
                        using (var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask))
                        {
                            // using statement handles disposal
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that methods without body or expression body are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MethodWithoutBodyOrExpressionBody_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public abstract class TestClass
                {
                    public abstract void TestMethod(BiDiDriver driver);
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that non-AddObserver invocations are ignored.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UndisposedDataCollector_ReportsDiagnostic()
    {
        // A collector that is never disposed keeps receiving and queueing events, which is the leak
        // this rule exists to catch.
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
                        var collector = driver.Log.OnEntryAdded.AddDataCollector();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithSpan(11, 17, 11, 26)
            .WithArguments("EventDataCollector", "collector");

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DisposedDataCollector_NoDiagnostic()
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
                        using var collector = driver.Log.OnEntryAdded.AddDataCollector();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task UndisposedObservableSubscription_ReportsDiagnostic()
    {
        // Subscribe is declared to return IDisposable, so the receiver identifies the call: an
        // IObservable of this library's event arguments can only have come from ToObservable().
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, IObserver<EntryAddedEventArgs> handler)
                    {
                        var subscription = driver.Log.OnEntryAdded.ToObservable().Subscribe(handler);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithSpan(12, 17, 12, 29)
            .WithArguments("ObservableEventSubscription", "subscription");

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SubscribeOnAnUnrelatedObservable_NoDiagnostic()
    {
        // The receiver's element type is not one of this library's event-argument types, so the
        // subscription is none of this rule's business.
        string test = """
            using System;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(IObservable<int> numbers, IObserver<int> handler)
                    {
                        var subscription = numbers.Subscribe(handler);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task NonSubscriptionInvocation_NoDiagnostic()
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
                        var name = driver.Log.OnEntryAdded.ToString();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests SupportedDiagnostics property.
    /// </summary>
    [Fact]
    public void SupportedDiagnostics_ContainsBIDI006()
    {
        BiDiDriver006_ObserverDisposalAnalyzer analyzer = new();
        System.Collections.Immutable.ImmutableArray<Microsoft.CodeAnalysis.DiagnosticDescriptor> diagnostics = analyzer.SupportedDiagnostics;

        Assert.Single(diagnostics);
        Assert.Equal(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, diagnostics[0].Id);
    }

    /// <summary>
    /// Tests that AddObserver call without member access expression is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_ViaDelegate_NoDiagnostic()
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
                        Func<Func<EntryAddedEventArgs, Task>, ObservableEventHandlerOptions, string, EventObserver<EntryAddedEventArgs>> addObserverFunc = driver.Log.OnEntryAdded.AddObserver;
                        var observer = addObserverFunc(args => Task.CompletedTask, ObservableEventHandlerOptions.RunHandlerSynchronously, "");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver with unresolved method symbol is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_UnresolvedMethod_NoDiagnostic()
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
                        // BiDiDriver has no AddObserver method, so the symbol does not resolve.
                        var observer = driver.{|CS1061:AddObserver|}(args => Task.CompletedTask);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver returning non-generic type is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// This test keeps a hand-written stub rather than the real assembly because the library's
    /// <c>AddObserver</c> always returns the generic <c>EventObserver&lt;T&gt;</c>. A method named
    /// <c>AddObserver</c> that returns a non-generic type is the only way to exercise the analyzer's
    /// "return type is not EventObserver" branch, so it cannot be reproduced against the real API.
    /// </remarks>
    [Fact]
    public async Task AddObserver_ReturningNonGenericType_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class WebDriverBiDiEventArgs { }

                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class NonGenericObserver : IDisposable
                {
                    public void Dispose() { }
                }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public NonGenericObserver AddObserver(Func<T, Task> handler) => new NonGenericObserver();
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
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that disposal call on complex member access is recognized.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_DisposedViaComplexMemberAccess_NoDiagnostic()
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
                    public EventObserver<EntryAddedEventArgs> Observer { get; set; }
                }

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var container = new Container();
                        container.Observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        // This is testing that non-IdentifierNameSyntax in member access is handled
                        container.Observer.Dispose();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that multiple undisposed observers report multiple warnings.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MultipleUndisposedObservers_ReportsMultipleWarnings()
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
                        var {|#0:observer1|} = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        var {|#1:observer2|} = driver.Network.OnBeforeRequestSent.AddObserver(args => Task.CompletedTask);
                    }
                }
            }
            """;

        DiagnosticResult expected1 = new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer1");

        DiagnosticResult expected2 = new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(1)
            .WithArguments("EventObserver", "observer2");

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected1);
        testState.ExpectedDiagnostics.Add(expected2);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests GetFixAllProvider property.
    /// </summary>
    [Fact]
    public void GetFixAllProvider_ReturnsBatchFixer()
    {
        BiDiDriver006_ObserverDisposalCodeFixProvider provider = new();
        Microsoft.CodeAnalysis.CodeFixes.FixAllProvider fixAllProvider = provider.GetFixAllProvider();

        Assert.NotNull(fixAllProvider);
        Assert.Equal(Microsoft.CodeAnalysis.CodeFixes.WellKnownFixAllProviders.BatchFixer, fixAllProvider);
    }

    /// <summary>
    /// Tests FixableDiagnosticIds property.
    /// </summary>
    [Fact]
    public void FixableDiagnosticIds_ContainsBIDI006()
    {
        BiDiDriver006_ObserverDisposalCodeFixProvider provider = new();
        System.Collections.Immutable.ImmutableArray<string> ids = provider.FixableDiagnosticIds;

        Assert.Single(ids);
        Assert.Equal(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, ids[0]);
    }

    /// <summary>
    /// Tests that a disposal delegate kept in a local, which nothing is shown to invoke, does not count as disposal.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_DisposalViaDelegate_StillReportsWarning()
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
                        var {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        Action disposeAction = observer.Dispose;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that await DisposeAsync with variable intermediate step IS detected (not a limitation).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_WithIntermediateAwaitDisposeAsync_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        // Await via intermediate variable - analyzer DOES detect this via await expression analysis
                        ValueTask disposeTask = observer.DisposeAsync();
                        await disposeTask;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that traditional using statement with explicit variable declaration is recognized.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_WithTraditionalUsingExplicitVariable_NoDiagnostic()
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
                        EventObserver<EntryAddedEventArgs> observer;
                        using (observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask))
                        {
                            // using statement handles disposal
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver returning wrong generic type name is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// This test keeps a hand-written stub rather than the real assembly because the library's
    /// <c>AddObserver</c> always returns <c>EventObserver&lt;T&gt;</c>. A method named
    /// <c>AddObserver</c> returning a differently named generic type is the only way to exercise the
    /// analyzer's <c>Name != "EventObserver"</c> branch, so it cannot be reproduced against the real API.
    /// </remarks>
    [Fact]
    public async Task AddObserver_ReturningWrongGenericTypeName_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class WebDriverBiDiEventArgs { }

                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class CustomObserver<T> : IDisposable where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public CustomObserver<T> AddObserver(Func<T, Task> handler) => new CustomObserver<T>();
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
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventObserver_WithNonDisposalMethodCall_ReportsWarning()
    {
        // Exercises the path in HasDisposalCall where expressionName == variableName
        // but the method name is NOT a disposal method (the inner-if's closing brace
        // at line 197 is reached when the if-body is not taken).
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
                        var {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        // Calls a non-disposal method — no Dispose/Unobserve/DisposeAsync call.
                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that calling AddObserver on a method that returns void (not EventObserver) does not
    /// report a diagnostic (exercises the INamedTypeSymbol? returnType == null guard, line 138).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// This test keeps a hand-written stub rather than the real assembly because the library's
    /// <c>AddObserver</c> always returns <c>EventObserver&lt;T&gt;</c>. A <c>void</c>-returning
    /// <c>AddObserver</c> is the only way to exercise the null-return-type guard, so it cannot be
    /// reproduced against the real API.
    /// </remarks>
    [Fact]
    public async Task AddObserver_ReturningVoid_DoesNotReportDiagnostic()
    {
        // AddObserver here returns void, so the cast to INamedTypeSymbol will fail.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class WebDriverBiDiEventArgs { }
                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    // Returns void instead of EventObserver<T>
                    public void AddObserver(Func<T, Task> handler) { }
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
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an EventObserver declared as the resource of a legacy using-statement block
    /// does not report a diagnostic (exercises the UsingStatementSyntax parent-walk path, lines 159-161).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_InUsingStatementBlock_DoesNotReportDiagnostic()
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
                        // Variable declared as the resource of the using-statement —
                        // IsInUsingStatement walks parent to find UsingStatementSyntax.
                        using (EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(async (e) => { }))
                        {
                            // observer is disposed when the block exits
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that awaiting DisposeAsync on an EventObserver is recognized as disposal and
    /// does not report a diagnostic (exercises the await DisposeAsync detection, lines 204-208).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_WithAwaitedDisposeAsync_DoesNotReportDiagnostic()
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
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await observer.DisposeAsync();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventObserver_RemoveObserverWithNonMatchingArgumentsThenMatch_NoDiagnostic()
    {
        // A series of RemoveObserver calls whose arguments do not match the observer's Id (a plain string,
        // a member access with a different name, an Id read off a non-identifier receiver, and a different
        // variable's Id) are skipped; the final matching call releases the observer, so no leak is reported.
        // This exercises every partial-match branch and loop back-edge in the RemoveObserver recognition.
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class Other
                {
                    public string Id { get; } = "x";
                    public string Name { get; } = "y";
                }

                public class TestClass
                {
                    private Other Get() => new Other();

                    public void TestMethod(BiDiDriver driver)
                    {
                        string s = "id";
                        Other other = new Other();
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        driver.Log.OnEntryAdded.RemoveObserver(s);
                        driver.Log.OnEntryAdded.RemoveObserver(other.Name);
                        driver.Log.OnEntryAdded.RemoveObserver(Get().Id);
                        driver.Log.OnEntryAdded.RemoveObserver(other.Id);
                        driver.Log.OnEntryAdded.RemoveObserver(observer.Id);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventObserver_WithNonMatchingReturns_ReportsWarning()
    {
        // The observer is neither disposed nor returned/stored: the preceding return of a non-identifier
        // (null) and of a different observer variable do not count as handling it, so a leak is reported.
        // This exercises the non-matching branches and loop back-edge of the returned-or-stored recognition.
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public EventObserver<EntryAddedEventArgs> TestMethod(BiDiDriver driver, bool flag)
                    {
                        var {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        var otherObserver = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);

                        // Non-matching assignments: the right-hand side is a literal (not an identifier),
                        // then an identifier other than 'observer'. Neither stores the observer, so the
                        // assignment-scan loop iterates without matching.
                        int counter = 0;
                        counter = 5;
                        BiDiDriver localDriver = driver;
                        localDriver = driver;

                        if (flag)
                        {
                            return null;
                        }

                        return otherObserver;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventObserver_ReleasedViaRemoveObserver_NoDiagnostic()
    {
        // Releasing the observer through ObservableEvent.RemoveObserver(observer.Id) unregisters it, so it is not leaked.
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
                        driver.Log.OnEntryAdded.RemoveObserver(observer.Id);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventObserver_Returned_NoDiagnostic()
    {
        // Returning the observer transfers ownership to the caller, which is responsible for disposing it.
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public EventObserver<EntryAddedEventArgs> TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        return observer;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventObserver_ReturnedThroughWrappers_NoDiagnostic()
    {
        // Parentheses, a cast, the null-forgiving operator and a conditional expression all sit
        // between the mention of the observer and the return that hands it to the caller. Each still
        // transfers ownership, so none of them may be read as a mere use of the variable.
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public EventObserver<EntryAddedEventArgs> Parenthesized(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        return (observer);
                    }

                    public IDisposable Cast(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        return (IDisposable)observer;
                    }

                    public EventObserver<EntryAddedEventArgs> NullForgiving(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        return observer!;
                    }

                    public EventObserver<EntryAddedEventArgs>? Conditional(BiDiDriver driver, bool keep)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        return keep ? observer : null;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventObserver_AssignedToFieldThroughWrapper_NoDiagnostic()
    {
        // The assignment case reads the wrappers too: the right-hand side is compared against the
        // outermost wrapper, not the bare mention buried inside it.
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private IDisposable? held;

                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        this.held = (observer);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventObserver_StoredInField_NoDiagnostic()
    {
        // Storing the observer in a field transfers ownership to the field's owner, which disposes it later.
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private EventObserver<EntryAddedEventArgs> observerField;

                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        this.observerField = observer;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AddObserver_WithNonNamedReturnType_NoDiagnostic()
    {
        // A method named AddObserver whose return type is not a named type (here an array) must not
        // crash the analyzer (an unchecked cast to INamedTypeSymbol would surface as AD0001); it is
        // simply not the library's EventObserver-returning AddObserver, so nothing is reported. This
        // scenario needs a custom type because the real AddObserver always returns EventObserver<T>.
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

        CSharpAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer stored in a collection expression is not reported as a leak. Its disposal is no longer this
    /// method's business, so warning about it here accuses correct code.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_StoredInCollectionExpression_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        List<IDisposable> owned = [observer];
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer stored in a collection initializer is not reported as a leak. Its disposal is no longer this
    /// method's business, so warning about it here accuses correct code.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_StoredInCollectionInitializer_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        List<IDisposable> owned = new List<IDisposable> { observer };
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer placed in a tuple is not reported as a leak. Its disposal is no longer this
    /// method's business, so warning about it here accuses correct code.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_StoredInTuple_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        (IDisposable First, int Count) pair = (observer, 1);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer used to initialize another local, which may itself be disposed is not reported as a leak. Its disposal is no longer this
    /// method's business, so warning about it here accuses correct code.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_AliasedToAnotherLocal_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        IDisposable owned = observer;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer yielded to the caller is not reported as a leak. Its disposal is no longer this
    /// method's business, so warning about it here accuses correct code.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_YieldReturned_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                                    public IEnumerable<IDisposable> TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        yield return observer;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer disposed by a classic <c>using (observer) { ... }</c> statement, whose expression is the observer rather than a declaration, is not reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_DisposedByClassicUsingStatementExpression_NoDiagnostic()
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
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        using (observer)
                        {
                            Console.WriteLine(observer.Id);
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that <c>observer?.Dispose()</c> — a disposal through a null-conditional member binding rather than a member access — is recognized as disposing the observer.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_ConditionallyDisposed_NoDiagnostic()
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
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        observer?.Dispose();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a null-conditional call to a method other than a disposal, including one that continues into a chain, does not count as disposing the observer.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_ConditionalCallToNonDisposalMethod_ReportsWarning()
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
                        var {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        observer?.StartCapturingTasks();
                        Console.WriteLine(observer?.GetHashCode().ToString());
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(testCode, expected0);
    }

    [Fact]
    public async Task SubscribeOnATypeThatIsNotAnObservable_NoDiagnostic()
    {
        // A method merely named Subscribe on some other type is not a subscription this rule owns.
        string test = """
            using System;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class Feed
                {
                    public IDisposable Subscribe(Action handler) => null;
                }

                public class TestClass
                {
                    public void TestMethod(Feed feed)
                    {
                        var subscription = feed.Subscribe(() => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SubscribeCalledWithoutAReceiver_NoDiagnostic()
    {
        // With no receiver there is nothing to identify the sequence by.
        string test = """
            using System;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public IDisposable Subscribe(Action handler) => null;

                    public void TestMethod()
                    {
                        var subscription = Subscribe(() => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SubscribeOnAnObservableOfAnArrayType_NoDiagnostic()
    {
        // An array element type is not a named type, so it cannot be one of this library's event
        // argument types.
        string test = """
            using System;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(IObservable<int[]> batches, IObserver<int[]> handler)
                    {
                        var subscription = batches.Subscribe(handler);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handle assigned after its declaration is reported, at the declaration, exactly as
    /// one assigned in the declaration is.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_AssignedAfterDeclaration_ReportsDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> {|#0:observer|};
                        observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        testState.ExpectedDiagnostics.Add(new DiagnosticResult(
            BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a handle assigned after its declaration and then disposed is not reported, and that
    /// an assignment of something that is not a subscription handle is ignored.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_AssignedAfterDeclarationAndDisposed_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> observer;
                        observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        observer.Dispose();

                        int count;
                        count = driver.Log.OnEntryAdded.CurrentObserverCount;

                        EventObserver<EntryAddedEventArgs> declared = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        declared = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        declared.Dispose();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an assignment to something other than a local declared in this body is ignored.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_AssignedToFieldAndToProperty_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private EventObserver<EntryAddedEventArgs> field;

                    private EventObserver<EntryAddedEventArgs> Held { get; set; }

                    public void TestMethod(BiDiDriver driver)
                    {
                        // A local of its own, so the search for the assigned name has something to
                        // walk past before concluding the name is not a local of this body.
                        EventObserver<EntryAddedEventArgs> local = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        local.Dispose();
                        field = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        this.Held = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that two observers declared with the same name in sibling scopes are judged separately, so a
    /// disposal in one scope does not hide a leak in the other.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ObserversWithSameNameInSiblingScopes_OneLeaked_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, bool flag)
                    {
                        if (flag)
                        {
                            EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                            observer.Dispose();
                        }
                        else
                        {
                            EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(e => { });
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer assigned after its declaration, in one of two sibling scopes that reuse the
    /// name, is matched to its own declaration.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ObserversAssignedAfterDeclarationInSiblingScopes_OneLeaked_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, bool flag)
                    {
                        if (flag)
                        {
                            EventObserver<EntryAddedEventArgs> {|#0:observer|};
                            observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        }
                        else
                        {
                            EventObserver<EntryAddedEventArgs> observer;
                            observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                            observer.Dispose();
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer declared in a switch section, whose scope is the whole switch block, is found
    /// disposed within that block.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ObserverDeclaredInSwitchSection_DisposedInSameSection_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, int which)
                    {
                        switch (which)
                        {
                            case 1:
                                EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                                observer.Dispose();
                                break;
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer assigned to a local that no local declaration statement declares -- one declared by
    /// a <c>for</c> initializer or as an <c>out</c> variable -- is not tracked from the assignment.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ObserverAssignedToLocalNotDeclaredByStatement_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private static bool TryGetObserver(out EventObserver<EntryAddedEventArgs> observer)
                    {
                        observer = null;
                        return false;
                    }

                    public void TestMethod(BiDiDriver driver)
                    {
                        for (EventObserver<EntryAddedEventArgs> loopObserver = null; loopObserver == null;)
                        {
                            loopObserver = driver.Log.OnEntryAdded.AddObserver(e => { });
                        }

                        if (!TryGetObserver(out EventObserver<EntryAddedEventArgs> outObserver))
                        {
                            outObserver = driver.Log.OnEntryAdded.AddObserver(e => { });
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer declared by a top-level statement and never disposed is reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ObserverInTopLevelProgram_NotDisposed_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            BiDiDriver driver = new BiDiDriver();
            EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(e => { });

            namespace TestApp
            {
                public class Helper
                {
                    public void Release(EventObserver<EntryAddedEventArgs> observer)
                    {
                        observer.Dispose();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = testCode,
            TestState = { OutputKind = OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventObserver_DisposedThroughNullForgivingReceiver_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.IO;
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
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        observer!.Dispose();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventObserver_DisposedThroughCastReceiver_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.IO;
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
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        ((IDisposable)observer).Dispose();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventObserver_DisposeMethodGroupRegistered_NoDiagnostic()
    {
        // The method group is called when the token is canceled, so the handle is disposed.
        string test = """
            #nullable enable
            using System;
            using System.IO;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, CancellationToken cancellationToken)
                    {
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        cancellationToken.Register(observer.Dispose);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EventObserver_OtherReceiversDisposed_ReportsWarning()
    {
        // Disposing something reached another way does not dispose the handle.
        string test = """
            #nullable enable
            using System;
            using System.IO;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public sealed class Holder
                    {
                        public IDisposable Resource { get; } = new MemoryStream();
                    }

                    private static IDisposable CreateResource() => new MemoryStream();

                    public void TestMethod(BiDiDriver driver, Holder holder)
                    {
                        EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                        holder.Resource.Dispose();
                        CreateResource().Dispose();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver006_ObserverDisposalAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ObserverWhoseIdIsHandedOn_NoDiagnostic()
    {
        string testCode = """
            using System.Collections.Generic;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private string? lastId;

                    public string TestMethod(BiDiDriver driver, List<string> ids)
                    {
                        EventObserver<EntryAddedEventArgs> local = driver.Log.OnEntryAdded.AddObserver(e => { });
                        string id = local.Id;
                        driver.Log.OnEntryAdded.RemoveObserver(id);

                        EventObserver<EntryAddedEventArgs> stored = driver.Log.OnEntryAdded.AddObserver(e => { });
                        this.lastId = stored.Id;

                        EventObserver<EntryAddedEventArgs> listed = driver.Log.OnEntryAdded.AddObserver(e => { });
                        ids.Add(listed!.Id);

                        EventObserver<EntryAddedEventArgs> returned = driver.Log.OnEntryAdded.AddObserver(e => { });
                        return returned.Id;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task ObserverBesideAnotherWhoseIdIsHandedOn_ReportsWarning()
    {
        string testCode = """
            using System.Collections.Generic;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, EventObserver<EntryAddedEventArgs> other, List<string> ids)
                    {
                        EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(e => { });
                        ids.Add(other.Id);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("EventObserver", "observer"));
    }

    [Fact]
    public async Task ObserverWhoseIdIsOnlyRead_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public int TestMethod(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(e => { });
                        return observer.Id.Length;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("EventObserver", "observer"));
    }


    [Fact]
    public async Task HandleDisposedThroughConfigureAwaitOrHandedToConsumerCode_NoDiagnostic()
    {
        // A consumer's extension method, the ConfigureAwait forms of await using, an anonymous object and an
        // expression-bodied local function each dispose the handle or hand it on.
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Runtime.CompilerServices;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public static class DisposableExtensions
                {
                    public static void DisposeWith(this IDisposable disposable, List<IDisposable> bag) => bag.Add(disposable);
                }

                public class TestClass
                {
                    private readonly List<IDisposable> bag = new List<IDisposable>();

                    public async Task<object> TestMethod(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> extended = driver.Log.OnEntryAdded.AddObserver(e => { });
                        extended.DisposeWith(this.bag);

                        EventDataCollector<EntryAddedEventArgs> statement = driver.Log.OnEntryAdded.AddDataCollector();
                        await using (statement.ConfigureAwait(false))
                        {
                        }

                        EventObserver<EntryAddedEventArgs> declared = driver.Log.OnEntryAdded.AddObserver(e => { });
                        await using ConfiguredAsyncDisposable resource = declared.ConfigureAwait(false);

                        EventObserver<EntryAddedEventArgs> local = driver.Log.OnEntryAdded.AddObserver(e => { });
                        EventObserver<EntryAddedEventArgs> GetLocal() => local;

                        EventObserver<EntryAddedEventArgs> named = driver.Log.OnEntryAdded.AddObserver(e => { });
                        EventObserver<EntryAddedEventArgs> anonymous = driver.Log.OnEntryAdded.AddObserver(e => { });
                        return new { anonymous, Named = named, Getter = (Func<EventObserver<EntryAddedEventArgs>>)GetLocal };
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(testCode);
    }

    [Fact]
    public async Task HandleReceivingOnlyFrameworkOrLibraryMethods_ReportsWarning()
    {
        string testCode = """
            using System;
            using System.Runtime.CompilerServices;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> {|#0:printed|} = driver.Log.OnEntryAdded.AddObserver(e => { });
                        Console.WriteLine(printed.ToString());

                        EventObserver<EntryAddedEventArgs> {|#1:configured|} = driver.Log.OnEntryAdded.AddObserver(e => { });
                        ConfiguredAsyncDisposable kept = configured.ConfigureAwait(false);

                        EventObserver<EntryAddedEventArgs> {|#2:capturing|} = driver.Log.OnEntryAdded.AddObserver(e => { });
                        capturing.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("EventObserver", "printed"),
            new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(1).WithArguments("EventObserver", "configured"),
            new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(2).WithArguments("EventObserver", "capturing"));
    }

    [Fact]
    public async Task HandleDeclaredUnderLabel_IsJudgedInTheEnclosingBlock()
    {
        // A label is not a scope, so the disposal after a labeled declaration is found, and a labeled handle that is
        // never disposed is still reported.
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void Disposed(BiDiDriver driver, bool again)
                    {
                        top: EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        observer.Dispose();
                        if (again)
                        {
                            goto top;
                        }
                    }

                    public void Leaked(BiDiDriver driver, bool again)
                    {
                        top: EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(e => { });
                        if (again)
                        {
                            goto top;
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("EventObserver", "observer"));
    }


    [Fact]
    public async Task HandleGivenAnotherNameOrType_IsHandedOn()
    {
        // as, ?? and a pattern give the handle another name or type; what happens to it then is not this local's
        // business. A type test that declares nothing does not.
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public IDisposable AsConversion(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        IDisposable? disposable = observer as IDisposable;
                        return disposable!;
                    }

                    public IDisposable Coalesced(BiDiDriver driver, IDisposable? other)
                    {
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        return other ?? observer;
                    }

                    public void Pattern(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        if (observer is IDisposable disposable)
                        {
                            disposable.Dispose();
                        }
                    }

                    public void ReceiverThroughAs(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        (observer as IDisposable)?.Dispose();
                        EventObserver<EntryAddedEventArgs> second = driver.Log.OnEntryAdded.AddObserver(e => { });
                        (second as IDisposable).Dispose();
                    }

                    public bool OnlyTested(BiDiDriver driver)
                    {
                        EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(e => { });
                        return observer is null || !(observer is IDisposable);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("EventObserver", "observer"));
    }

    /// <summary>
    /// Tests that a handle handed on, or disposed, through any wrapper an expression can be written under is not reported.
    /// </summary>
    /// <param name="returnType">The method's return type.</param>
    /// <param name="statements">The statements that hand the handle on or dispose it.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("object?", "return flag switch { true => observer, _ => null };")]
    [InlineData("object", "return (observer, 1);")]
    [InlineData("Func<object>", "return () => (observer!);")]
    [InlineData("void", "Keep((observer, 1));")]
    [InlineData("void", "using (observer!) { }")]
    [InlineData("void", "using ((observer)) { }")]
    [InlineData("void", "using ((IDisposable)observer) { }")]
    [InlineData("void", "Run((Action)observer.Dispose);")]
    [InlineData("void", "Run((observer.Dispose));")]
    [InlineData("void", "this.Closed += observer.Dispose;")]
    [InlineData("void", "Closed += observer.Dispose;")]
    [InlineData("void", "this.cleanup = observer.Dispose;")]
    [InlineData("Action", "return observer.Dispose;")]
    public async Task EventObserver_HandedOnOrDisposedThroughWrapper_NoDiagnostic(string returnType, string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(CreateWrapperSource(
            returnType,
            $"EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => {{ }}); {statements}"));
    }

    /// <summary>
    /// Tests that a handle assigned in the parenthesized header of a <c>using</c> statement is not reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_AssignedInParenthesizedUsingHeader_NoDiagnostic()
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(CreateWrapperSource(
            "void",
            "EventObserver<EntryAddedEventArgs> observer; using ((observer = driver.Log.OnEntryAdded.AddObserver(e => { }))) { }"));
    }

    /// <summary>
    /// Tests that a handle whose <c>AddObserver</c> call is itself written under a wrapper is reported when it is never
    /// disposed, and that a disposal method group merely kept in a local is not a disposal.
    /// </summary>
    /// <param name="statements">The statements, with the handle marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("EventObserver<EntryAddedEventArgs> {|#0:observer|} = (driver.Log.OnEntryAdded.AddObserver(e => { }));")]
    [InlineData("EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(e => { })!;")]
    [InlineData("EventObserver<EntryAddedEventArgs> {|#0:observer|}; observer = (driver.Log.OnEntryAdded.AddObserver(e => { }));")]
    [InlineData("EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(e => { }); Action kept = observer.Dispose;")]
    [InlineData("Action kept; EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(e => { }); { Action inner; inner = observer.Dispose; }")]
    public async Task EventObserver_CreatedUnderWrapperAndNotDisposed_ReportsWarning(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(
            CreateWrapperSource("void", statements),
            new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("EventObserver", "observer"));
    }

    /// <summary>
    /// Tests that a handle disposed through a delegate kept in a local, or that a query or a consumer's extension property
    /// takes over, is not reported.
    /// </summary>
    /// <param name="returnType">The method's return type.</param>
    /// <param name="statements">The statements after the handle is created.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("void", "Action dispose = observer.Dispose; dispose();")]
    [InlineData("void", "var dispose = (Action)observer.Dispose; Run(dispose);")]
    [InlineData("void", "Action dispose; dispose = observer.Dispose; dispose();")]
    [InlineData("object", "return from item in new[] { 1 } select observer;")]
    [InlineData("object", "return from item in new[] { 1 } let kept = observer select kept.Id;")]
    [InlineData("object", "return from item in new[] { 1 } group observer by item;")]
    [InlineData("void", "_ = observer.Gone;")]
    [InlineData("void", "_ = observer?.Gone;")]
    public async Task EventObserver_DisposedOrHandedOnInAnotherForm_NoDiagnostic(string returnType, string statements)
    {
        string source = CreateWrapperSource(returnType, $"EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => {{ }}); {statements}")
            .Replace("using WebDriverBiDi.Log;", "using System.Linq;\nusing WebDriverBiDi.Log;");
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(source + """

            namespace TestApp
            {
                public static class ObserverExtensions
                {
                    extension(EventObserver<EntryAddedEventArgs> observer)
                    {
                        public bool Gone { get { observer.Dispose(); return true; } }
                    }
                }
            }
            """);
    }

    /// <summary>
    /// Tests that a disposal delegate that is only ever given another value, and a property of the library's own, dispose
    /// nothing.
    /// </summary>
    /// <param name="statements">The statements after the handle is created.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Action kept = observer.Dispose; kept = () => { };")]
    [InlineData("_ = observer.IsCapturing;")]
    public async Task EventObserver_NotDisposedByWhatFollows_ReportsWarning(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(
            CreateWrapperSource("void", $"EventObserver<EntryAddedEventArgs> {{|#0:observer|}} = driver.Log.OnEntryAdded.AddObserver(e => {{ }}); {statements}"),
            new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("EventObserver", "observer"));
    }

    private static string CreateWrapperSource(string returnType, string statements)
    {
        return $$"""
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private Action? cleanup;

                    private event Action? Closed;

                    public {{returnType}} TestMethod(BiDiDriver driver, bool flag)
                    {
                        {{statements}}
                    }

                    private static void Run(Action action) => action();

                    private static void Keep((EventObserver<EntryAddedEventArgs>, int) pair)
                    {
                    }
                }
            }
            """;
    }

    /// <summary>
    /// Tests that an observer disposed through one arm of a conditional receiver is left to the code that chooses.
    /// </summary>
    /// <param name="receiver">The conditional receiver, with its member access operator.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("(useFirst ? first : other).")]
    [InlineData("(useFirst ? first : other)!.")]
    [InlineData("(useFirst ? other : (first))?.")]
    public async Task ObserverDisposedThroughConditionalReceiver_NoDiagnostic(string receiver)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(ObservableEvent<NavigationEventArgs> navigated, EventObserver<NavigationEventArgs> other, bool useFirst)
                    {
                        EventObserver<NavigationEventArgs> first = navigated.AddObserver(args => { });
                        {{receiver}}Dispose();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that an observer, or its id, that reaches another owner is not reported, however it is handed on.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("EventObserver<EntryAddedEventArgs>? observer = driver.Log.OnEntryAdded.AddObserver(args => { }); using (observer as IDisposable) { }")]
    [InlineData("EventObserver<EntryAddedEventArgs>? observer = driver.Log.OnEntryAdded.AddObserver(args => { }); using (flag ? observer : other) { }")]
    [InlineData("EventObserver<EntryAddedEventArgs>? observer = driver.Log.OnEntryAdded.AddObserver(args => { }); using (observer ?? other) { }")]
    [InlineData("EventObserver<EntryAddedEventArgs>? observer = driver.Log.OnEntryAdded.AddObserver(args => { }); switch (observer) { case IDisposable disposable: disposable.Dispose(); break; }")]
    [InlineData("EventObserver<EntryAddedEventArgs>? observer = driver.Log.OnEntryAdded.AddObserver(args => { }); _ = observer switch { IDisposable disposable => disposable, _ => null };")]
    [InlineData("EventObserver<EntryAddedEventArgs>? observer = driver.Log.OnEntryAdded.AddObserver(args => { }); ref EventObserver<EntryAddedEventArgs>? alias = ref observer; alias?.Dispose();")]
    [InlineData("EventObserver<EntryAddedEventArgs>? observer = driver.Log.OnEntryAdded.AddObserver(args => { }); if (observer?.Id is string id) { driver.Log.OnEntryAdded.RemoveObserver(id); }")]
    [InlineData("EventObserver<EntryAddedEventArgs>? observer = driver.Log.OnEntryAdded.AddObserver(args => { }); Use(observer?.Id);")]
    [InlineData("EventObserver<EntryAddedEventArgs>? observer; this.kept = observer = driver.Log.OnEntryAdded.AddObserver(args => { });")]
    [InlineData("EventObserver<EntryAddedEventArgs>? observer; return observer = driver.Log.OnEntryAdded.AddObserver(args => { });")]
    [InlineData("EventObserver<EntryAddedEventArgs>? observer; Use(observer = driver.Log.OnEntryAdded.AddObserver(args => { }));")]
    public async Task ObserverHandedOnInAnotherForm_NoDiagnostic(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private EventObserver<EntryAddedEventArgs>? kept;

                    private static void Use(object? value) { }

                    public object? TestMethod(BiDiDriver driver, EventObserver<EntryAddedEventArgs>? other, bool flag)
                    {
                        {{statement}}
                        return null;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that inspecting an observer or its id does not hand the observer on.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("EventObserver<EntryAddedEventArgs>? {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(args => { }); switch (observer) { case null: break; default: break; }")]
    [InlineData("EventObserver<EntryAddedEventArgs>? {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(args => { }); _ = observer switch { null => 1, _ => 2 };")]
    [InlineData("EventObserver<EntryAddedEventArgs>? {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(args => { }); if (observer?.Id == null) { }")]
    [InlineData("EventObserver<EntryAddedEventArgs>? {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(args => { }); _ = other?.Id;")]
    [InlineData("EventObserver<EntryAddedEventArgs>? {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(args => { }); int length = observer?.Id.Length ?? 0;")]
    public async Task ObserverMerelyInspected_ReportsDiagnostic(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private EventObserver<EntryAddedEventArgs>? kept;

                    private static void Use(object? value) { }

                    public object? TestMethod(BiDiDriver driver, EventObserver<EntryAddedEventArgs>? other, bool flag)
                    {
                        {{statement}}
                        return null;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that disposing another observer does not count for this one.
    /// </summary>
    /// <param name="statement">The statement under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(e => { }); other.Dispose();")]
    [InlineData("EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(e => { }); using (other) { }")]
    [InlineData("EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(e => { }); await using (other.ConfigureAwait(false)) { }")]
    [InlineData("EventObserver<EntryAddedEventArgs> {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(e => { }); other.Release();")]
    [InlineData("EventObserver<EntryAddedEventArgs> {|#0:observer|}; (observer) = driver.Log.OnEntryAdded.AddObserver(e => { });")]
    public async Task AnotherObserverDisposed_StillReportsWarning(string statement)
    {
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            public static class Extensions
            {
                public static void Release(this EventObserver<EntryAddedEventArgs> observer) => observer.Dispose();
            }

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver driver, EventObserver<EntryAddedEventArgs> other)
                {
                    {{statement}}
                    await Task.Yield();
                }
            }
            """;

        DiagnosticResult[] expected = statement.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("EventObserver", "observer")]
            : [];

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(testCode, expected);
    }
}
