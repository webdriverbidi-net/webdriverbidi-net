// <copyright file="BiDiDriver015AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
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
/// Tests for the BiDiDriver015 analyzer that detects string literals instead of ObservableEvent.EventName.
/// </summary>
public class BiDiDriver015AnalyzerTests
{
    /// <summary>
    /// Tests that string literal in SubscribeAsync reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StringLiteral_InSubscribeAsync_ReportsWarning()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { {|#0:"log.entryAdded"|} }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that using EventName property does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventNameProperty_InSubscribeAsync_NoDiagnostic()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { driver.Log.OnEntryAdded.EventName }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that multiple string literals are all detected.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MultipleStringLiterals_InSubscribeAsync_ReportsMultipleWarnings()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { {|#0:"log.entryAdded"|}, {|#1:"network.beforeRequestSent"|} }));
                    }
                }
            }
            """;

        DiagnosticResult expected1 = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        DiagnosticResult expected2 = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(1)
            .WithArguments("driver.Network.OnBeforeRequestSent.EventName", "network.beforeRequestSent");

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected1);
        testState.ExpectedDiagnostics.Add(expected2);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that string literal for unknown event does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StringLiteral_ForUnknownEvent_NoDiagnostic()
    {
        string test = """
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
                        // Subscribing to an event that doesn't have a corresponding ObservableEvent
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "unknown.event" }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that mixed usage (EventName and string literals) works correctly.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task MixedUsage_EventNameAndStringLiteral_ReportsOnlyStringLiteral()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { driver.Log.OnEntryAdded.EventName, {|#0:"network.beforeRequestSent"|} }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Network.OnBeforeRequestSent.EventName", "network.beforeRequestSent");

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a driver received as a parameter is reported. Searching the body for a local
    /// declaration missed this shape entirely — the common one in helper methods and documentation
    /// samples — so the rule was silent exactly where a literal is most likely to be written.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DriverAsParameter_ReportsWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        // Driver is a parameter, not a local variable
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { {|#0:"log.entryAdded"|} }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a string literal in a C# 12 collection expression in SubscribeAsync reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StringLiteral_InCollectionExpression_ReportsWarning()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters([{|#0:"log.entryAdded"|}]));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that using EventName property in a C# 12 collection expression does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventNameProperty_InCollectionExpression_NoDiagnostic()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters([driver.Log.OnEntryAdded.EventName]));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that BIDI015 fires correctly when WebDriverBiDi types are metadata-backed
    /// (i.e., referenced as a compiled assembly rather than defined in source).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StringLiteral_InSubscribeAsync_MetadataBacked_ReportsWarning()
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
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new WebDriverBiDi.SubscribeCommandParameters(new[] { {|#0:"log.entryAdded"|} }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.TestState.AdditionalReferences.Add(await CreateFakeLibMetadataReference());
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that BIDI015 does not fire when EventName property is used, with metadata-backed types.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventNameProperty_InSubscribeAsync_MetadataBacked_NoDiagnostic()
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
                        driver.Log.OnEntryAdded.AddObserver(async (e) => { });
                        await driver.Session.SubscribeAsync(new WebDriverBiDi.SubscribeCommandParameters(new[] { driver.Log.OnEntryAdded.EventName }));
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.TestState.AdditionalReferences.Add(await CreateFakeLibMetadataReference());

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that explicit array creation syntax (new string[] { }) reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StringLiteral_InExplicitArrayCreation_ReportsWarning()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new string[] { {|#0:"log.entryAdded"|} }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that SubscribeAsync with no arguments does not crash the analyzer.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithNoArguments_NoDiagnostic()
    {
        // Kept synthetic: the real SessionModule.SubscribeAsync always requires a
        // SubscribeCommandParameters argument, so a zero-argument SubscribeAsync call — the only way
        // to exercise the analyzer's ArgumentList.Arguments.Count == 0 guard — cannot be written
        // against the real API.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public SessionModule Session { get; } = new SessionModule();
                }

                public class SessionModule
                {
                    public Task<SubscribeCommandResult> SubscribeAsync() => Task.FromResult(new SubscribeCommandResult());
                }

                public class SubscribeCommandResult { }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.Session.SubscribeAsync();
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that SubscribeAsync with a local built from an object creation is followed back to that creation.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithVariableArgument_ReportsWarning()
    {
        string test = """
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
                        var parameters = new SubscribeCommandParameters(new[] { {|#0:"log.entryAdded"|} });
                        await driver.Session.SubscribeAsync(parameters);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that SubscribeCommandParameters with no arguments does not crash the analyzer.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeCommandParameters_WithNoArguments_NoDiagnostic()
    {
        // Kept synthetic: the real SubscribeCommandParameters has no parameterless constructor, so a
        // zero-argument object creation — the only way to exercise the analyzer's
        // objectCreation.ArgumentList.Arguments.Count == 0 guard — cannot be written against the real API.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public SessionModule Session { get; } = new SessionModule();
                }

                public class SessionModule
                {
                    public Task<SubscribeCommandResult> SubscribeAsync(SubscribeCommandParameters parameters) => Task.FromResult(new SubscribeCommandResult());
                }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters() { }
                }

                public class SubscribeCommandResult { }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters());
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that non-method invocations are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonMethodInvocation_NoDiagnostic()
    {
        // Kept synthetic: the real SessionModule.SubscribeAsync is a method. Modeling SubscribeAsync
        // as an invocable delegate-typed property (so GetSymbolInfo yields no IMethodSymbol) is the
        // point of this test and cannot be reproduced against the real API.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public SessionModule Session { get; } = new SessionModule();
                }

                public class SessionModule
                {
                    public Func<Task<SubscribeCommandResult>> SubscribeAsync { get; set; } = null!;
                }

                public class SubscribeCommandResult { }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.Session.SubscribeAsync();
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that expression-bodied methods are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ExpressionBodiedMethod_ReportsWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public Task TestMethod(BiDiDriver driver) => driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { {|#0:"log.entryAdded"|} }));
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that non-literal expressions in event arrays are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonLiteralExpressionInArray_NoDiagnostic()
    {
        string test = """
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
                        string eventName = "log.entryAdded";
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { eventName }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that numeric literals in event arrays are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NumericLiteralInArray_NoDiagnostic()
    {
        // Kept synthetic: the real SubscribeCommandParameters constructors accept only string / IList<string>,
        // so passing an object[] containing a numeric literal — needed to exercise the analyzer skipping a
        // non-string literal in the events array — cannot be written against the real API.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public interface IBiDiDriver { }

                public class BiDiDriver : IBiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public SessionModule Session { get; } = new SessionModule();
                }

                public class SessionModule
                {
                    public Task<SubscribeCommandResult> SubscribeAsync(SubscribeCommandParameters parameters) => Task.FromResult(new SubscribeCommandResult());
                }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters(object[] events) { }
                }

                public class SubscribeCommandResult { }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new object[] { 42 }));
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a driver declared without an initializer and assigned afterwards is still resolved.
    /// The driver now comes from the SubscribeAsync receiver's type, so how it was declared no longer
    /// decides whether the rule fires.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DriverVariableWithoutInitializer_ReportsWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver;
                        driver = new BiDiDriver();
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { {|#0:"log.entryAdded"|} }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that non-driver types are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonDriverType_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(SessionModule session)
                    {
                        var driver = "not a driver";
                        await session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that invocations without member access (e.g., local function calls) are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task LocalFunctionInvocation_NoDiagnostic()
    {
        // A non-matching event name keeps this a no-diagnostic test against the real driver (whose Log
        // module would otherwise match "log.entryAdded"); the point is that the local-function call
        // DoSomething() — an invocation without member access — is skipped by the analyzer.
        string test = """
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
                        Task DoSomething() => Task.CompletedTask;
                        await DoSomething();
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "unknown.event" }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that invocations where method symbol cannot be determined are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InvocationWithUnresolvedMethod_NoDiagnostic()
    {
        string test = """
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
                        dynamic dynamicObj = driver.Session;
                        await dynamicObj.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that const string expressions (non-literal) in arrays are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ConstStringExpression_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    private const string EventName = "log.entryAdded";

                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { EventName }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that interpolated strings in arrays are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InterpolatedStringInArray_NoDiagnostic()
    {
        string test = """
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
                        string module = "log";
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { $"{module}.entryAdded" }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a string literal passed to <c>SubscribeAsync</c> on a user type coincidentally named
    /// <c>SessionModule</c> in a namespace other than <c>WebDriverBiDi</c> is not flagged, because that
    /// type is not the library's session module.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StringLiteral_InSubscribeAsyncOnSameNamedSessionModuleInOtherNamespace_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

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
                        SessionModule fakeSession = new SessionModule();
                        await fakeSession.SubscribeAsync("log.entryAdded");
                        NotASession other = new NotASession();
                        await other.SubscribeAsync("log.entryAdded");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Compiles a fake WebDriverBiDi-shaped library in memory so that its types appear as
    /// metadata-backed symbols in analyzer tests, matching the real-world package-consumer scenario.
    /// </summary>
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
    /// Tests that a string literal in SubscribeAsync when the matching module's ObservableEvent
    /// property has no ObservableEventNameAttribute does not produce a diagnostic — exercises
    /// GetEventNameFromObservableEventAttribute returning null (line 260).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithVariableEventList_DoesNotReportDiagnostic()
    {
        // The events argument is a plain identifier, not any of the three array/collection
        // expression types — exercises the else-if chain exhaustion (line 145 false).
        string test = """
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
                        // The events array is a variable — neither ImplicitArray, Array, nor CollectionExpression.
                        string[] events = new[] { "log.entryAdded" };
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(events));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a collection expression with a spread element does not crash and does
    /// not report — exercises element is not ExpressionElementSyntax (line 150 false).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithSpreadElementInCollectionExpression_DoesNotReportDiagnostic()
    {
        string test = """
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
                        string[] extra = ["network.beforeRequestSent"];
                        // Spread element in collection expression — SpreadElementSyntax, not ExpressionElementSyntax.
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters([..extra, ..extra]));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Tests that a SubscribeAsync call with a string literal where the driver has
    /// a module member that is a method (not a property) does not report — exercises the
    /// member is not IPropertySymbol branch (line 222 false).</summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithDriverHavingMethodMember_DoesNotReportDiagnostic()
    {
        // Kept synthetic: this test needs a driver that exposes a non-property (method) member AND no
        // module whose event matches the subscribed name, so the member-is-not-IPropertySymbol branch
        // is exercised while no diagnostic is produced. The real BiDiDriver always exposes the Log
        // module (matching "log.entryAdded"), so that exact shape cannot be reproduced.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class IBiDiModuleHost { }

                public class BiDiDriver : IBiDiModuleHost
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    // A method member (not a property) on the driver — exercises line 222 false.
                    public void DoSomething() { }
                }

                public class SubscribeCommandResult { }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters(string[] events) { }
                }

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
                        await session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests the same shape reached through the analyzer's other entry point: a driver declared without
    /// an initializer is resolved from the call's receiver rather than from its declaration.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithUninitializedDriverVariable_ReportsWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        // Variable declared without initializer — Initializer?.Value is null.
                        BiDiDriver driver;
                        driver = new BiDiDriver();
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { {|#0:"log.entryAdded"|} }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Tests that a module property whose type is NOT ObservableEvent is not
    /// matched — exercises IsObservableEventType returning false (line 299 false).</summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithNonObservableEventModuleProperty_DoesNotReportDiagnostic()
    {
        // Kept synthetic: exercising IsObservableEventType returning false requires a module property
        // whose type is not ObservableEvent<T>. Every event-shaped property on the real modules is an
        // ObservableEvent<T>, so this shape cannot be reproduced against the real API.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class IBiDiModuleHost { }

                public class NotObservableEvent { }

                public class LogModule
                {
                    // Property type is NOT ObservableEvent<T> — exercises line 299 false.
                    public NotObservableEvent OnEntryAdded { get; } = new();
                }

                public class BiDiDriver : IBiDiModuleHost
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new();
                }

                public class SubscribeCommandResult { }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters(string[] events) { }
                }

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
                        await session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that when a module property has an attribute whose class name is NOT
    /// ObservableEventNameAttribute the event name is not extracted — exercises
    /// attr.AttributeClass?.Name != expected branch (line 252 false).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithWrongAttributeClass_DoesNotReportDiagnostic()
    {
        // Kept synthetic: this needs an ObservableEvent property annotated with an attribute whose class
        // name is not ObservableEventNameAttribute. The real event properties always carry
        // [ObservableEventName], so that mismatched-attribute shape cannot be reproduced.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                [System.AttributeUsage(System.AttributeTargets.Property)]
                public class SomeDifferentAttribute : System.Attribute
                {
                    public SomeDifferentAttribute(string name) { }
                }

                public class WebDriverBiDiEventArgs { }
                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs { }

                public class LogModule
                {
                    // Uses a DIFFERENT attribute — not ObservableEventNameAttribute.
                    [SomeDifferentAttribute("log.entryAdded")]
                    public ObservableEvent<LogEntryAddedEventArgs> OnEntryAdded { get; } = new();
                }

                public class IBiDiModuleHost { }

                public class BiDiDriver : IBiDiModuleHost
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new();
                }

                public class SubscribeCommandResult { }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters(string[] events) { }
                }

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
                        await session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that when a string literal is used in SubscribeAsync with no matching
    /// observable event property, the EventName property access path is also exercised —
    /// exercises the expression.Name != "EventName" path (line 280 false).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithNonEventNamePropertyAccess_DoesNotReportDiagnostic()
    {
        // Kept synthetic: this needs an ObservableEvent<T> that exposes a non-"EventName" property
        // (OtherName) so the expression.Name != "EventName" branch is exercised. The real
        // ObservableEvent<T> has no such extra property, so this shape cannot be reproduced.
        string test = """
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
                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public string EventName => "log.entryAdded";
                    public string OtherName => "something.else";
                }

                public class LogModule
                {
                    [ObservableEventName("log.entryAdded")]
                    public ObservableEvent<LogEntryAddedEventArgs> OnEntryAdded { get; } = new();
                }

                public class IBiDiModuleHost { }

                public class BiDiDriver : IBiDiModuleHost
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new();
                }

                public class SubscribeCommandResult { }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters(string[] events) { }
                }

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
                    public async Task TestMethod(BiDiDriver driver, SessionModule session)
                    {
                        // .OtherName is a MemberAccess but NOT "EventName" — exercises line 280 false.
                        await session.SubscribeAsync(new SubscribeCommandParameters(new[] { driver.Log.OnEntryAdded.OtherName }));
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that SubscribeAsync with event property that lacks ObservableEventNameAttribute.
    /// </summary>
    [Fact]
    public async Task StringLiteral_InSubscribeAsync_WithRealLibrary_ExercisesModuleTypeAndObservableEventBranches()
    {
        // Uses real library — BiDiDriver has module-typed properties (line 222 branch 1 = true)
        // and those modules have ObservableEvent<T> properties (line 299 branch 1 = true).
        // The string literal does NOT match any event name → BIDI015 does not report.
        string test = """
            using WebDriverBiDi;
            using WebDriverBiDi.Session;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.Session.SubscribeAsync(
                            new SubscribeCommandParameters("no.such.event"));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a string literal in SubscribeAsync where the matching event property has
    /// an attribute whose class name is NOT ObservableEventNameAttribute does not suggest
    /// an event path — exercises attr.AttributeClass.Name != expected (line 252 false).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StringLiteral_InSubscribeAsync_WhenAttributeClassNameMismatch_DoesNotSuggestEventPath()
    {
        // Kept synthetic: reproducing an event property annotated with a non-ObservableEventName
        // attribute is impossible against the real API, where every event property carries
        // [ObservableEventName].
        // Module has an ObservableEvent property with a DIFFERENT attribute class —
        // attr.AttributeClass?.Name != "ObservableEventNameAttribute" (line 252 branch 0).
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                [System.AttributeUsage(System.AttributeTargets.Property)]
                public class SomeDifferentAttribute : System.Attribute
                {
                    public SomeDifferentAttribute(string name) { }
                }

                public class WebDriverBiDiEventArgs { }
                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }
                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs { }

                public class LogModule
                {
                    [SomeDifferentAttribute("log.entryAdded")]
                    public ObservableEvent<LogEntryAddedEventArgs> OnEntryAdded { get; } = new();
                }

                public class IBiDiModuleHost { }

                public class BiDiDriver : IBiDiModuleHost
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new();
                }

                public class SubscribeCommandResult { }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters(string[] events) { }
                }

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
                        await session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that SubscribeAsync with event property that lacks ObservableEventNameAttribute.
    /// </summary>
    [Fact]
    public async Task SubscribeAsync_WhenEventPropertyLacksAttribute_DoesNotReportDiagnostic()
    {
        // Kept synthetic: this needs an ObservableEvent property with no [ObservableEventName] attribute
        // so GetEventNameFromObservableEvent returns null. Every real event property is attributed, so
        // this shape cannot be reproduced against the real API.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class WebDriverBiDiEventArgs { }
                public class LogEntryAddedEventArgs : WebDriverBiDiEventArgs { }

                // Property has no [ObservableEventNameAttribute] — GetEventNameFromObservableEventAttribute
                // walks all attributes, finds none, and returns null (line 260).
                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public string EventName => string.Empty;
                }

                public class LogModule
                {
                    public ObservableEvent<LogEntryAddedEventArgs> OnEntryAdded { get; } = new();
                }

                public class SubscribeCommandResult { }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters(string[] events) { }
                }

                public class SessionModule
                {
                    public Task<SubscribeCommandResult> SubscribeAsync(SubscribeCommandParameters parameters)
                        => Task.FromResult(new SubscribeCommandResult());
                }

                public class BiDiDriver
                {
                    public BiDiDriver(TimeSpan timeout) { }
                    public LogModule Log { get; } = new();
                    public SessionModule Session { get; } = new();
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a non-constant string argument to SubscribeAsync does not produce
    /// a diagnostic — exercises the constantValue guard (line 172).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_WithNonConstantString_DoesNotReportDiagnostic()
    {
        string test = """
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
                        string eventName = GetEventName();
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { eventName }));
                    }

                    private static string GetEventName() => "log.entryAdded";
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a string literal in SubscribeAsync inside an expression-bodied method
    /// does not produce a diagnostic — exercises FindObservableEventPath returning null
    /// when method.Body is null (line 204), and FindDriverVariable returning null (line 280).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_InExpressionBodiedMethod_ReportsWarning()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    // Expression-bodied: method.Body is null, so the body is the arrow expression.
                    public Task TestMethod(BiDiDriver driver) =>
                        driver.Session.SubscribeAsync(new SubscribeCommandParameters([{|#0:"log.entryAdded"|}]));
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that non-module driver properties and non-observable-event module properties are
    /// skipped while searching for the ObservableEvent that matches a subscribed event name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonModuleAndNonObservableEventMembers_AreSkipped()
    {
        // Kept synthetic: the member-skipping branches this covers depend on a specific declaration
        // order — a non-module driver property and a non-ObservableEvent module property declared
        // before the matching event — which the real BiDiDriver's fixed member layout cannot guarantee.
        string test = """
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

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public string EventName { get; } = string.Empty;
                }

                public class LogModule
                {
                    // Declared first so the array-typed (non-INamedTypeSymbol) member is visited
                    // before the ObservableEvent that ends the search.
                    public string[] KnownEventNames { get; } = new string[0];

                    [ObservableEventName("log.entryAdded")]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new();
                }

                public class SubscribeCommandResult { }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters(string[] events) { }
                }

                public class SessionModule
                {
                    public Task<SubscribeCommandResult> SubscribeAsync(SubscribeCommandParameters parameters) =>
                        Task.FromResult(new SubscribeCommandResult());
                }

                public class BiDiDriver
                {
                    // Declared first so a non-module property, and an array-typed one (not a named
                    // type at all), are visited before the modules.
                    public string SessionId { get; } = string.Empty;

                    public string[] Tags { get; } = new string[0];

                    public LogModule Log { get; } = new();

                    public SessionModule Session { get; } = new();
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task SetupAsync()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.Session.SubscribeAsync(
                            new SubscribeCommandParameters(new[] { {|#0:"log.entryAdded"|} }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an <c>ObservableEventName</c> attribute declared without constructor arguments
    /// yields no event name, so no replacement is suggested for the string literal.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ObservableEventNameAttributeWithoutArguments_DoesNotReportDiagnostic()
    {
        // Kept synthetic: this needs an [ObservableEventName] with no constructor arguments so the
        // event name cannot be extracted. The real attribute is always applied with an event-name
        // argument, so this shape cannot be reproduced against the real API.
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

                public class ObservableEvent<T> where T : WebDriverBiDiEventArgs
                {
                    public string EventName { get; } = string.Empty;
                }

                public class LogModule
                {
                    [ObservableEventName]
                    public ObservableEvent<EntryAddedEventArgs> OnEntryAdded { get; } = new();
                }

                public class SubscribeCommandResult { }

                public class SubscribeCommandParameters
                {
                    public SubscribeCommandParameters(string[] events) { }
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

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task SetupAsync()
                    {
                        BiDiDriver driver = new BiDiDriver();
                        await driver.Session.SubscribeAsync(
                            new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that locals whose initializer has an array type, or no type at all, are skipped while
    /// looking for the driver variable. An array type is not an <c>INamedTypeSymbol</c>, so the
    /// driver-interface scan has nothing to walk, and the <c>null</c> literal has no type
    /// for the scan to start from.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task LocalsWithArrayOrUntypedInitializers_AreSkipped()
    {
        string test = """
            using System;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        // Array type: not an INamedTypeSymbol, so the interface scan is skipped.
                        string[] names = new string[0];

                        // Null literal: the initializer expression has no type at all.
                        object untyped = null;

                        Console.WriteLine(names.Length);
                        Console.WriteLine(untyped);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer>(test);
    }

    /// <summary>
    /// Tests that a string literal passed to the single-event SubscribeCommandParameters(string)
    /// constructor reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StringLiteral_InSingleEventConstructor_ReportsWarning()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters({|#0:"log.entryAdded"|}));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a string literal inside a target-typed <c>new(...)</c> is reported. Recognizing only
    /// <c>ObjectCreationExpressionSyntax</c> would skip the parameters object entirely and lose the
    /// diagnostic, even though BIDI005 already reads the same argument through
    /// <c>BaseObjectCreationExpressionSyntax</c>.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StringLiteral_InTargetTypedSubscribeParameters_ReportsWarning()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new(new[] { {|#0:"log.entryAdded"|} }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }


    /// <summary>
    /// Tests that no diagnostic is reported when the SubscribeAsync receiver does not root in a plain
    /// identifier — there is no name to put in the suggested replacement.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_OnReturnedDriver_NoDiagnostic()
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
                        await GetDriver().Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }

                    private static BiDiDriver GetDriver() => new BiDiDriver(TimeSpan.FromSeconds(30));
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no diagnostic is reported when the session module is held directly, with no driver
    /// to name in the suggested replacement.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_OnBareSessionModule_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(SessionModule session)
                    {
                        await session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }


    /// <summary>
    /// Tests that no diagnostic is reported when the driver is a generic type parameter constrained to
    /// <c>BiDiDriver</c>. A type parameter is not a named type, so the driver-type test walks past
    /// it and answers false; the rule stays silent rather than naming a type it cannot resolve members
    /// on. This documents current behaviour — looking through a constraint would be a separate change.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscribeAsync_OnGenericDriverParameter_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod<TDriver>(TDriver driver)
                        where TDriver : BiDiDriver
                    {
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a subscription made through a this-qualified driver field is analyzed, and that the
    /// suggested replacement keeps the <c>this.</c> prefix the surrounding code is written with.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StringLiteral_ThroughThisQualifiedDriverField_ReportsWarning()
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
                    private readonly BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));

                    public async Task TestMethod()
                    {
                        await this.driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { {|#0:"log.entryAdded"|} }));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("this.driver.Log.OnEntryAdded.EventName", "log.entryAdded");

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a subscription made through a receiver that does not root in a named driver — here
    /// the result of a factory call — is left alone. There is no name to build a replacement from.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StringLiteral_ThroughUnnamedDriverReceiver_ReportsNothing()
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
                        await CreateDriver().Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }

                    private static BiDiDriver CreateDriver()
                    {
                        return new BiDiDriver(TimeSpan.FromSeconds(30));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a driver reached through another object is not matched, which is the receiver shape the
    /// reference names as unmatched. The rule resolves the receiver from the identifier it roots in, and
    /// that identifier has to be a local, a parameter, or a member reached through <c>this.</c>.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StringLiteral_OnDriverReachedThroughAnotherObject_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class Fixture
                {
                    public BiDiDriver Driver { get; } = new BiDiDriver();
                }

                public class TestClass
                {
                    public async Task TestMethod(Fixture fixture)
                    {
                        await fixture.Driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a literal is reported in every argument that names events.
    /// </summary>
    /// <param name="arguments">The constructor arguments of the subscription.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("driver.Network.OnBeforeRequestSent.EventName, {|#0:\"log.entryAdded\"|}")]
    [InlineData("driver.Network.OnBeforeRequestSent.EventName, new[] { {|#0:\"log.entryAdded\"|} }")]
    [InlineData("events: new[] { {|#0:\"log.entryAdded\"|} }")]
    [InlineData("additionalEventNames: new[] { {|#0:\"log.entryAdded\"|} }, eventName: driver.Network.OnBeforeRequestSent.EventName")]
    public async Task StringLiteral_InEachFormOfEventsArguments_ReportsWarning(string arguments)
    {
        string test = $$"""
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters({{arguments}}));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a literal is reported when the parameters are passed by name after the timeout.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StringLiteral_InParametersPassedByNameAfterTimeout_ReportsWarning()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(timeoutOverride: null, commandParameters: new SubscribeCommandParameters({|#0:"log.entryAdded"|}));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that parameters that bind to no constructor are not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscriptionThatDoesNotCompile_NoDiagnostic()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters({|CS1503:42|}));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that parameters constructed with no argument list are not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task SubscriptionWithNoArgumentList_NoDiagnostic()
    {
        string test = """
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
                        await driver.Session.SubscribeAsync(new {|CS1729:SubscribeCommandParameters|} { BrowsingContextIds = { "context" } });
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task StringLiteral_InParametersBuiltIntoLocalOrListInitializer_ReportsWarningOnce()
    {
        // Parameters built into a local are followed back to their construction, once however many calls use them,
        // unless the driver is declared only after it; a List<string> initializer is read like an array.
        string test = """
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, SubscribeCommandParameters given)
                    {
                        SubscribeCommandParameters parameters = new({|#0:"log.entryAdded"|});
                        await driver.Session.SubscribeAsync(parameters);
                        await driver.Session.SubscribeAsync(parameters);

                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters(new List<string> { {|#1:"log.entryAdded"|} }));

                        await driver.Session.SubscribeAsync(given);

                        SubscribeCommandParameters early = new("log.entryAdded");
                        BiDiDriver late = new BiDiDriver();
                        await late.Session.SubscribeAsync(early);

                        SubscribeCommandParameters made = Make();
                        await driver.Session.SubscribeAsync(made);

                        SubscribeCommandParameters assigned;
                        assigned = new("log.entryAdded");
                        await driver.Session.SubscribeAsync(assigned);

                        foreach (SubscribeCommandParameters each in new List<SubscribeCommandParameters>())
                        {
                            await driver.Session.SubscribeAsync(each);
                        }
                    }

                    private static SubscribeCommandParameters Make() => new(new List<string>());
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer>(
            test,
            new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded"),
            new DiagnosticResult(BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(1).WithArguments("driver.Log.OnEntryAdded.EventName", "log.entryAdded"));
    }

    [Fact]
    public async Task StringLiteral_WhereNoReplacementCanBeNamed_NoDiagnostic()
    {
        // A type name is not a driver to build the replacement from, and a derived driver's protected module property
        // cannot be named where the call is.
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class SingletonDriver : BiDiDriver
                {
                    public static SingletonDriver Instance { get; } = new SingletonDriver();
                }

                public record CustomEventArgs : WebDriverBiDiEventArgs;

                public class CustomModule : Module
                {
                    private readonly ObservableEventSource<CustomEventArgs> onCustom = new("custom.event");

                    public CustomModule(IBiDiModuleHost driver)
                        : base(driver)
                    {
                    }

                    public override string ModuleName => "custom";

                    [ObservableEventName("custom.event")]
                    public ObservableEvent<CustomEventArgs> OnCustom => this.onCustom.Event;
                }

                public class CustomDriver : BiDiDriver
                {
                    public CustomDriver()
                    {
                        this.Custom = new CustomModule(this);
                    }

                    protected CustomModule Custom { get; }
                }

                public class TestClass
                {
                    public async Task TestMethod(CustomDriver driver)
                    {
                        await SingletonDriver.Instance.Session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded"));
                        await driver.Session.SubscribeAsync(new SubscribeCommandParameters("custom.event"));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver015_StringLiteralInsteadOfEventNameAnalyzer>(test);
    }
}
