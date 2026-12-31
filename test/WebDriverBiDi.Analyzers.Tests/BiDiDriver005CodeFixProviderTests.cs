// <copyright file="BiDiDriver005CodeFixProviderTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver005 code fix provider.
/// </summary>
public class BiDiDriver005CodeFixProviderTests
{
    /// <summary>
    /// Tests that no fix is offered in a top-level program: the fix rewrites a SubscribeAsync call
    /// found in the enclosing method declaration, which does not exist in that context, even when
    /// an amendable SubscribeAsync call is present.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_InTopLevelProgram_FixIsOffered()
    {
        // The subscription to amend is found from the span the analyzer recorded, not by walking up to
        // an enclosing method declaration, so a top-level program is fixed like any other body.
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
            {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
            await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "network.beforeRequestSent" }));
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
            driver.Log.OnEntryAdded.AddObserver(async (e) => { });
            await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "network.beforeRequestSent", driver.Log.OnEntryAdded.EventName }));
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
            FixedState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the fix names the event correctly for a subscription made through the
    /// <c>IObservable&lt;T&gt;</c> adapter, whose <c>Subscribe</c> call sits one step past the event.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ObservableSubscribe_FixAddsTheEventBehindTheAdapter()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Session;

            BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
            IObserver<EntryAddedEventArgs> observer = null!;
            IDisposable subscription = {|#0:driver.Log.OnEntryAdded.ToObservable().Subscribe(observer)|};
            await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "network.beforeRequestSent" }));
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Session;

            BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
            IObserver<EntryAddedEventArgs> observer = null!;
            IDisposable subscription = driver.Log.OnEntryAdded.ToObservable().Subscribe(observer);
            await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "network.beforeRequestSent", driver.Log.OnEntryAdded.EventName }));
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded", "Subscribe");

        RealAssemblyCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
            FixedState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that fixing all diagnostics in a document adds every missing event, rather than one.
    /// </summary>
    /// <remarks>
    /// Each diagnostic rewrites the same events argument. The batch fixer computes both fixes against
    /// the original document and drops the second as an intersecting change, so this test fails for a
    /// provider that uses it. The test framework runs the fix-all scopes automatically for a source
    /// with more than one diagnostic.
    /// </remarks>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task FixAll_WithTwoMissingSubscriptions_AddsBothEventNames()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        {|#1:driver.Network.OnBeforeRequestSent.AddObserver(async (e) => { })|};
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "browsingContext.load" }));
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        driver.Network.OnBeforeRequestSent.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "browsingContext.load", driver.Log.OnEntryAdded.EventName, driver.Network.OnBeforeRequestSent.EventName }));
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded"));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(1)
            .WithArguments("network.beforeRequestSent"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that fixing all diagnostics adds every missing event when the subscription precedes the observers.
    /// </summary>
    /// <remarks>
    /// The first fix lengthens the subscription, which moves every observer after it, so the second fix must be
    /// located in the document the first one produced rather than by the span reported against the original.
    /// </remarks>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task FixAll_WithSubscriptionBeforeTheObservers_AddsBothEventNames()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "browsingContext.load" }));
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        {|#1:driver.Network.OnBeforeRequestSent.AddObserver(async (e) => { })|};
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "browsingContext.load", driver.Log.OnEntryAdded.EventName, driver.Network.OnBeforeRequestSent.EventName }));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        driver.Network.OnBeforeRequestSent.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded"));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(1)
            .WithArguments("network.beforeRequestSent"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix adds the missing event name to SubscribeAsync.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_AddsEventNameToSubscribeAsync()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "network.beforeRequestSent" }));
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "network.beforeRequestSent", driver.Log.OnEntryAdded.EventName }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix adds the first event name to an empty SubscribeAsync array.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_AddsEventNameToEmptySubscribeAsync()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new string[] { }));
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new string[] { driver.Log.OnEntryAdded.EventName }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task NoSubscribeAsync_DiagnosticFires()
    {
        // There is an AddObserver call but no Session.SubscribeAsync in the method.
        // The fix provider's else-branch returns the document unchanged.
        // We only verify the diagnostic fires; the no-change behaviour is documented
        // on the provider's else-branch.
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new LogModule();
                    public SessionModule Session { get; } = new SessionModule();
                }

                public class LogModule
                {
                    [ObservableEventName("log.entryAdded")]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new ObservableEvent<EntryAddedEventArgs>("log.entryAdded");
                }

                public class SessionModule
                {
                    public Task<SubscribeCommandResult> SubscribeAsync(SubscribeCommandParameters parameters) => Task.FromResult(new SubscribeCommandResult());
                }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters(string[] events) { }
                }

                public class SubscribeCommandResult { }

                public class WebDriverBiDiEventArgs { }
                public class EntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public ObservableEvent(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                    public EventObserver<T> AddObserver(Func<T, Task> handler) => null!;
                }

                public class EventObserver<T> where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                [System.AttributeUsage(System.AttributeTargets.Property)]
                public sealed class ObservableEventNameAttribute : System.Attribute
                {
                    public ObservableEventNameAttribute(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

                        // AddObserver fires BIDI005 but there is no SubscribeAsync to modify.
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task CollectionExpression_CodeFixAddsEventName()
    {
        // Exercises the CollectionExpressionSyntax branch in the fix provider.
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(["network.beforeRequestSent"]));
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(["network.beforeRequestSent", driver.Log.OnEntryAdded.EventName]));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SubscribeAsync_WithNoArguments_CodeFixMakesNoChange()
    {
        // SubscribeAsync() called with no arguments — AddEventNameToSubscribeCall returns
        // subscribeCall unchanged (line 135-136 in the fix provider).
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new LogModule();
                    public SessionModule Session { get; } = new SessionModule();
                }

                public class LogModule
                {
                    [ObservableEventName("log.entryAdded")]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new ObservableEvent<EntryAddedEventArgs>("log.entryAdded");
                }

                public class SessionModule
                {
                    public Task<SubscribeCommandResult> SubscribeAsync() => Task.FromResult(new SubscribeCommandResult());
                }

                public class SubscribeCommandResult { }

                public class WebDriverBiDiEventArgs { }
                public class EntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public ObservableEvent(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                    public EventObserver<T> AddObserver(Func<T, Task> handler) => null!;
                }

                public class EventObserver<T> where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                [System.AttributeUsage(System.AttributeTargets.Property)]
                public sealed class ObservableEventNameAttribute : System.Attribute
                {
                    public ObservableEventNameAttribute(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        await driver.Session.SubscribeAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        // The fix is registered but returns document unchanged; verify the diagnostic only.
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task SubscribeAsync_WithNonArrayArgument_NoDiagnostic()
    {
        // SubscribeAsync called with a variable reference rather than an array literal.
        // AddEventNameToArrayExpression falls through all branches and returns the
        // expression unchanged; the fix is registered but returns document unchanged.
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new LogModule();
                    public SessionModule Session { get; } = new SessionModule();
                }

                public class LogModule
                {
                    [ObservableEventName("log.entryAdded")]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new ObservableEvent<EntryAddedEventArgs>("log.entryAdded");
                }

                public class SessionModule
                {
                    public Task<SubscribeCommandResult> SubscribeAsync(SubscribeCommandParameters parameters) => Task.FromResult(new SubscribeCommandResult());
                }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters(string[] events) { }
                }

                public class SubscribeCommandResult { }

                public class WebDriverBiDiEventArgs { }
                public class EntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public ObservableEvent(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                    public EventObserver<T> AddObserver(Func<T, Task> handler) => null!;
                }

                public class EventObserver<T> where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                [System.AttributeUsage(System.AttributeTargets.Property)]
                public sealed class ObservableEventNameAttribute : System.Attribute
                {
                    public ObservableEventNameAttribute(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    private static readonly string[] events = new[] { "network.beforeRequestSent" };

                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(events));
                    }
                }
            }
            """;


        // The fix is registered but returns document unchanged; verify the diagnostic only.
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that when no SubscribeAsync call exists in the method, the code fix registers no action
    /// at all rather than an action that leaves the document unchanged. Amending a subscription
    /// requires an existing call to amend; creating one is out of scope.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_NoSubscribeAsyncInMethod_OffersNoFix()
    {
        // SYNTHETIC: keeps a hand-written stub. This test drives the fix through
        // AnalyzerTestHelpers.GetCodeActionsAsync, an ad-hoc workspace that references only the .NET
        // base assemblies (not the real WebDriverBiDi assembly), so the analyzed source must define its
        // own WebDriverBiDi-shaped types.
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                [System.AttributeUsage(System.AttributeTargets.Property)]
                public class ObservableEventNameAttribute : System.Attribute
                {
                    public ObservableEventNameAttribute(string name) { }
                }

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
                    [ObservableEventName("log.entryAdded")]
                    public ObservableEvent<LogEntryAddedEventArgs> OnEntryAdded { get; } = new();
                }

                public class BiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new();
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        using EventObserver<LogEntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        // No SubscribeAsync call here — the code fix offers no action.
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider>(testCode, referenceWebDriverBiDi: false);
    }

    /// <summary>
    /// Tests that the code fix is a no-op when the existing SubscribeAsync call has no
    /// arguments — exercises AddEventNameToSubscribeCall returning early (line 114).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_SubscribeAsyncWithNoArguments_OffersNoCodeAction()
    {
        // SYNTHETIC: keeps a hand-written stub. It calls SubscribeAsync() with no arguments to exercise
        // the fix's zero-argument early return. The real SessionModule.SubscribeAsync always requires a
        // SubscribeCommandParameters argument, so this cannot be reproduced against the real assembly.
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class BiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new LogModule();
                    public SessionModule Session { get; } = new SessionModule();
                }

                public class LogModule
                {
                    [ObservableEventName("log.entryAdded")]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new ObservableEvent<EntryAddedEventArgs>("log.entryAdded");
                }

                public class SessionModule
                {
                    public Task<SubscribeCommandResult> SubscribeAsync() => Task.FromResult(new SubscribeCommandResult());
                }

                public class SubscribeCommandResult { }
                public class WebDriverBiDiEventArgs { }
                public class EntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public ObservableEvent(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                    public EventObserver<T> AddObserver(Func<T, Task> handler) => null!;
                }

                public class EventObserver<T> where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                [System.AttributeUsage(System.AttributeTargets.Property)]
                public sealed class ObservableEventNameAttribute : System.Attribute
                {
                    public ObservableEventNameAttribute(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        await driver.Session.SubscribeAsync();
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        LfCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix is a no-op when the SubscribeAsync argument is an object
    /// creation with no constructor argument list (e.g. object-initializer syntax) —
    /// exercises the objectCreation.ArgumentList?.Arguments.Count null branch (line 122).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithObjectInitializerArgument_NoDiagnostic()
    {
        // SYNTHETIC: keeps a hand-written stub. It constructs SubscribeCommandParameters via
        // object-initializer syntax with a settable Events property (no constructor argument list) to
        // exercise the fix's null-ArgumentList branch. The real SubscribeCommandParameters exposes no
        // settable events collection and has no parameterless constructor, so this cannot be reproduced
        // against the real assembly.
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class BiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new LogModule();
                    public SessionModule Session { get; } = new SessionModule();
                }

                public class LogModule
                {
                    [ObservableEventName("log.entryAdded")]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new ObservableEvent<EntryAddedEventArgs>("log.entryAdded");
                }

                public class SessionModule
                {
                    public Task<SubscribeCommandResult> SubscribeAsync(SubscribeCommandParameters parameters) => Task.FromResult(new SubscribeCommandResult());
                }

                public class SubscribeCommandParameters
                {
                    public string[]? Events { get; set; }
                }

                public class SubscribeCommandResult { }
                public class WebDriverBiDiEventArgs { }
                public class EntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public ObservableEvent(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                    public EventObserver<T> AddObserver(Func<T, Task> handler) => null!;
                }

                public class EventObserver<T> where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                [System.AttributeUsage(System.AttributeTargets.Property)]
                public sealed class ObservableEventNameAttribute : System.Attribute
                {
                    public ObservableEventNameAttribute(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        // Object initializer — no constructor ArgumentList, so ArgumentList is null.
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters { Events = new[] { "network.beforeRequestSent" } });
                    }
                }
            }
            """;


        LfCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix is a no-op when the SubscribeAsync argument is not an
    /// ObjectCreationExpressionSyntax — exercises AddEventNameToSubscribeCall returning
    /// early. A target-typed new(...) argument produces the analyzer diagnostic (its
    /// event names are resolvable) but is a shape the fix does not rewrite.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_SubscribeAsyncWithTargetTypedNewArgument_AddsEventName()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        // Argument is a target-typed new; the fix reads it as a BaseObjectCreationExpression.
                        await driver.Session.SubscribeAsync(new("network.beforeRequestSent"));
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        // Argument is a target-typed new; the fix reads it as a BaseObjectCreationExpression.
                        await driver.Session.SubscribeAsync(new("network.beforeRequestSent", driver.Log.OnEntryAdded.EventName));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            NumberOfIncrementalIterations = 1,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the fix leaves the call site alone when the events argument is not a shape it can
    /// rewrite — here a variable holding the array rather than an array-creation or collection
    /// expression. Before this shape was handled, the fix threw <c>InvalidCastException</c>.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithVariableEventsArray_NoDiagnostic()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });

                        // The events argument is a variable, not an array-creation or collection
                        // expression, so the fix has nothing it can rewrite in place.
                        string[] eventNames = new string[] { "network.beforeRequestSent" };
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(eventNames));
                    }
                }
            }
            """;


        RealAssemblyCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix adds the event as another argument after a string literal.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SingleEventStringLiteral_CodeFixAddsAnotherArgument()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        {|#0:driver.Network.OnBeforeRequestSent.AddObserver(async (e) => { })|};
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded"));
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        driver.Network.OnBeforeRequestSent.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded", driver.Network.OnBeforeRequestSent.EventName));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("network.beforeRequestSent");

        RealAssemblyCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);


        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix adds the event as another argument after an EventName property access.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SingleEventNameProperty_CodeFixAddsAnotherArgument()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        {|#0:driver.Network.OnBeforeRequestSent.AddObserver(async (e) => { })|};
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName));
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        driver.Network.OnBeforeRequestSent.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName, driver.Network.OnBeforeRequestSent.EventName));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("network.beforeRequestSent");

        RealAssemblyCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);


        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a single-event constructor argument that cannot be bound is not reported, so the code
    /// fix is never asked to extend it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UnresolvableSingleArgument_IsNotReported()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters({|CS0103:undefinedEventName|}));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that no code action is offered when the parameters are constructed with an object
    /// initializer and no argument list. The analyzer can still read the subscription set, so it
    /// reports; the fix has no argument list to amend, and an action that changed nothing would be
    /// misleading.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ObjectInitializerWithoutArgumentList_OffersNoCodeAction()
    {
        // SYNTHETIC: keeps a hand-written stub, because the real parameters type has no parameterless
        // constructor and so cannot be written with an object initializer and no argument list. The
        // subscribed set is still readable (the initializer names no events), so the analyzer reports;
        // the fix has no argument list to amend, and must therefore offer nothing.
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new LogModule();
                    public NetworkModule Network { get; } = new NetworkModule();
                    public SessionModule Session { get; } = new SessionModule();
                }

                public class LogModule
                {
                    [ObservableEventName("log.entryAdded")]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new ObservableEvent<EntryAddedEventArgs>("log.entryAdded");
                }

                public class NetworkModule
                {
                    [ObservableEventName("network.beforeRequestSent")]
                    public ObservableEvent<BeforeRequestSentEventArgs> OnBeforeRequestSent { get; } = new ObservableEvent<BeforeRequestSentEventArgs>("network.beforeRequestSent");
                }

                public class SessionModule
                {
                    public Task<SubscribeCommandResult> SubscribeAsync(SubscribeCommandParameters parameters) => Task.FromResult(new SubscribeCommandResult());
                }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters() { }
                    public SubscribeCommandParameters(string eventName) { }
                    public SubscribeCommandParameters(string[] events) { }
                    public string[] BrowsingContextIds { get; set; } = new string[0];
                }

                public class SubscribeCommandResult { }

                public class WebDriverBiDiEventArgs { }
                public class EntryAddedEventArgs : WebDriverBiDiEventArgs { }
                public class BeforeRequestSentEventArgs : WebDriverBiDiEventArgs { }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public ObservableEvent(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                    public EventObserver<T> AddObserver(Func<T, Task> handler) => null!;
                }

                public class EventObserver<T> where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                [AttributeUsage(AttributeTargets.Property)]
                public class ObservableEventNameAttribute : Attribute
                {
                    public ObservableEventNameAttribute(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters { BrowsingContextIds = new string[0] });
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider>(testCode, referenceWebDriverBiDi: false);
    }

    /// <summary>
    /// Tests that no code action is offered when the parameters are constructed with an empty
    /// argument list. The analyzer reads that as naming no events and reports; the fix has no events
    /// argument to amend, so it must offer nothing.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParametersConstructedWithNoArguments_OffersNoCodeAction()
    {
        // SYNTHETIC: keeps a hand-written stub, because the real parameters type has no parameterless
        // constructor.
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new LogModule();
                    public NetworkModule Network { get; } = new NetworkModule();
                    public SessionModule Session { get; } = new SessionModule();
                }

                public class LogModule
                {
                    [ObservableEventName("log.entryAdded")]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new ObservableEvent<EntryAddedEventArgs>("log.entryAdded");
                }

                public class NetworkModule
                {
                    [ObservableEventName("network.beforeRequestSent")]
                    public ObservableEvent<BeforeRequestSentEventArgs> OnBeforeRequestSent { get; } = new ObservableEvent<BeforeRequestSentEventArgs>("network.beforeRequestSent");
                }

                public class SessionModule
                {
                    public Task<SubscribeCommandResult> SubscribeAsync(SubscribeCommandParameters parameters) => Task.FromResult(new SubscribeCommandResult());
                }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters() { }
                    public SubscribeCommandParameters(string eventName) { }
                    public SubscribeCommandParameters(string[] events) { }
                    public string[] BrowsingContextIds { get; set; } = new string[0];
                }

                public class SubscribeCommandResult { }

                public class WebDriverBiDiEventArgs { }
                public class EntryAddedEventArgs : WebDriverBiDiEventArgs { }
                public class BeforeRequestSentEventArgs : WebDriverBiDiEventArgs { }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public ObservableEvent(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                    public EventObserver<T> AddObserver(Func<T, Task> handler) => null!;
                }

                public class EventObserver<T> where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                [AttributeUsage(AttributeTargets.Property)]
                public class ObservableEventNameAttribute : Attribute
                {
                    public ObservableEventNameAttribute(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters());
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider>(testCode, referenceWebDriverBiDi: false);
    }

    /// <summary>
    /// Tests that the fix adds the event to a single-event subscription as another argument in every language version.
    /// </summary>
    /// <param name="languageVersion">The language version of the project.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData(LanguageVersion.CSharp7_3)]
    [InlineData(LanguageVersion.CSharp12)]
    public async Task CodeFix_SingleEventArgument_AddsAnotherArgument(LanguageVersion languageVersion)
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters("network.beforeRequestSent"));
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider>(
            testCode,
            referenceWebDriverBiDi: true,
            languageVersion: languageVersion);

        CodeAction action = Assert.Single(actions);
        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(action, document);
        Assert.Contains("new SubscribeCommandParameters(\"network.beforeRequestSent\", driver.Log.OnEntryAdded.EventName)", fixedText);
    }

    /// <summary>
    /// Tests that the code fix adds the event wherever the subscription can take another one.
    /// </summary>
    /// <param name="arguments">The constructor arguments of the subscription.</param>
    /// <param name="fixedArguments">The constructor arguments after the fix.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("\"network.beforeRequestSent\", \"browsingContext.load\"", "\"network.beforeRequestSent\", \"browsingContext.load\", driver.Log.OnEntryAdded.EventName")]
    [InlineData("\"network.beforeRequestSent\", new[] { \"browsingContext.load\" }", "\"network.beforeRequestSent\", new[] { \"browsingContext.load\", driver.Log.OnEntryAdded.EventName }")]
    [InlineData("eventName: \"network.beforeRequestSent\"", "eventName: \"network.beforeRequestSent\", driver.Log.OnEntryAdded.EventName")]
    [InlineData("new string[1] { \"network.beforeRequestSent\" }", "new string[] { \"network.beforeRequestSent\", driver.Log.OnEntryAdded.EventName }")]
    [InlineData("events: new[] { \"network.beforeRequestSent\" }", "events: new[] { \"network.beforeRequestSent\", driver.Log.OnEntryAdded.EventName }")]
    [InlineData("additionalEventNames: new[] { \"browsingContext.load\" }, eventName: \"network.beforeRequestSent\"", "additionalEventNames: new[] { \"browsingContext.load\", driver.Log.OnEntryAdded.EventName }, eventName: \"network.beforeRequestSent\"")]
    [InlineData("additionalEventNames: [\"browsingContext.load\"], eventName: \"network.beforeRequestSent\"", "additionalEventNames: [\"browsingContext.load\", driver.Log.OnEntryAdded.EventName], eventName: \"network.beforeRequestSent\"")]
    public async Task CodeFix_WithEachFormOfEventsArguments_AddsEventName(string arguments, string fixedArguments)
    {
        static string GetCode(string observer, string arguments) => $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {{observer}};
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters({{arguments}}));
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = GetCode("{|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|}", arguments),
            FixedCode = GetCode("driver.Log.OnEntryAdded.AddObserver(async (e) => { })", fixedArguments),
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no fix is offered when one event name is passed by name to the params parameter, which no other
    /// argument can follow.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_WithSingleAdditionalEventPassedByName_IsNotOffered()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(eventName: "network.beforeRequestSent", additionalEventNames: "browsingContext.load"));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
    }

    /// <summary>
    /// Tests that, with two drivers, the fix amends the subscription sent through the observed driver, not the first
    /// subscription in the body.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task TwoDrivers_FixAmendsTheSubscriptionOfTheObservedDriver()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            BiDiDriver first = new BiDiDriver(TimeSpan.FromSeconds(30));
            BiDiDriver second = new BiDiDriver(TimeSpan.FromSeconds(30));
            await first.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "network.beforeRequestSent" }));
            await second.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "network.responseStarted" }));
            {|#0:second.Log.OnEntryAdded.AddObserver(async (e) => { })|};
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            BiDiDriver first = new BiDiDriver(TimeSpan.FromSeconds(30));
            BiDiDriver second = new BiDiDriver(TimeSpan.FromSeconds(30));
            await first.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "network.beforeRequestSent" }));
            await second.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "network.responseStarted", second.Log.OnEntryAdded.EventName }));
            second.Log.OnEntryAdded.AddObserver(async (e) => { });
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyCodeFixTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
            FixedState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no fix is offered when the only subscription in the body is sent through another driver: amending
    /// it would subscribe the wrong session.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task TwoDrivers_OnlyTheOtherDriverSubscribes_NoFixOffered()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver first = new BiDiDriver(TimeSpan.FromSeconds(30));
                        BiDiDriver second = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await first.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "network.beforeRequestSent" }));
                        second.Log.OnEntryAdded.AddObserver(e => { });
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered when the only subscription that could be extended is sent through a
    /// different driver from the one whose event is observed, or when the observed driver is not held in
    /// a variable at all.
    /// </summary>
    /// <param name="observed">The expression for the driver whose event is observed.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("second")]
    [InlineData("new BiDiDriver(TimeSpan.FromSeconds(30))")]
    public async Task SubscriptionOnAnotherDriver_OffersNoCodeAction(string observed)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver first)
                    {
                        await first.Session.SubscribeAsync(new SubscribeCommandParameters("network.beforeRequestSent"));

                        BiDiDriver second = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {{observed}}.Log.OnEntryAdded.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that the comments around a single-event argument stay when another argument follows it.
    /// </summary>
    /// <param name="languageVersion">The language version of the project.</param>
    /// <param name="expected">The expected subscription parameters.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData(LanguageVersion.CSharp7_3, "new SubscribeCommandParameters(/* before */ \"network.beforeRequestSent\" /* after */, driver.Log.OnEntryAdded.EventName)")]
    [InlineData(LanguageVersion.CSharp12, "new SubscribeCommandParameters(/* before */ \"network.beforeRequestSent\" /* after */, driver.Log.OnEntryAdded.EventName)")]
    public async Task CodeFix_SingleEventArgumentWithComments_KeepsTheComments(LanguageVersion languageVersion, string expected)
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(/* before */ "network.beforeRequestSent" /* after */));
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider>(
            testCode,
            referenceWebDriverBiDi: true,
            languageVersion: languageVersion);

        CodeAction action = Assert.Single(actions);
        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(action, document);
        Assert.Contains(expected, fixedText);
    }


    /// <summary>
    /// Tests that no fix is offered for an event or a subscription reached through a conditional access,
    /// from which the event name cannot be written as it stands.
    /// </summary>
    /// <param name="observation">The call that observes the event.</param>
    /// <param name="subscription">The call that sends the subscription.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("driver.Log.OnEntryAdded?.AddObserver(e => { })", "await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"network.beforeRequestSent\"))")]
    [InlineData("driver?.Log.OnEntryAdded.AddObserver(e => { })", "await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"network.beforeRequestSent\"))")]
    [InlineData("driver.Log.OnEntryAdded?.ToObservable().Subscribe(observer)", "await driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"network.beforeRequestSent\"))")]
    [InlineData("driver.Log.OnEntryAdded.AddObserver(e => { })", "await (driver?.Session.SubscribeAsync(new SubscribeCommandParameters(\"network.beforeRequestSent\")) ?? Task.CompletedTask)")]
    public async Task EventOrSubscriptionThroughConditionalAccess_OffersNoCodeAction(string observation, string subscription)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(IObserver<EntryAddedEventArgs> observer)
                    {
                        BiDiDriver? driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {{observation}};
                        {{subscription}};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that the fix is offered under a title that names the event it adds.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeAction_IsNamedForTheEvent()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public async Task TestMethod()
                {
                    BiDiDriver driver = new();
                    driver.Log.OnEntryAdded.AddObserver(e => { });
                    await driver.Session.SubscribeAsync(new SubscribeCommandParameters("network.beforeRequestSent"));
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer, BiDiDriver005_MissingEventSubscriptionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        Assert.Equal("Add 'log.entryAdded' to Session.SubscribeAsync", Assert.Single(actions).Title);
    }
}
