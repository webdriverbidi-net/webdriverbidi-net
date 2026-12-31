// <copyright file="BiDiDriver005AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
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
/// Tests for the BiDiDriver005 analyzer that detects missing Session.SubscribeAsync calls.
/// </summary>
public class BiDiDriver005AnalyzerTests
{
    /// <summary>
    /// Tests that AddObserver without SubscribeAsync reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithoutSubscribeAsync_ReportsWarning()
    {
        string test = """
            using System;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver with SubscribeAsync does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithSubscribeAsync_NoDiagnostic()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver on the driver's connection-loss event does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnConnectionLost_NoDiagnostic()
    {
        // OnConnectionLost reports the end of the library's own connection, not a protocol event, so it needs no
        // subscription.
        string test = """
            using System;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.OnConnectionLost.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver on driver internal events does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnDriverInternalEvent_NoDiagnostic()
    {
        // The driver-level OnLogMessage event is exposed directly on the driver rather than through a
        // module property, so BIDI005 does not treat it as a protocol event needing a subscription.
        string test = """
            using System;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.OnLogMessage.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that multiple AddObserver calls without SubscribeAsync report warnings.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MultipleAddObserver_WithoutSubscribeAsync_ReportsMultipleWarnings()
    {
        string test = """
            using System;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        {|#1:driver.Network.OnBeforeRequestSent.AddObserver(async (e) => { })|};
                    }
                }
            }
            """;

        DiagnosticResult expected1 = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        DiagnosticResult expected2 = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(1)
            .WithArguments("network.beforeRequestSent");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected1);
        testState.ExpectedDiagnostics.Add(expected2);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that methods without body are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MethodWithoutBody_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public abstract class TestClass
                {
                    public abstract Task TestMethod();
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver on non-module property does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnNonModuleProperty_NoDiagnostic()
    {
        // OnEventReceived is an ObservableEvent exposed directly on the driver, not reached through a
        // module property, so BIDI005 does not require a matching Session.SubscribeAsync call.
        string test = """
            using System;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.OnEventReceived.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver on non-ObservableEvent does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnNonObservableEvent_NoDiagnostic()
    {
        // SYNTHETIC: keeps a hand-written stub. This exercises the analyzer's "receiver type name is
        // not ObservableEvent" branch with a custom CustomEvent type that has an AddObserver method but
        // is not an ObservableEvent. Every real module event is a genuine ObservableEvent<T>, so this
        // name-only lookalike cannot be reproduced against the real assembly.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public CustomModule Custom { get; } = new CustomModule();
                }

                public class CustomModule
                {
                    public CustomEvent OnCustomEvent { get; } = new CustomEvent();
                }

                public class CustomEvent
                {
                    public void AddObserver(Func<object, Task> handler) { }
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
                        driver.Custom.OnCustomEvent.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver on non-BiDiDriver variable does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnNonDriverVariable_NoDiagnostic()
    {
        // The AddObserver receiver is rooted at a LogModule variable rather than at a driver (command
        // executor), so BIDI005 does not attribute the event to a driver and reports nothing.
        string test = """
            using System;
            using System;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        var log = new BiDiDriver(TimeSpan.FromSeconds(30)).Log;
                        log.OnEntryAdded.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver with wrong event name in SubscribeAsync reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithWrongEventNameInSubscribe_ReportsWarning()
    {
        string test = """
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
                        // Wrong event name in subscription
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "network.beforeRequestSent" }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that multiple events with partial subscription reports warnings for unsubscribed events.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MultipleAddObserver_WithPartialSubscribe_ReportsWarningForUnsubscribed()
    {
        string test = """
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
                        {|#0:driver.Network.OnResponseCompleted.AddObserver(async (e) => { })|};
                        // Only subscribed to log.entryAdded and network.beforeRequestSent, missing network.responseCompleted
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded", "network.beforeRequestSent" }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("network.responseCompleted");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver with array creation syntax in SubscribeAsync works correctly.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithArrayCreationSyntax_NoDiagnostic()
    {
        string test = """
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
                        // Using explicit array creation
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new string[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver with C# 12 collection expression syntax in SubscribeAsync does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithCollectionExpressionSyntax_NoDiagnostic()
    {
        string test = """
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
                        // Using C# 12 collection expression syntax
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(["log.entryAdded"]));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver with C# 12 collection expression syntax and a wrong event name reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithCollectionExpressionSyntax_WrongEvent_ReportsWarning()
    {
        string test = """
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
                        // Wrong event name in collection expression
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(["network.beforeRequestSent"]));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that BIDI005 fires correctly when WebDriverBiDi types are metadata-backed
    /// (i.e., referenced as a compiled assembly rather than defined in source).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithoutSubscribeAsync_MetadataBacked_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        WebDriverBiDi.BiDiDriver driver = new WebDriverBiDi.BiDiDriver();
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.TestState.AdditionalReferences.Add(await CreateFakeLibMetadataReference());
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that BIDI005 does not fire when SubscribeAsync uses .EventName property access instead of a string literal.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithSubscribeAsync_EventNamePropertyAccess_NoDiagnostic()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { driver.Log.OnEntryAdded.EventName }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that BIDI005 does not fire when SubscribeAsync uses .EventName property access, with metadata-backed types.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithSubscribeAsync_EventNamePropertyAccess_MetadataBacked_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(WebDriverBiDi.BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new WebDriverBiDi.SubscribeCommandParameters(new[] { driver.Log.OnEntryAdded.EventName }));
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.TestState.AdditionalReferences.Add(await CreateFakeLibMetadataReference());

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that BIDI005 does not fire when SubscribeAsync is present, with metadata-backed types.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithSubscribeAsync_MetadataBacked_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(WebDriverBiDi.BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new WebDriverBiDi.SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.TestState.AdditionalReferences.Add(await CreateFakeLibMetadataReference());

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AddDataCollectorWithoutSubscription_ReportsWarning()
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
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync("ws://localhost:1234");
                        var collector = {|#0:driver.Log.OnEntryAdded.AddDataCollector()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded", "AddDataCollector");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ObservableSubscribeWithoutSubscription_ReportsWarning()
    {
        string testCode = """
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
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync("ws://localhost:1234");
                        IDisposable subscription = {|#0:driver.Log.OnEntryAdded.ToObservable().Subscribe(observer)|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded", "Subscribe");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AddDataCollectorWithSubscription_ReportsNothing()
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
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync("ws://localhost:1234");
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName));
                        var collector = driver.Log.OnEntryAdded.AddDataCollector();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SubscribeOnSomethingOtherThanTheAdapter_ReportsNothing()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class Feed
                {
                    public IDisposable Subscribe(Action handler) => null!;
                }

                public class TestClass
                {
                    public void TestMethod(Feed feed)
                    {
                        IDisposable subscription = feed.Subscribe(() => { });
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests SupportedDiagnostics property.
    /// </summary>
    [Fact]
    public void SupportedDiagnostics_ContainsBIDI005()
    {
        BiDiDriver005_MissingEventSubscriptionAnalyzer analyzer = new();
        System.Collections.Immutable.ImmutableArray<DiagnosticDescriptor> diagnostics = analyzer.SupportedDiagnostics;

        // Two descriptors share the ID: the AddObserver message, and the one for the other two
        // subscription shapes, which names the call that made the subscription.
        Assert.Equal(2, diagnostics.Length);
        Assert.All(diagnostics, descriptor => Assert.Equal(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, descriptor.Id));
    }

    /// <summary>
    /// Tests that AddObserver called via non-member-access invocation is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_ViaDelegate_NoDiagnostic()
    {
        // SYNTHETIC: keeps a hand-written stub. It captures AddObserver as a method group into a
        // single-parameter delegate. The real ObservableEvent<T>.AddObserver has additional optional
        // parameters, so a method-group conversion to a one-argument delegate does not bind, and the
        // real ObservableEvent<T> constructor is protected (no standalone instance can be created), so
        // this non-member-access invocation cannot be reproduced against the real assembly.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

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
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        ObservableEvent<EntryAddedEventArgs> evt = new ObservableEvent<EntryAddedEventArgs>("test.event");
                        Func<Func<EntryAddedEventArgs, Task>, EventObserver<EntryAddedEventArgs>> addObserverFunc = evt.AddObserver;
                        addObserverFunc(async (e) => { });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that unresolved AddObserver method is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_UnresolvedMethod_NoDiagnostic()
    {
        // SYNTHETIC: keeps a hand-written stub. It defines an ObservableEvent<T> with no AddObserver
        // method so the call binds to nothing (CS1061). The real ObservableEvent<T> always defines
        // AddObserver, so an unresolved AddObserver cannot be produced against the real assembly.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new LogModule();
                }

                public class LogModule
                {
                    [ObservableEventName("log.entryAdded")]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new ObservableEvent<EntryAddedEventArgs>("log.entryAdded");
                }

                public class WebDriverBiDiEventArgs { }
                public class EntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public ObservableEvent(string eventName) { EventName = eventName; }
                    public string EventName { get; }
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
                        driver.Log.OnEntryAdded.{|CS1061:AddObserver|}(async (e) => { });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver on expression with null type is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnNullTypeExpression_NoDiagnostic()
    {
        // SYNTHETIC: keeps a hand-written stub. LogModule.OnEntryAdded is typed as object, so
        // AddObserver does not resolve (CS1061). The real Log module event is a genuine
        // ObservableEvent<T> that defines AddObserver, so this cannot be reproduced against the
        // real assembly.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new LogModule();
                }

                public class LogModule
                {
                    public object OnEntryAdded { get; }
                }

                public class EventObserver<T>
                {
                    public void Dispose() { }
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
                        driver.Log.OnEntryAdded.{|CS1061:AddObserver|}(async (e) => { });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver on ObservableEvent without ObservableEventNameAttribute is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithoutObservableEventNameAttribute_NoDiagnostic()
    {
        // SYNTHETIC: keeps a hand-written stub. The module event property lacks the
        // [ObservableEventName] attribute, so no event name can be resolved. Every real module event
        // carries the attribute, so a module ObservableEvent without it cannot be reproduced against
        // the real assembly.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new LogModule();
                }

                public class LogModule
                {
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new ObservableEvent<EntryAddedEventArgs>("log.entryAdded");
                }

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
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that SubscribeAsync called via non-member-access invocation is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_ViaDelegate_NoDiagnostic()
    {
        // SYNTHETIC: keeps a hand-written stub. It captures SubscribeAsync as a method group into a
        // single-parameter delegate so the subscription is not seen as a member-access call. The real
        // SessionModule.SubscribeAsync has additional optional parameters, so a method-group conversion
        // to a one-argument delegate does not bind, and this cannot be reproduced against the real assembly.
        string test = """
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
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });

                        Func<SubscribeCommandParameters, Task<SubscribeCommandResult>> subscribeFunc = driver.Session.SubscribeAsync;
                        await subscribeFunc(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that unresolved SubscribeAsync method is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_UnresolvedMethod_StillReportsWarning()
    {
        // SYNTHETIC: keeps a hand-written stub. The SessionModule has no SubscribeAsync method, so the
        // call binds to nothing (CS1061). The real SessionModule always defines SubscribeAsync, so an
        // unresolved SubscribeAsync cannot be produced against the real assembly.
        string test = """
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
                }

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
                        await driver.Session.{|CS1061:SubscribeAsync|}(null);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver on a field (not property) is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnField_NoDiagnostic()
    {
        // SYNTHETIC: keeps a hand-written stub. The driver exposes Log (and the module exposes
        // OnEntryAdded) as fields rather than properties, exercising the analyzer's IPropertySymbol
        // requirement. The real driver and modules expose these as properties, so field-based access
        // cannot be reproduced against the real assembly.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log = new LogModule();
                }

                public class LogModule
                {
                    [ObservableEventName("log.entryAdded")]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded = new ObservableEvent<EntryAddedEventArgs>("log.entryAdded");
                }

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

                [System.AttributeUsage(System.AttributeTargets.Property | System.AttributeTargets.Field)]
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
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no diagnostic is reported when the subscribed event name comes from an
    /// <c>.EventName</c> access on a local variable. The name cannot be resolved from a local (only
    /// from an <c>ObservableEvent</c> property's attribute), so the subscription set is unknowable —
    /// and here the event genuinely is subscribed, which is what makes reporting it wrong.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithLocalVariableEventName_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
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

                        ObservableEvent<EntryAddedEventArgs> localEvent = driver.Log.OnEntryAdded;
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { localEvent.EventName }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a <c>SubscribeAsync</c> on a user type coincidentally named <c>SessionModule</c> in
    /// a namespace other than <c>WebDriverBiDi</c> is not treated as the library's session, so it does
    /// not count as a subscription; a proper library subscription still covers the observer, so no
    /// diagnostic is reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_OnSameNamedSessionModuleInOtherNamespace_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class SessionModule
                {
                    public Task SubscribeAsync(string eventName) => Task.CompletedTask;
                }

                public class NotASession
                {
                    public Task SubscribeAsync(string eventName) => Task.CompletedTask;
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));

                        SessionModule fakeSession = new SessionModule();
                        await fakeSession.SubscribeAsync("some.other.event");

                        NotASession other = new NotASession();
                        await other.SubscribeAsync("some.other.event");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Compiles a fake WebDriverBiDi-shaped library in memory so that its types appear as
    /// metadata-backed symbols in analyzer tests, matching the real-world package-consumer scenario.
    /// </summary>
    /// <summary>
    /// Tests that an observer is not reported when the driver was not created in this method and so may have been
    /// subscribed elsewhere: a driver received as a parameter (a test fixture handing its driver to a test, say), a
    /// local driver handed to a helper that may subscribe it, and a local driver obtained from a factory.
    /// </summary>
    /// <param name="driverSource">The declaration of the driver and anything done with it before the observer.</param>
    /// <param name="parameters">The method's parameter list.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("", "BiDiDriver driver")]
    [InlineData("BiDiDriver driver = new(); await SubscribeAllAsync(driver);", "")]
    [InlineData("BiDiDriver driver = CreateDriver();", "")]
    public async Task AddObserver_OnDriverThatMayBeSubscribedElsewhere_NoDiagnostic(string driverSource, string parameters)
    {
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod({{parameters}})
                    {
                        {{driverSource}}
                        using EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => Task.CompletedTask);
                        await Task.CompletedTask;
                    }

                    private static Task SubscribeAllAsync(BiDiDriver driver) => Task.CompletedTask;

                    private static BiDiDriver CreateDriver() => new();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that the CDP module's event, which carries every event of its module, is matched by a subscription to
    /// the module or to any one of its events, and by no other.
    /// </summary>
    /// <param name="subscribedName">The subscribed name.</param>
    /// <param name="isMatch">A value indicating whether the subscription covers the event.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("goog:cdp", true)]
    [InlineData("goog:cdp.Network.requestWillBeSent", true)]
    [InlineData("goog:cdpOther.event", false)]
    [InlineData("log.entryAdded", false)]
    public async Task AddObserver_OnCdpModuleOfDerivedDriver_MatchesSubscriptionToAnyCdpEvent(string subscribedName, bool isMatch)
    {
        string observer = "driver.Cdp.OnEventReceived.AddObserver(e => { })";
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Chromium.Cdp;
            using WebDriverBiDi.Session;

            public class CdpDriver : BiDiDriver
            {
                public CdpDriver()
                {
                    this.Cdp = new CdpModule(this);
                }

                public CdpModule Cdp { get; }
            }

            public class TestClass
            {
                public async Task TestMethod()
                {
                    CdpDriver driver = new CdpDriver();
                    {{(isMatch ? observer : "{|#0:" + observer + "|}")}};
                    await driver.Session.SubscribeAsync(new SubscribeCommandParameters("{{subscribedName}}"));
                }
            }
            """;

        DiagnosticResult[] expected = isMatch
            ? []
            : [new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("goog:cdp")];
        await AnalyzerTestHelpers.VerifyAnalyzerWithChromiumPackageAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that handing the driver to a custom module's constructor does not stop the driver being judged: the
    /// module keeps the driver to send commands through it, and this one subscribes nothing.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnDriverHandedToCustomModuleConstructor_ReportsWarning()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        driver.RegisterModule(new CustomModule(driver));
                        using EventObserver<EntryAddedEventArgs> observer = {|#0:driver.Log.OnEntryAdded.AddObserver(e => Task.CompletedTask)|};
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "custom";
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode, expected);
    }

    private static async Task<MetadataReference> CreateFakeLibMetadataReference()
    {
        const string librarySource = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                [AttributeUsage(AttributeTargets.Property)]
                public sealed class ObservableEventNameAttribute : Attribute
                {
                    public ObservableEventNameAttribute(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                }

                public class WebDriverBiDiEventArgs { }
                public class EntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public ObservableEvent(string eventName) { EventName = eventName; }
                    public string EventName { get; }
                    public EventObserver<T> AddObserver(Func<T, Task> handler) => null!;
                }

                public class EventObserver<T> where T : WebDriverBiDiEventArgs { }

                public abstract class Module { }

                public class LogModule : Module
                {
                    [ObservableEventName("log.entryAdded")]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new("log.entryAdded");
                }

                public class SessionModule
                {
                    public Task SubscribeAsync(SubscribeCommandParameters p) => Task.CompletedTask;
                }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters(string[] events) { }
                }

                public class BiDiDriver
                {
                    public LogModule Log { get; } = new();
                    public SessionModule Session { get; } = new();
                }
            }
            """;

        SyntaxTree tree = CSharpSyntaxTree.ParseText(librarySource);
        ImmutableArray<MetadataReference> netRefs = await ReferenceAssemblies.Net.Net100.ResolveAsync(LanguageNames.CSharp, default);

        CSharpCompilation compilation = CSharpCompilation.Create(
            "FakeLib",
            [tree],
            netRefs,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using MemoryStream stream = new();
        compilation.Emit(stream);
        stream.Position = 0;
        return MetadataReference.CreateFromStream(stream);
    }

    /// <summary>
    /// Tests that AddObserver called on an expression whose type cannot be resolved does not
    /// report a diagnostic (exercises TryGetEventName typeSymbol null-guard, line 121).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnUnresolvableType_DoesNotReportDiagnostic()
    {
        // The receiver of AddObserver uses a property that doesn't exist on the type,
        // so the semantic model cannot resolve the type of the expression.
        string test = """
            using System;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.{|CS1061:NonExistentProperty|}.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an observer added in an expression-bodied method (no block body) is analyzed
    /// like one added in a block body: the arrow expression is the member's executable body. An
    /// expression body declares no locals, so the driver is created in the event access itself.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_InExpressionBodiedMethod_ReportsWarning()
    {
        string test = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    // Expression-bodied method: method.Body will be null.
                    public EventObserver<EntryAddedEventArgs> GetObserver() =>
                        {|#0:new BiDiDriver().Log.OnEntryAdded.AddObserver(async (e) => { })|};
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver called on a named non-ObservableEvent type does not fire —
    /// exercises the namedType.Name != "ObservableEvent" path (line 121).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task GetSubscribedEventNames_WithSubscribeCallHavingZeroArgs_DoesNotCrash()
    {
        // SYNTHETIC: keeps a hand-written stub. SubscribeAsync is called with
        // new SubscribeCommandParameters() (no args) to exercise the objectCreation zero-argument
        // branch. The real SubscribeCommandParameters has no parameterless constructor (every overload
        // requires the events), so this cannot be reproduced against the real assembly.
        // Use a stub SessionModule that has a SubscribeCommandParameters with no required args,
        // so we can call new SubscribeCommandParameters() — exercises line 224 false branch.
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class IBiDiModuleHost { }

                public class BiDiDriver : IBiDiModuleHost
                {
                    public BiDiDriver(TimeSpan timeout) { }
                }

                public class SubscribeCommandResult { }

                // Parameterless constructor — allows new SubscribeCommandParameters() with 0 args.
                public class SubscribeCommandParameters { }

                public class SessionModule
                {
                    public Task<SubscribeCommandResult> SubscribeAsync(SubscribeCommandParameters parameters)
                        => Task.FromResult(new SubscribeCommandResult());
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod(SessionModule session)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        // Zero-argument SubscribeCommandParameters — exercises line 224 false branch.
                        await session.SubscribeAsync(new SubscribeCommandParameters());
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState0 = new()
        {
            TestCode = testCode,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState0.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a collection expression with a spread element inside SubscribeAsync
    /// does not crash — exercises element is not ExpressionElementSyntax (line 257 false).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task GetSubscribedEventNames_WithSpreadInCollectionExpression_DoesNotCrash()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        string[] extra = ["network.beforeRequestSent"];
                        // Spread element in collection expression — not ExpressionElementSyntax.
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters([..extra]));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState1 = new()
        {
            TestCode = testCode,
        };

        await testState1.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a property whose ObservableEventName attribute has a different class
    /// name is not matched — exercises attr.AttributeClass?.Name != expected (line 168).
    /// Also exercises the real library path where the attribute IS ObservableEventNameAttribute.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task GetEventNameFromAttribute_WithDifferentAttributeClass_IsNotMatched()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState2 = new()
        {
            TestCode = testCode,
        };

        await testState2.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that SubscribeAsync with a member access whose name is not "EventName" does
    /// not match the EventName property path — exercises line 280 MemberAccess name != "EventName".
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task GetSubscribedEventNames_WithNonEventNamePropertyAccess_IsIgnored()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        // GetType().FullName is a MemberAccess but NOT "EventName".
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { driver.GetType().FullName! }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState3 = new()
        {
            TestCode = testCode,
        };

        await testState3.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver called on a named non-ObservableEvent type does not fire —
    /// exercises the namedType.Name != "ObservableEvent" path (line 121).
    /// </summary>
    [Fact]
    public async Task TryGetEventName_WithNonObservableEventNamedType_ExercisesNameCheckBranch()
    {
        // SYNTHETIC: keeps a hand-written stub. It calls AddObserver on a custom named type that is not
        // ObservableEvent<T>, a name-only lookalike used to hit the analyzer's type-name check. The real
        // module events are all genuine ObservableEvent<T>, so this cannot be reproduced against the
        // real assembly.
        // AddObserver on a custom named type (NOT ObservableEvent) where the type IS
        // INamedTypeSymbol — exercises namedType.Name != "ObservableEvent" true (line 121 branch 1).
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                // Named type that is NOT ObservableEvent<T>.
                public class CustomEventSource
                {
                    public void AddObserver(Func<object, Task> h) { }
                }

                public class LogModule
                {
                    public CustomEventSource OnEntryAdded { get; } = new();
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
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that when AddObserver is called and the property's attribute class name is NOT
    /// ObservableEventNameAttribute the event name is not extracted —
    /// exercises attr.AttributeClass.Name != expected path (BIDI005 line 168 branch 0).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task GetEventNameFromProperty_WithDifferentAttributeClass_ExercisesFalseBranch()
    {
        // SYNTHETIC: keeps a hand-written stub. The module event property is annotated with a
        // differently named attribute (NotObservableEventNameAttribute) to exercise the analyzer's
        // attribute-class-name check. Every real module event uses the real ObservableEventNameAttribute,
        // so a mismatched attribute class cannot be reproduced against the real assembly.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                [System.AttributeUsage(System.AttributeTargets.Property)]
                public class NotObservableEventNameAttribute : System.Attribute
                {
                    public NotObservableEventNameAttribute(string name) { }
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

                public abstract class Module { }

                public class LogModule
                {
                    // Different attribute class — attr.AttributeClass.Name != "ObservableEventNameAttribute".
                    [NotObservableEventNameAttribute("log.entryAdded")]
                    public ObservableEvent<LogEntryAddedEventArgs> OnEntryAdded { get; } = new();
                }

                public class IBiDiModuleHost { }

                public class BiDiDriver : IBiDiModuleHost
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
                    public void TestMethod(BiDiDriver driver)
                    {
                        // AddObserver on ObservableEvent with non-matching attribute class.
                        // BIDI005 cannot extract the event name (no ObservableEventNameAttribute)
                        // so no diagnostic fires — exercises attr.AttributeClass.Name != expected
                        // (line 168 branch 0 = false path taken).
                        using EventObserver<LogEntryAddedEventArgs> obs =
                            driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests with real library to exercise GetSubscribedEventNames object-creation count branch.
    /// </summary>
    [Fact]
    public async Task GetSubscribedEventNames_ExercisesObjectCreationCountGreaterThanZero()
    {
        // Uses real library — SubscribeAsync(new SubscribeCommandParameters("event")) has
        // objectCreation.ArgumentList.Arguments.Count == 1 > 0 (line 224 branch 1 = true).
        // BIDI005 fires because "other.event" is subscribed but "log.entryAdded" is not.
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters("network.beforeRequestSent"));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a collection expression containing a spread element suppresses the diagnostic.
    /// The spread contributes event names that are not written at the call site, so the subscription
    /// set is unknowable even though a sibling element is a plain literal.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task GetSubscribedEventNames_CollectionExpressionWithExpressionAndSpread_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        string[] extra = [];
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters([..extra, "network.beforeRequestSent"]));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that using .EventName in SubscribeAsync suppresses BIDI005 — exercises the
    /// expression is MemberAccess with name "EventName" true path (line 280 branches true).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithEventNameProperty_DoesNotReportDiagnostic()
    {
        // Uses the single-event SubscribeCommandParameters(string) constructor with
        // driver.Log.OnEntryAdded.EventName as the argument — the form recommended by BIDI015
        // and used throughout the documentation. The event name is resolved from the
        // [ObservableEventName] attribute on the property, so the observer is subscribed
        // and no diagnostic is reported.
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddObserver called on a named non-ObservableEvent type does not fire —
    /// exercises the namedType.Name != "ObservableEvent" path (line 121).
    /// </summary>
    [Fact]
    public async Task AddObserver_OnNamedNonObservableEventType_DoesNotReportDiagnostic()
    {
        // SYNTHETIC: keeps a hand-written stub. The module event property is typed as a custom
        // SomeEventSource (with an AddObserver method) rather than ObservableEvent<T>, a name-only
        // lookalike. Real module events are genuine ObservableEvent<T>, so this cannot be reproduced
        // against the real assembly.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class SomeEventSource
                {
                    public void AddObserver(Func<object, Task> handler) { }
                }

                public class LogModule
                {
                    public SomeEventSource OnEntryAdded { get; } = new();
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
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an <c>AddObserver</c> extension method whose receiver type is not an
    /// <see cref="INamedTypeSymbol"/> (an array type) is ignored rather than crashing.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserverExtensionOnArrayReceiver_DoesNotReportDiagnostic()
    {
        string test = """
            using System;

            namespace TestApp
            {
                public static class Extensions
                {
                    // An AddObserver whose receiver is an array type, so the receiver's type
                    // symbol is an IArrayTypeSymbol rather than an INamedTypeSymbol.
                    public static object AddObserver(this int[] source, object handler) => source;
                }

                public class TestClass
                {
                    public void Setup()
                    {
                        int[] values = new int[1];
                        values.AddObserver(new object());
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(test);
    }

    /// <summary>
    /// Tests that an <c>ObservableEventName</c> attribute declared without constructor arguments
    /// yields no resolvable event name, so no subscription diagnostic is produced.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ObservableEventNameAttributeWithoutArguments_DoesNotReportDiagnostic()
    {
        // SYNTHETIC: keeps a hand-written stub. It declares an ObservableEventNameAttribute with a
        // parameterless constructor so no event name can be read from it. The real attribute always
        // requires a string event-name argument, so this cannot be reproduced against the real assembly.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class ObservableEventNameAttribute : Attribute
                {
                    public ObservableEventNameAttribute() { }
                }

                public class WebDriverBiDiEventArgs { }

                public class EntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class EventObserver<T> : IDisposable where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public string EventName { get; } = string.Empty;

                    public EventObserver<T> AddObserver(Func<T, Task> handler) => new EventObserver<T>();
                }

                public class LogModule
                {
                    [ObservableEventName]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new();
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
                    public void Setup()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(e => Task.CompletedTask);
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an <c>ObservableEventName</c> attribute whose single constructor argument is not
    /// a string yields no resolvable event name, so no subscription diagnostic is produced.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ObservableEventNameAttributeWithNonStringArgument_DoesNotReportDiagnostic()
    {
        // SYNTHETIC: keeps a hand-written stub. It declares an ObservableEventNameAttribute whose
        // constructor argument is an int rather than a string, so no event name can be read. The real
        // attribute takes a string, so this cannot be reproduced against the real assembly.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class ObservableEventNameAttribute : Attribute
                {
                    public ObservableEventNameAttribute(int eventId) { }
                }

                public class WebDriverBiDiEventArgs { }

                public class EntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class EventObserver<T> : IDisposable where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public string EventName { get; } = string.Empty;

                    public EventObserver<T> AddObserver(Func<T, Task> handler) => new EventObserver<T>();
                }

                public class LogModule
                {
                    [ObservableEventName(42)]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new();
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
                    public void Setup()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(e => Task.CompletedTask);
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a <c>SubscribeCommandParameters</c> created with no arguments subscribes to
    /// nothing, so an <c>AddObserver</c> call is still reported as missing its subscription.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeParametersWithNoArguments_ReportsWarning()
    {
        // SYNTHETIC: keeps a hand-written stub (SubscribeFakeSource). It constructs
        // new SubscribeCommandParameters() with no arguments so nothing is subscribed. The real
        // SubscribeCommandParameters has no parameterless constructor, so this cannot be reproduced
        // against the real assembly.
        string test = SubscribeFakeSource + """

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task SetupAsync()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters());
                        using EventObserver<EntryAddedEventArgs> observer =
                            {|#0:driver.Log.OnEntryAdded.AddObserver(e => Task.CompletedTask)|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no diagnostic is reported when subscribe-array elements are neither string
    /// constants nor <c>.EventName</c> property accesses. Their names cannot be read at the call
    /// site, so the subscription set is unknowable and reporting would accuse code that may well
    /// subscribe to the observed event — as it does here, where <c>GetName</c> returns exactly the
    /// observed event's name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeArrayWithNonConstantElements_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class NameHolder
                {
                    public string Other { get; } = "other";
                }

                public class TestClass
                {
                    private static string GetName() => "log.entryAdded";

                    public async Task SetupAsync()
                    {
                        BiDiDriver driver = new BiDiDriver();

                        // Neither element is a compile-time constant: one is a plain identifier and
                        // the other is a member access whose name is not "EventName".
                        string dynamicName = GetName();
                        NameHolder holder = new NameHolder();
                        await driver.Session.SubscribeAsync(
                            new SubscribeCommandParameters(new[] { dynamicName, holder.Other }));
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(e => Task.CompletedTask);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// In-source stand-ins for the driver, log module, and session-subscription types, used by the
    /// subscribe-argument tests above.
    /// </summary>
    private const string SubscribeFakeSource = """
        using System;
        using System.Threading.Tasks;

        namespace WebDriverBiDi
        {
            public class ObservableEventNameAttribute : Attribute
            {
                public ObservableEventNameAttribute(string eventName) { }
            }

            public class WebDriverBiDiEventArgs { }

            public class EntryAddedEventArgs : WebDriverBiDiEventArgs { }

            public class EventObserver<T> : IDisposable where T : WebDriverBiDiEventArgs
            {
                public void Dispose() { }
            }

            public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
            {
                public string EventName { get; } = string.Empty;

                public EventObserver<T> AddObserver(Func<T, Task> handler) => new EventObserver<T>();
            }

            public class LogModule
            {
                [ObservableEventName("log.entryAdded")]
                public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new();
            }

            public class SubscribeCommandResult { }

            public class SubscribeCommandParameters : System.Collections.Generic.IEnumerable<string>
            {
                private readonly System.Collections.Generic.List<string> events = new System.Collections.Generic.List<string>();

                public SubscribeCommandParameters() { }

                public SubscribeCommandParameters(string[] events) { }

                public string[] BrowsingContextIds { get; set; } = new string[0];

                public void Add(string eventName) => this.events.Add(eventName);

                public System.Collections.Generic.IEnumerator<string> GetEnumerator() => this.events.GetEnumerator();

                System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => this.GetEnumerator();
            }

            public class SessionModule
            {
                public Task<SubscribeCommandResult> SubscribeAsync(SubscribeCommandParameters parameters) =>
                    Task.FromResult(new SubscribeCommandResult());
            }

            public class BiDiDriver
            {
                public LogModule Log { get; } = new();

                public SessionModule Session { get; } = new();
            }
        }
        """;

    /// <summary>
    /// Tests that an event reached through a driver held in a field (spelled through <c>this</c>, the way
    /// StyleCop's SA1101 requires) is not reported when this method does not subscribe to it. A field
    /// driver is typically subscribed where the fixture sets it up, in another method this one cannot see.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnThisRootedFieldDriver_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver = new BiDiDriver();

                    public void Setup()
                    {
                        // The chain roots at `this`, not at an identifier.
                        using EventObserver<EntryAddedEventArgs> observer =
                            this.driver.Log.OnEntryAdded.AddObserver(e => Task.CompletedTask);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an event access whose member-access chain roots at a namespace is not attributed
    /// to a driver variable. A namespace qualifier has no type at all.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnNamespaceRootedEventAccess_DoesNotReportDiagnostic()
    {
        string test = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public static class EventHolder
                {
                    public static ObservableEvent<EntryAddedEventArgs> Entry => new BiDiDriver().Log.OnEntryAdded;
                }

                public class TestClass
                {
                    public void Setup()
                    {
                        // The chain roots at the `TestApp` namespace, which has no type.
                        using EventObserver<EntryAddedEventArgs> observer =
                            TestApp.EventHolder.Entry.AddObserver(e => Task.CompletedTask);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests an <c>ObservableEvent</c> type that also advertises the module-host interface, so
    /// a bare variable of that type is simultaneously the observable event and its own chain root.
    /// The rule requires the event to be reached through a module property, so nothing is reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnObservableEventThatIsItselfAModuleHost_DoesNotReportDiagnostic()
    {
        // SYNTHETIC: keeps a hand-written stub. It defines an ObservableEvent<T> that also implements
        // IBiDiModuleHost so a bare variable of that type is both the event and its own chain root.
        // The real ObservableEvent<T> does not implement the module-host interface (and its
        // constructor is protected), so this cannot be reproduced against the real assembly.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public interface IBiDiModuleHost { }

                public class WebDriverBiDiEventArgs { }

                public class EntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class EventObserver<T> : IDisposable where T : WebDriverBiDiEventArgs
                {
                    public void Dispose() { }
                }

                public class ObservableEvent<T> : IBiDiModuleHost where T : WebDriverBiDiEventArgs
                {
                    public EventObserver<T> AddObserver(Func<T, Task> handler) => new EventObserver<T>();
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public void Setup()
                    {
                        ObservableEvent<EntryAddedEventArgs> standalone = new ObservableEvent<EntryAddedEventArgs>();
                        using EventObserver<EntryAddedEventArgs> observer =
                            standalone.AddObserver(e => Task.CompletedTask);
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the single-event SubscribeCommandParameters(string) constructor with a string
    /// literal naming the observed event is recognized as a subscription.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithSingleEventStringLiteral_DoesNotReportDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded"));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that the single-event constructor with a different event still reports the
    /// unsubscribed observer.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithSingleEventForOtherEvent_ReportsDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(driver.Network.OnBeforeRequestSent.EventName));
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
    public async Task AddObserver_WithModuleNameSubscription_NoDiagnostic()
    {
        // Subscribing to a bare module name ("log") subscribes to every event in that module, so an
        // observer for "log.entryAdded" is covered and must not be flagged.
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log" }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AddObserver_ForEventNameWithoutModulePrefix_ReportsWarning()
    {
        // SYNTHETIC: keeps a hand-written stub. It defines a module event named "heartbeat" with no
        // module prefix (no '.') to exercise the no-'.' branch of the module-name coverage check. Every
        // real event name is module-qualified, so an unprefixed event name cannot be reproduced against
        // the real assembly.
        // An event name with no module prefix (no '.') cannot be covered by a module-name
        // subscription; without an exact subscription it is still reported. This also exercises the
        // no-'.' branch of the module-name coverage check.
        string test = """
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

                public class SessionModule
                {
                    public Task SubscribeAsync(SubscribeCommandParameters commandParameters) => Task.CompletedTask;
                }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters(string eventName) { }
                }

                public class LogModule
                {
                    [ObservableEventName("heartbeat")]
                    public ObservableEvent<EntryAddedEventArgs> OnHeartbeat { get; } = new ObservableEvent<EntryAddedEventArgs>("heartbeat");
                }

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
                        {|#0:driver.Log.OnHeartbeat.AddObserver(async (e) => { })|};
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters("pulse"));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("heartbeat");

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AddObserver_WithSubscribeParametersHeldInVariable_NoDiagnostic()
    {
        // The subscription parameters are held in a variable, so the set of subscribed
        // event names cannot be determined from the call site; a warning about missing
        // code must prefer a false negative over a false positive, so no diagnostic may
        // be reported.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(e => { });
                        SubscribeCommandParameters subscribeParameters = new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
                        await driver.Session.SubscribeAsync(subscribeParameters);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    [Fact]
    public async Task AddObserver_WithTargetTypedNewSubscribeParameters_NoDiagnostic()
    {
        // A target-typed new(...) argument is inspectable inline, so the subscribed
        // event name resolves and the matching observer produces no diagnostic.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(e => { });
                        await driver.Session.SubscribeAsync(new("log.entryAdded"));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that no warning is reported when the events list passed to SubscribeAsync is held in a
    /// variable. The subscribed set cannot be read from the call site, so it is unknowable and reporting
    /// would accuse code that does subscribe.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithSubscribeFromVariableEventsList_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Collections.Generic;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(List<string> events)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(events));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no warning is reported when the events collection expression contains a spread element.
    /// The spread contributes names that are not written at the call site, so the subscribed set is unknowable.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithSubscribeFromSpreadElement_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Collections.Generic;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(List<string> events)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters([.. events]));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no warning is reported when any element of the events array is not a compile-time
    /// constant. One unreadable element makes the whole subscribed set unknowable, even though the other
    /// elements are literals.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithNonConstantEventNameInArray_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string eventName)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "browsingContext.load", eventName }));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no warning is reported when an object initializer adds to the parameters' Events list.
    /// The constructor arguments alone no longer describe the subscribed set.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithEventsAddedInObjectInitializer_NoDiagnostic()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters("browsingContext.load") { Events = { "log.entryAdded" } });
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }


    /// <summary>
    /// Tests that a non-constant element inside a collection expression makes the subscription set
    /// unknowable, just as one inside an array initializer does.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithNonConstantElementInCollectionExpression_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(string eventName)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(["browsingContext.load", eventName]));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a parameters construction written with an object initializer and no argument list
    /// still names no events, so the observed event is reported as unsubscribed.
    /// </summary>
    /// <remarks>
    /// SYNTHETIC: the real parameters type has no parameterless constructor, so a construction with no
    /// argument list cannot be written against the real assembly.
    /// </remarks>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeParametersWithEmptyObjectInitializer_ReportsWarning()
    {
        string test = SubscribeFakeSource + """

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task SetupAsync()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters { });
                        using EventObserver<EntryAddedEventArgs> observer =
                            {|#0:driver.Log.OnEntryAdded.AddObserver(e => Task.CompletedTask)|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an object initializer which sets a member other than Events leaves the event set
    /// intact, so the construction's arguments still describe it and the diagnostic is still reported.
    /// </summary>
    /// <remarks>
    /// SYNTHETIC: as above, the real parameters type cannot be constructed without events.
    /// </remarks>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeParametersWithNonEventsObjectInitializer_ReportsWarning()
    {
        string test = SubscribeFakeSource + """

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task SetupAsync()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters { BrowsingContextIds = new string[0] });
                        using EventObserver<EntryAddedEventArgs> observer =
                            {|#0:driver.Log.OnEntryAdded.AddObserver(e => Task.CompletedTask)|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }


    /// <summary>
    /// Tests that a collection-initializer element makes the subscription set unknowable. Such an
    /// element adds an event directly, so the constructor arguments no longer describe the set — and
    /// here the added event is the very one being observed, which is what makes reporting wrong.
    /// </summary>
    /// <remarks>
    /// SYNTHETIC: the real parameters type is not collection-initializable.
    /// </remarks>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeParametersWithCollectionInitializer_NoDiagnostic()
    {
        string test = SubscribeFakeSource + """

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task SetupAsync()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters { "log.entryAdded" });
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.Log.OnEntryAdded.AddObserver(e => Task.CompletedTask);
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an event reached through a driver returned by a call (<c>GetDriver().Log.OnEntryAdded</c>) is not
    /// reported when this method does not subscribe to it: the code that creates the driver may subscribe it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnDriverReturnedByMethod_NoDiagnostic()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public void Setup()
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            GetDriver().Log.OnEntryAdded.AddObserver(e => Task.CompletedTask);
                    }

                    private static BiDiDriver GetDriver() => new BiDiDriver(TimeSpan.FromSeconds(30));
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that an event whose module is reached by a call rather than a property (<c>driver.GetModule&lt;LogModule&gt;(...)</c>) is not attributed to the driver.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnModuleReachedByMethodCall_NoDiagnostic()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public void Setup(BiDiDriver driver)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            driver.GetModule<LogModule>("log").OnEntryAdded.AddObserver(e => Task.CompletedTask);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a module property whose receiver is not a driver (<c>holder.Log.OnEntryAdded</c>) is not attributed to a driver.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_OnModulePropertyOfNonDriver_NoDiagnostic()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class Holder
                {
                    public Holder(BiDiDriver driver)
                    {
                        this.Log = new LogModule(driver);
                    }

                    public LogModule Log { get; }
                }

                public class TestClass
                {
                    public void Setup(Holder holder)
                    {
                        using EventObserver<EntryAddedEventArgs> observer =
                            holder.Log.OnEntryAdded.AddObserver(e => Task.CompletedTask);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a driver whose session module is handed to a helper is not judged: the helper may
    /// subscribe through it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SessionModulePassedToHelper_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    private static Task SubscribeToLogsAsync(SessionModule session)
                    {
                        return session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded"));
                    }

                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.StartAsync("ws://localhost:9222");
                        await SubscribeToLogsAsync(driver.Session);
                        driver.Log.OnEntryAdded.AddObserver(e => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a session module read through a null-conditional receiver and handed to a helper is
    /// treated the same way.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SessionModuleReadThroughConditionalAccessPassedToHelper_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    private static Task SubscribeToLogsAsync(SessionModule? session)
                    {
                        return session!.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded"));
                    }

                    public async Task TestMethod()
                    {
                        BiDiDriver? driver = new BiDiDriver();
                        await SubscribeToLogsAsync(driver?.Session);
                        driver.Log.OnEntryAdded.AddObserver(e => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a driver whose session module is held in a local that is then handed to a helper is not
    /// judged.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SessionModuleAliasPassedToHelper_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    private static Task SubscribeToLogsAsync(SessionModule session)
                    {
                        return session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded"));
                    }

                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        SessionModule session = driver.Session;
                        await SubscribeToLogsAsync(session);
                        driver.Log.OnEntryAdded.AddObserver(e => { });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = testCode,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a session module held in a local that is only used in the body itself does not stop the
    /// driver being judged.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SessionModuleAliasKeptInBody_WithoutSubscription_ReportsWarning()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        SessionModule session = driver.Session;
                        await session.StatusAsync();
                        {|#0:driver.Log.OnEntryAdded.AddObserver(e => { })|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that handing a module other than the session module to a helper does not stop the driver
    /// being judged, because no other module can subscribe.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonSessionModulePassedToHelper_WithoutSubscription_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private static void Inspect(LogModule log)
                    {
                    }

                    public void TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        Inspect(driver.Log);
                        {|#0:driver.Log.OnEntryAdded.AddObserver(e => { })|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that handing on a session module read from something other than a driver variable this body declares
    /// leaves the driver it does declare tracked.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OtherSessionReadsPassedToHelpers_WithoutSubscription_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class DriverHolder
                {
                    public BiDiDriver Driver { get; } = new BiDiDriver();
                }

                public class Settings
                {
                    public string Session { get; set; } = string.Empty;
                }

                public class TestClass
                {
                    private static BiDiDriver CreateDriver() => new BiDiDriver();

                    private static void Inspect(SessionModule session)
                    {
                    }

                    private static void Inspect(string session)
                    {
                    }

                    public void TestMethod(DriverHolder holder, Settings settings)
                    {
                        BiDiDriver driver = new BiDiDriver();
                        Inspect(CreateDriver().Session);
                        Inspect(holder.Driver.Session);
                        Inspect(settings.Session);
                        {|#0:driver.Log.OnEntryAdded.AddObserver(e => { })|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AddObserver_WithSubscriptionSentThroughExecuteCommandAsync_NoDiagnostic()
    {
        // ExecuteCommandAsync given SubscribeCommandParameters sends the same session.subscribe command that
        // Session.SubscribeAsync does, so the event is subscribed and nothing is reported.
        string test = """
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
                        await driver.ExecuteCommandAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AddObserver_WithSubscriptionVariableSentThroughExecuteCommandAsync_NoDiagnostic()
    {
        // The parameters are held in a variable, so the subscribed set is unknowable here, exactly as it is
        // for Session.SubscribeAsync given a variable.
        string test = """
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
                        SubscribeCommandParameters subscribe = new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName);
                        await driver.ExecuteCommandAsync(subscribe);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AddObserver_WithOtherCommandSentThroughExecuteCommandAsync_ReportsWarning()
    {
        // ExecuteCommandAsync given any other command is not a subscription, so the observer is still reported.
        string test = """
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
                        await driver.ExecuteCommandAsync(new StatusCommandParameters());
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AddObserver_WithUserSubscribeParametersTypeSentThroughExecuteCommandAsync_ReportsWarning()
    {
        // A user's own type named SubscribeCommandParameters is not the library's, so sending it is not a
        // subscription the rule recognizes.
        string test = """
            using System;
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class SubscribeCommandParameters : CommandParameters<EmptyResult>
                {
                    public override string MethodName => "custom.subscribe";
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        await driver.ExecuteCommandAsync(new SubscribeCommandParameters());
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AddObserver_WithExecuteCommandAsyncOnUnrelatedType_ReportsWarning()
    {
        // A method named ExecuteCommandAsync on a type that is not the driver sends nothing to the remote end.
        string test = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class Sender
                {
                    public Task ExecuteCommandAsync(CommandParameters parameters) => Task.CompletedTask;
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        Sender sender = new Sender();
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        await sender.ExecuteCommandAsync(new SubscribeCommandParameters(driver.Log.OnEntryAdded.EventName));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that every argument that names events is read, whether it is positional, named, single or an array.
    /// </summary>
    /// <param name="arguments">The constructor arguments of the subscription.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("\"network.beforeRequestSent\", \"log.entryAdded\"")]
    [InlineData("\"network.beforeRequestSent\", \"browsingContext.load\", \"log.entryAdded\"")]
    [InlineData("\"network.beforeRequestSent\", new[] { \"log.entryAdded\" }")]
    [InlineData("events: new[] { \"log.entryAdded\" }")]
    [InlineData("additionalEventNames: new[] { \"browsingContext.load\" }, eventName: \"log.entryAdded\"")]
    [InlineData("additionalEventNames: \"log.entryAdded\", eventName: \"browsingContext.load\"")]
    [InlineData("\"network.beforeRequestSent\", moreEvents")]
    public async Task AddObserver_WithEachFormOfEventsArguments_NoDiagnostic(string arguments)
    {
        string test = $$"""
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
                        string[] moreEvents = GetEvents();
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters({{arguments}}));
                    }

                    private static string[] GetEvents() => new[] { "log.entryAdded" };
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the parameters are read from the argument named for them when the call's arguments are reordered.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithParametersPassedByNameAfterTimeout_ReportsWarning()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(timeoutOverride: null, commandParameters: new SubscribeCommandParameters(new[] { "browsingContext.load" }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a subscription whose parameters bind to no constructor is treated as unknowable, not as naming no events.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithSubscriptionThatDoesNotCompile_NoDiagnostic()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters({|CS1503:42|}));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a same-named method called without an argument for its first parameter is not read as a subscription.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WithSubscribeAsyncThatOmitsItsFirstParameter_ReportsWarning()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class Other
                {
                    public Task SubscribeAsync(SubscribeCommandParameters? parameters = null, int retries = 0) => Task.CompletedTask;
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        Other other = new Other();
                        {|#0:driver.Log.OnEntryAdded.AddObserver(async (e) => { })|};
                        await other.SubscribeAsync(retries: 1);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a subscription sent through one driver does not satisfy an observer on another: each driver has its
    /// own session with the remote end.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ObserverOnSecondDriver_SubscriptionOnFirstDriver_ReportsWarning()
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
                        await first.Session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded"));
                        await second.ExecuteCommandAsync(new SubscribeCommandParameters("network.beforeRequestSent"));
                        first.Log.OnEntryAdded.AddObserver(e => { });
                        {|#0:second.Log.OnEntryAdded.AddObserver(e => { })|};
                        second.Network.OnBeforeRequestSent.AddObserver(e => { });
                        {|#1:new BiDiDriver(TimeSpan.FromSeconds(30)).Log.OnEntryAdded.AddObserver(e => { })|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("log.entryAdded"),
            new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(1).WithArguments("log.entryAdded"));
    }

    /// <summary>
    /// Tests that a subscription that cannot be tied to one driver the body creates counts for every driver: one sent
    /// through a session module held in a local, through another name for a driver, through a driver the body did not
    /// create, or through a driver reached from some other object.
    /// </summary>
    /// <param name="subscription">The statements that send the subscription.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("SessionModule session = first.Session; await session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"));")]
    [InlineData("BiDiDriver alias = first; await alias.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"));")]
    [InlineData("await other.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"));")]
    [InlineData("Holder holder = new Holder(); await holder.Driver.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"));")]
    [InlineData("await this.Shared.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"));")]
    [InlineData("BiDiDriver late; late = other; await late.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"));")]
    [InlineData("Find(out BiDiDriver found); await found.Session.SubscribeAsync(new SubscribeCommandParameters(\"log.entryAdded\"));")]
    public async Task ObserverOnSecondDriver_SubscriptionNotTiedToOneCreatedDriver_NoDiagnostic(string subscription)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class Holder
                {
                    public BiDiDriver Driver { get; } = new BiDiDriver(TimeSpan.FromSeconds(30));
                }

                public class TestClass
                {
                    public BiDiDriver Shared { get; } = new BiDiDriver(TimeSpan.FromSeconds(30));

                    public async Task TestMethod(BiDiDriver other)
                    {
                        BiDiDriver first = new BiDiDriver(TimeSpan.FromSeconds(30));
                        BiDiDriver second = new BiDiDriver(TimeSpan.FromSeconds(30));
                        {{subscription}}
                        second.Log.OnEntryAdded.AddObserver(e => { });
                    }

                    private void Find(out BiDiDriver found) => found = this.Shared;
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }


    [Fact]
    public async Task SubscriptionSentThroughConditionalAccess_Counts()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task ThroughSessionLocal()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver.Log.OnEntryAdded.AddObserver(e => { });
                        SessionModule? session = driver.Session;
                        await (session?.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded")) ?? Task.CompletedTask);
                    }

                    public async Task ThroughDriver()
                    {
                        BiDiDriver? driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver?.Log.OnEntryAdded.AddObserver(e => { });
                        await (driver?.Session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded")) ?? Task.CompletedTask);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    [Fact]
    public async Task ObserverAddedThroughConditionalAccess_IsJudgedAgainstItsDriver()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task Unsubscribed(IObserver<EntryAddedEventArgs> observer)
                    {
                        BiDiDriver? driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        driver?{|#0:.Log.OnEntryAdded.AddObserver(e => { })|};
                        driver.Log?{|#1:.OnEntryAdded.AddObserver(e => { })|};
                        driver.Log.OnEntryAdded?{|#2:.AddObserver(e => { })|};
                        driver?.Log.OnEntryAdded?{|#3:.ToObservable().Subscribe(observer)|};
                        driver.Log.OnEntryAdded?{|#4:.AddDataCollector()|};
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters("network.beforeRequestSent"));
                    }

                    public async Task SubscribedOnAnotherDriver(Func<Task>[] steps)
                    {
                        await steps[0]();
                        BiDiDriver? first = new BiDiDriver(TimeSpan.FromSeconds(30));
                        BiDiDriver? second = new BiDiDriver(TimeSpan.FromSeconds(30));
                        second?{|#5:.Log.OnEntryAdded.AddObserver(e => { })|};
                        await (first?.Session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded")) ?? Task.CompletedTask);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("log.entryAdded"),
            new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(1).WithArguments("log.entryAdded"),
            new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(2).WithArguments("log.entryAdded"),
            new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(3).WithArguments("log.entryAdded", "Subscribe"),
            new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(4).WithArguments("log.entryAdded", "AddDataCollector"),
            new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(5).WithArguments("log.entryAdded"));
    }

    [Fact]
    public async Task CallsThatAreNotMadeOnADriversEvent_NoDiagnostic()
    {
        // A module held in a local, an observable that is not the event's adapter, and a call with no name to read.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(IObserver<int> observer, Func<IObservable<int>>[] factories)
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        LogModule log = driver.Log;
                        log.OnEntryAdded.AddObserver(e => { });

                        IObservable<int> ToObservable() => factories[0]();
                        ToObservable().Subscribe(observer);
                        factories[0]().Subscribe(observer);
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters("network.beforeRequestSent"));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a consumer's extension member called on the session module, which may subscribe through it, stops the
    /// driver from being judged, however the module is reached.
    /// </summary>
    /// <param name="subscribe">The statements that call the extension member.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await driver.Session.SubscribeToLogAsync();")]
    [InlineData("await driver.Session!.SubscribeToLogAsync();")]
    [InlineData("await (driver?.Session.SubscribeToLogAsync() ?? Task.CompletedTask);")]
    [InlineData("await (driver.Session?.SubscribeToLogAsync() ?? Task.CompletedTask);")]
    [InlineData("Func<Task> subscribe = driver.Session.SubscribeToLogAsync; await subscribe();")]
    [InlineData("SessionModule session = driver.Session; await session.SubscribeToLogAsync();")]
    [InlineData("SessionModule? session = driver?.Session; await (session?.SubscribeToLogAsync() ?? Task.CompletedTask);")]
    public async Task ExtensionMemberCalledOnSessionModule_NoDiagnostic(string subscribe)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(
            CreateExtensionSource($"driver.Log.OnEntryAdded.AddObserver(e => {{ }}); {subscribe}"));
    }

    /// <summary>
    /// Tests that an extension method called on another driver's session module, on another module, or on no variable
    /// says nothing about the driver, and that the library's own commands do not either.
    /// </summary>
    /// <param name="statements">The statements after the observer.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("BiDiDriver other = new BiDiDriver(); await other.Session.SubscribeToLogAsync();")]
    [InlineData("await Create().Session.SubscribeToLogAsync();")]
    [InlineData("driver.Log.Describe();")]
    [InlineData("await driver.Session.StatusAsync(); SessionModule session = driver.Session; await session.StatusAsync();")]
    public async Task ExtensionMemberCalledElsewhere_ReportsWarning(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(
            CreateExtensionSource($"{{|#0:driver.Log.OnEntryAdded.AddObserver(e => {{ }})|}}; {statements}"),
            new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("log.entryAdded"));
    }

    private static string CreateExtensionSource(string statements)
    {
        return $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public static class ModuleExtensions
                {
                    public static Task SubscribeToLogAsync(this SessionModule session) => session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded"));

                    public static string Describe(this LogModule log) => log.ModuleName;
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        {{statements}}
                    }

                    private static BiDiDriver Create() => new BiDiDriver();
                }
            }
            """;
    }

    /// <summary>
    /// Tests that handing a variable to other code does not hide a mistake made with another variable of the same
    /// name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WhenEarlierVariableOfSameNameIsHandedOn_ReportsWarning()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver other, string url)
                    {
                        {
                            BiDiDriver driver = new();
                            await UseAsync(driver);
                        }

                        {
                            BiDiDriver driver = new();
                            {|#0:driver.Log.OnEntryAdded.AddObserver(args => { })|};
                            await driver.StartAsync(url);
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a subscription sent through a driver does not count for another driver of the same name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddObserver_WhenVariableOfSameNameIsSubscribed_ReportsWarning()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver other, string url)
                    {
                        {
                            BiDiDriver driver = new();
                            await driver.StartAsync(url);
                            await driver.Session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded"));
                        }

                        {
                            BiDiDriver driver = new();
                            {|#0:driver.Log.OnEntryAdded.AddObserver(args => { })|};
                            await driver.StartAsync(url);
                        }
                    }

                    private static Task UseAsync(object value) => Task.CompletedTask;

                    private static void Replace(ref BiDiDriver value) => value = new BiDiDriver();
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a subscription sent with parameters typed as their base class makes the set of subscribed events
    /// unknowable.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("CommandParameters<SubscribeCommandResult> parameters = new SubscribeCommandParameters(\"log.entryAdded\"); await driver.ExecuteCommandAsync(parameters);")]
    [InlineData("CommandParameters parameters = new SubscribeCommandParameters(\"log.entryAdded\"); await driver.ExecuteCommandAsync<SubscribeCommandResult>(parameters);")]
    public async Task EventSubscribedThroughBaseTypedParameters_NoDiagnostic(string statement)
    {
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public async Task TestMethod()
                {
                    BiDiDriver driver = new BiDiDriver();
                    await driver.StartAsync("ws://localhost:9222");
                    driver.Log.OnEntryAdded.AddObserver(e => { });
                    {{statement}}
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that parentheses and null-forgiving operators on the way to an event do not hide a missing subscription.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("{|#0:driver.Log.OnEntryAdded!.AddObserver(e => { })|};")]
    [InlineData("{|#0:(driver.Log!.OnEntryAdded).AddObserver(e => { })|};")]
    [InlineData("{|#0:driver!.Log.OnEntryAdded.AddObserver(e => { })|};")]
    public async Task EventReadThroughWrappers_ReportsWarning(string statement)
    {
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public async Task TestMethod()
                {
                    BiDiDriver driver = new BiDiDriver();
                    await driver.StartAsync("ws://localhost:9222");
                    {{statement}}
                    await driver.Session.SubscribeAsync(new SubscribeCommandParameters("network"));
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a driver variable that may hold a driver created elsewhere, which may be subscribed there, is not
    /// judged.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("driver = Create();")]
    [InlineData("(driver, _) = (Create(), 1);")]
    [InlineData("Replace(ref driver);")]
    [InlineData("Replace(ref driver!);")]
    public async Task DriverVariableGivenAnotherDriver_NoDiagnostic(string statement)
    {
        string testCode = $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public void TestMethod()
                {
                    BiDiDriver driver = new BiDiDriver();
                    {{statement}}
                    driver.Log.OnEntryAdded.AddObserver(e => { });
                }

                private static BiDiDriver Create() => new BiDiDriver();

                private static void Replace(ref BiDiDriver driver) => driver = Create();
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a driver is not judged when its own type, or a module it is given to, may subscribe.
    /// </summary>
    /// <param name="statements">The statements that create the driver and observe the event.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("StartingDriver driver = new(); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("BiDiDriver driver = new LaterDriver(); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("new LaterDriver().Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("SubscribingDriver driver = new(); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("GenericSubscribingDriver driver = new(); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("ModuleDriver driver = new(); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("BiDiDriver driver = new(); driver.RegisterModule(new SubscribingModule(driver)); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("BiDiDriver driver = new(); SubscribingModule module = new(driver!); driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("BiDiDriver driver = new(); driver.Log.OnEntryAdded.AddObserver(e => { }); CommandParameters parameters = new SubscribeCommandParameters(\"log.entryAdded\"); await driver.ExecuteCommandAsync<CommandResult>(parameters);")]
    public async Task DriverThatMayBeSubscribedByItsTypeOrModule_NoDiagnostic(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(CreateOwnTypesSource(statements));
    }

    /// <summary>
    /// Tests that a driver of a type of the consumer's own, or one given to a module, is judged when neither can be
    /// seen to subscribe.
    /// </summary>
    /// <param name="statements">The statements that create the driver and observe the event.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("QuietDriver driver = new(); {|#0:driver.Log.OnEntryAdded.AddObserver(e => { })|};")]
    [InlineData("BiDiDriver driver = new(); driver.RegisterModule(new QuietModule(driver)); {|#0:driver.Log.OnEntryAdded.AddObserver(e => { })|};")]
    [InlineData("BiDiDriver driver = new(); {|#0:driver.Log.OnEntryAdded.AddObserver(e => { })|}; CommandParameters<StatusCommandResult> parameters = new StatusCommandParameters(); await driver.ExecuteCommandAsync(parameters);")]
    [InlineData("BiDiDriver driver = new(); {|#0:driver.Log.OnEntryAdded.AddObserver(e => { })|}; await driver.ExecuteCommandAsync<StatusCommandResult>(null!);")]
    public async Task DriverWhoseTypeAndModuleDoNotSubscribe_ReportsWarning(string statements)
    {
        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(CreateOwnTypesSource(statements), expected);
    }

    /// <summary>
    /// Tests that a driver is not judged when it is given to a module whose source cannot be read.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DriverGivenToModuleFromAnotherAssembly_NoDiagnostic()
    {
        const string moduleSource = """
            using WebDriverBiDi;

            public class CompiledModule : Module
            {
                public CompiledModule(IBiDiModuleHost driver) : base(driver) { }

                public override string ModuleName => "compiled";
            }
            """;

        ImmutableArray<MetadataReference> references = await ReferenceAssemblies.Net.Net100.ResolveAsync(LanguageNames.CSharp, TestContext.Current.CancellationToken);
        CSharpCompilation compilation = CSharpCompilation.Create(
            "CompiledModules",
            [CSharpSyntaxTree.ParseText(moduleSource, cancellationToken: TestContext.Current.CancellationToken)],
            references.Add(MetadataReference.CreateFromFile(AnalyzerTestHelpers.GetWebDriverBiDiAssemblyPath())),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using MemoryStream stream = new();
        Assert.True(compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken).Success);
        stream.Position = 0;

        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            TestCode = CreateOwnTypesSource("BiDiDriver driver = new(); driver.RegisterModule(new CompiledModule(driver)); driver.Log.OnEntryAdded.AddObserver(e => { });"),
        };
        testState.TestState.AdditionalReferences.Add(MetadataReference.CreateFromStream(stream));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a driver type that implements the library's interface rather than deriving from its driver is judged
    /// by its own source, and not at all when a base type of it cannot be found.
    /// </summary>
    /// <param name="baseTypes">The base types of the driver type.</param>
    /// <param name="isJudged">A value indicating whether the driver is judged.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("IBiDiModuleHost", true)]
    [InlineData("MissingType, IBiDiModuleHost", false)]
    public async Task DriverTypeImplementingTheInterface_IsJudgedByItsSource(string baseTypes, bool isJudged)
    {
        // The interface's members are left out, which changes nothing the rule reads.
        RealAssemblyAnalyzerTest<BiDiDriver005_MissingEventSubscriptionAnalyzer> testState = new()
        {
            CompilerDiagnostics = CompilerDiagnostics.None,
            TestCode = $$"""
                using WebDriverBiDi;
                using WebDriverBiDi.Log;

                public class HostDriver : {{baseTypes}}
                {
                    public LogModule Log => new(this);
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        HostDriver driver = new();
                        {|#0:driver.Log.OnEntryAdded.AddObserver(e => { })|};
                    }
                }
                """,
        };
        if (isJudged)
        {
            testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
                .WithLocation(0)
                .WithArguments("log.entryAdded"));
        }

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    private static string CreateOwnTypesSource(string statements)
    {
        return $$"""
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public async Task TestMethod()
                {
                    {{statements}}
                    await Task.Yield();
                }
            }

            public class StartingDriver : BiDiDriver
            {
                public override async Task StartAsync(string connectionString, CancellationToken cancellationToken = default)
                {
                    await base.StartAsync(connectionString, cancellationToken);
                    await Preparation.PrepareAsync(this);
                }
            }

            public class LaterDriver : StartingDriver
            {
            }

            public class SubscribingDriver : BiDiDriver
            {
                public Task ObserveLogAsync() => this.Session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded"));
            }

            public class GenericSubscribingDriver : BiDiDriver
            {
                public Task ObserveLogAsync() => Preparation.SubscribeToAsync<string>(this);
            }

            public class ModuleDriver : BiDiDriver
            {
                public ModuleDriver()
                {
                    this.Custom = new SubscribingModule(this);
                }

                public SubscribingModule Custom { get; }
            }

            public class QuietDriver : BiDiDriver
            {
                public QuietDriver()
                {
                    this.Custom = new QuietModule(this);
                }

                public string Name { get; } = "quiet";

                public int[] Numbers { get; } = [];

                public QuietModule Custom { get; }
            }

            public class SubscribingModule : Module
            {
                public SubscribingModule(IBiDiModuleHost driver) : base(driver) { }

                public override string ModuleName => "subscribing";

                public Task EnableAsync() => this.Driver.ExecuteCommandAsync(new SubscribeCommandParameters("log.entryAdded"));
            }

            public class QuietModule : Module
            {
                public QuietModule(IBiDiModuleHost driver) : base(driver) { }

                public override string ModuleName => "quiet";
            }

            public static class Preparation
            {
                public static Task SubscribeToAsync<T>(BiDiDriver driver) => PrepareAsync(driver);

                public static Task PrepareAsync(BiDiDriver driver) => driver.Session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded"));
            }
            """;
    }

    /// <summary>
    /// Tests that a driver is not judged when a subscription names its events in a type of the consumer's own, or when
    /// what can subscribe is handed on in a form other than the driver's session property.
    /// </summary>
    /// <param name="statements">The statements that may subscribe.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await driver.Session.SubscribeAsync(new LogSubscription());")]
    [InlineData("await driver.Session.SubscribeAsync(new LogSubscription(\"custom\"));")]
    [InlineData("await driver.ExecuteCommandAsync<CommandResult>(new LogSubscription());")]
    [InlineData("await Preparation.SubscribeWithAsync<LogSubscription>(driver.Session);")]
    [InlineData("Preparation.Use(driver.GetModule<SessionModule>(\"session\"));")]
    [InlineData("Preparation.Use(driver?.GetModule<SessionModule>(\"session\"));")]
    [InlineData("SessionModule session = driver.GetModule<SessionModule>(\"session\"); Preparation.Use(session);")]
    [InlineData("Preparation.Use(driver.Session.SubscribeAsync);")]
    [InlineData("Preparation.Use((driver.Session.SubscribeAsync));")]
    [InlineData("Func<CommandParameters, TimeSpan?, CancellationToken, Task<SubscribeCommandResult>> execute = driver.ExecuteCommandAsync<SubscribeCommandResult>;")]
    [InlineData("SessionModule session = driver.Session; Preparation.Use(session.SubscribeAsync);")]
    [InlineData("Func<SubscribeCommandParameters, TimeSpan?, CancellationToken, Task<SubscribeCommandResult>> subscribe = driver.Session.SubscribeAsync;")]
    public async Task SubscriptionInAnotherForm_NoDiagnostic(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(CreateOtherFormsSource(statements, "driver.Log.OnEntryAdded.AddObserver(e => { })"));
    }

    /// <summary>
    /// Tests that handing on something that cannot subscribe for the driver leaves it judged.
    /// </summary>
    /// <param name="statements">The statements that do not subscribe.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Preparation.Use(driver.GetModule<LogModule>(\"log\"));")]
    [InlineData("await driver.GetModule<SessionModule>(\"session\").StatusAsync(new StatusCommandParameters());")]
    [InlineData("await (driver?.GetModule<SessionModule>(\"session\")).StatusAsync(new StatusCommandParameters());")]
    [InlineData("await ((driver.ExecuteCommandAsync<StatusCommandResult>))(new StatusCommandParameters(), null, default);")]
    [InlineData("Preparation.Use(new BiDiDriver().Session.SubscribeAsync);")]
    [InlineData("Preparation.Use(driver.Session.UnsubscribeAsync);")]
    public async Task OtherMemberInTheSameForm_ReportsWarning(string statements)
    {
        DiagnosticResult expected = new DiagnosticResult(BiDiDriver005_MissingEventSubscriptionAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("log.entryAdded");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(CreateOtherFormsSource(statements, "{|#0:driver.Log.OnEntryAdded.AddObserver(e => { })|}"), expected);
    }

    /// <summary>
    /// Tests that a subscription whose parameters are of a type the caller chooses is not read.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ParametersOfATypeParameter_NoDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public async Task TestMethod<TParameters>()
                    where TParameters : SubscribeCommandParameters, new()
                {
                    BiDiDriver driver = new();
                    driver.Log.OnEntryAdded.AddObserver(e => { });
                    await driver.Session.SubscribeAsync(new TParameters());
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver005_MissingEventSubscriptionAnalyzer>(testCode);
    }

    private static string CreateOtherFormsSource(string statements, string observation)
    {
        return $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public async Task TestMethod()
                {
                    BiDiDriver driver = new();
                    {{observation}};
                    {{statements}}
                    await Task.Yield();
                }
            }

            public class LogSubscription : SubscribeCommandParameters
            {
                public LogSubscription()
                    : base("log.entryAdded")
                {
                }

                public LogSubscription(string name)
                    : base("log.entryAdded")
                {
                }
            }

            public static class Preparation
            {
                public static void Use(object? value)
                {
                }

                public static Task SubscribeWithAsync<T>(SessionModule session)
                    where T : SubscribeCommandParameters, new() => session.SubscribeAsync(new T());
            }
            """;
    }
}
