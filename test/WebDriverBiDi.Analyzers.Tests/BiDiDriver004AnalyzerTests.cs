// <copyright file="BiDiDriver004AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver004 analyzer that suggests using CancellationToken.
/// </summary>
public class BiDiDriver004AnalyzerTests
{
    /// <summary>
    /// Tests that NavigateAsync without CancellationToken is not reported by BIDI004: that call
    /// is reported by BIDI013 (long-running operation) instead, so it must not produce two diagnostics.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NavigateAsync_WithoutCancellationToken_NoDiagnostic_ReportedByBIDI013()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, string contextId)
                    {
                        NavigateCommandParameters navParams = new NavigateCommandParameters(contextId, "https://example.com");
                        await driver.BrowsingContext.NavigateAsync(navParams);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that methods with CancellationToken do not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NavigateAsync_WithCancellationToken_NoDiagnostic()
    {
        string test = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, string contextId, CancellationToken cancellationToken)
                    {
                        NavigateCommandParameters navParams = new NavigateCommandParameters(contextId, "https://example.com");
                        await driver.BrowsingContext.NavigateAsync(navParams, cancellationToken: cancellationToken);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that non-BiDiDriver/Module methods are not analyzed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonBiDiDriverMethod_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class CustomService
                {
                    public Task NavigateAsync(string url) => Task.CompletedTask;
                    public Task NavigateAsync(string url, CancellationToken cancellationToken) => Task.CompletedTask;
                }

                public class TestClass
                {
                    public async Task TestMethod(CustomService service)
                    {
                        await service.NavigateAsync("https://example.com");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the driver's own lifecycle members are not suggested, though they take a
    /// cancellation token. Only the command pipeline is this rule's subject on the driver itself.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DriverLifecycleMembers_WithoutCancellationToken_NoDiagnostic()
    {
        string test = """
            using System.Text.Json.Serialization.Metadata;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, IJsonTypeInfoResolver resolver)
                    {
                        driver.RegisterTypeInfoResolver(resolver);
                        await driver.StopAsync();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a module command outside the handful the rule once listed is suggested like any
    /// other. ActivateAsync is a real BrowsingContext command with a CancellationToken overload; the
    /// rule judges every module method rather than a list of names.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ModuleCommandOutsideTheFormerList_WithoutCancellationToken_ReportsInfo()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, string contextId)
                    {
                        ActivateCommandParameters activateParams = new ActivateCommandParameters(contextId);
                        await {|#0:driver.BrowsingContext.ActivateAsync(activateParams)|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("ActivateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that StartAsync without CancellationToken does not report BIDI004, because BIDI013
    /// already covers this call site with a higher-severity Warning diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task StartAsync_WithoutCancellationToken_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.StartAsync("ws://localhost:9222");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that EvaluateAsync without CancellationToken reports info.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EvaluateAsync_WithoutCancellationToken_ReportsInfo()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, string contextId)
                    {
                        EvaluateCommandParameters evalParams = new EvaluateCommandParameters("document.title", new ContextTarget(contextId), true);
                        await {|#0:driver.Script.EvaluateAsync(evalParams)|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("EvaluateAsync");

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a method in the suggestion list without an overload that takes CancellationToken
    /// does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// This test keeps a hand-written stub rather than the real assembly because every real suggested
    /// method (here <c>GetTreeAsync</c>) exposes a trailing <see cref="System.Threading.CancellationToken"/>
    /// overload. Declaring a suggested method with no token overload is the only way to exercise the
    /// analyzer's <c>hasTokenOverload == false</c> branch, so it cannot be reproduced against the real API.
    /// </remarks>
    [Fact]
    public async Task MethodWithoutTokenOverload_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class BiDiDriver
                {
                    public BrowsingContext.BrowsingContextModule BrowsingContext { get; }
                }
            }

            namespace WebDriverBiDi.BrowsingContext
            {
                public class BrowsingContextModule
                {
                    // GetTreeAsync is in the BIDI004 suggestion list, but this stub declares no
                    // CancellationToken overload, so no suggestion is possible.
                    public Task GetTreeAsync() => Task.CompletedTask;
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that unresolved method symbols are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UnresolvedMethodSymbol_NoDiagnostic()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.BrowsingContext.{|CS1061:NonExistentMethod|}();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that null containing type is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NullContainingType_NoDiagnostic()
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
                        Func<Task> action = async () => { };
                        await action();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests GetFixAllProvider returns the correct provider.
    /// </summary>
    [Fact]
    public void GetFixAllProvider_ReturnsBatchFixer()
    {
        BiDiDriver004_CancellationTokenSuggestionCodeFixProvider provider = new BiDiDriver004_CancellationTokenSuggestionCodeFixProvider();
        FixAllProvider fixAllProvider = provider.GetFixAllProvider();

        Assert.Equal(WellKnownFixAllProviders.BatchFixer, fixAllProvider);
    }

    /// <summary>
    /// Tests that the provider fixes both rules that report the same shape: BIDI004 and BIDI013.
    /// </summary>
    [Fact]
    public void FixableDiagnosticIds_ContainsBIDI004AndBIDI013()
    {
        BiDiDriver004_CancellationTokenSuggestionCodeFixProvider provider = new BiDiDriver004_CancellationTokenSuggestionCodeFixProvider();

        Assert.Contains(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, provider.FixableDiagnosticIds);
        Assert.Contains(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, provider.FixableDiagnosticIds);
        Assert.Equal(2, provider.FixableDiagnosticIds.Length);
    }

    /// <summary>
    /// Tests SupportedDiagnostics property of the analyzer.
    /// </summary>
    [Fact]
    public void SupportedDiagnostics_ContainsBIDI004()
    {
        BiDiDriver004_CancellationTokenSuggestionAnalyzer analyzer = new BiDiDriver004_CancellationTokenSuggestionAnalyzer();

        Assert.Single(analyzer.SupportedDiagnostics);
        Assert.Equal(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, analyzer.SupportedDiagnostics[0].Id);
    }

    /// <summary>
    /// Tests that CallFunctionAsync without CancellationToken reports info.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CallFunctionAsync_WithoutCancellationToken_ReportsInfo()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, string contextId)
                    {
                        CallFunctionCommandParameters callParams = new CallFunctionCommandParameters("() => document.title", new ContextTarget(contextId), false);
                        await {|#0:driver.Script.CallFunctionAsync(callParams)|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("CallFunctionAsync");

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that ExecuteCommandAsync without CancellationToken reports info.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ExecuteCommandAsync_WithoutCancellationToken_ReportsInfo()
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
                        await {|#0:driver.ExecuteCommandAsync(new StatusCommandParameters())|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("ExecuteCommandAsync");

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that GetTreeAsync without CancellationToken reports info.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task GetTreeAsync_WithoutCancellationToken_ReportsInfo()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await {|#0:driver.BrowsingContext.GetTreeAsync()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that LocateNodesAsync without CancellationToken reports info.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task LocateNodesAsync_WithoutCancellationToken_ReportsInfo()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, string contextId)
                    {
                        LocateNodesCommandParameters locateParams = new LocateNodesCommandParameters(contextId, new CssLocator("button"));
                        await {|#0:driver.BrowsingContext.LocateNodesAsync(locateParams)|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("LocateNodesAsync");

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that calling a long-running method through a plain method invocation whose
    /// containing type cannot be resolved does not produce a diagnostic (exercises the
    /// IsBiDiDriverOrModuleType null-guard path).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NavigateAsync_OnUnresolvableReceiver_DoesNotReportDiagnostic()
    {
        // A free function call (not on any type) — the containing type will be null.
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        await NavigateAsync("https://example.com");
                    }

                    private static Task NavigateAsync(string url) => Task.CompletedTask;
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task UserTypeNamedModule_OutsideWebDriverBiDiNamespace_NoDiagnostic()
    {
        // A user's own type whose name merely ends in "Module" is not a library module: it neither
        // derives from the Module base class nor lives in the WebDriverBiDi namespace. The analyzer
        // must not treat it as a module and suggest a CancellationToken.
        string test = """
            using System.Threading;
            using System.Threading.Tasks;

            namespace UserApp
            {
                public class MyHelperModule
                {
                    public Task EvaluateAsync(string script) => Task.CompletedTask;
                    public Task EvaluateAsync(string script, CancellationToken cancellationToken) => Task.CompletedTask;
                }

                public class TestClass
                {
                    public async Task TestMethod(MyHelperModule helper)
                    {
                        await helper.EvaluateAsync("document.title");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a long-running call made through the null-conditional operator is still reported.
    /// Such a call's invocation expression is a <c>MemberBindingExpressionSyntax</c> rather than a
    /// member access, which the analyzer's syntactic name pre-filter must recognize; treating it as
    /// unnamed would still be correct but slower, and failing to recognize it would lose the diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task GetTreeAsync_ThroughConditionalAccess_ReportsInfo()
    {
        string test = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BrowsingContextModule module)
                    {
                        _ = module?{|#0:.GetTreeAsync()|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that invoking a delegate returned by another call is handled without a diagnostic. Such an
    /// invocation has no syntactically evident method name, so the name pre-filter must fall through to
    /// the semantic model rather than assume a non-match.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InvocationOfReturnedDelegate_DoesNotReportDiagnostic()
    {
        string test = """
            using System;
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        GetAction()();
                    }

                    private static Action GetAction() => () => { };
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a long-running method name invoked on a <c>dynamic</c> receiver does not report a
    /// diagnostic. The name matches, so the pre-filter admits the call, but a late-bound invocation
    /// resolves to no symbol; the analyzer's null-symbol guard must return rather than dereference it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task GetTreeAsync_OnDynamicReceiver_DoesNotReportDiagnostic()
    {
        string test = """
            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(dynamic receiver)
                    {
                        receiver.GetTreeAsync();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a user's own type whose name ends in "Module" and which is declared in the global
    /// namespace is not treated as a library module. It exercises the global-namespace path of the
    /// library-namespace test, which a type declared outside any namespace reaches.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UserTypeNamedModule_InGlobalNamespace_NoDiagnostic()
    {
        string test = """
            using System.Threading;
            using System.Threading.Tasks;

            public class GlobalHelperModule
            {
                public Task EvaluateAsync(string script) => Task.CompletedTask;

                public Task EvaluateAsync(string script, CancellationToken cancellationToken) => Task.CompletedTask;
            }

            public class GlobalTestClass
            {
                public async Task TestMethod(GlobalHelperModule helper)
                {
                    await helper.EvaluateAsync("document.title");
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that invoking a delegate through a variable is not reported. The syntactic pre-filter
    /// admits the call on its name, but it resolves to the delegate's <c>Invoke</c>; that method kind
    /// is what rejects it, even though the delegate's type is module-shaped and its <c>Invoke</c> does
    /// take a cancellation token.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DelegateVariableNamedForLongRunningMethod_DoesNotReportDiagnostic()
    {
        string test = """
            using System.Threading;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public delegate Task ScriptRunnerModule(string script, CancellationToken cancellationToken = default);
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod(ScriptRunnerModule EvaluateAsync)
                    {
                        await EvaluateAsync("document.title");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a user type recognised through the <c>IBiDiModuleHost</c> interface — rather
    /// than by its own name — is treated as the driver. A wrapper or test double implementing
    /// the interface is a driver for this rule's purposes just as <c>BiDiDriver</c> is.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ExecuteCommandAsync_OnInterfaceImplementer_ReportsInfo()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class RecordingExecutor : IBiDiModuleHost
                {
                    public Task<T> ExecuteCommandAsync<T>(CommandParameters<T> commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
                        where T : CommandResult => throw new NotImplementedException();

                    public Task<T> ExecuteCommandAsync<T>(CommandParameters commandParameters, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
                        where T : CommandResult => throw new NotImplementedException();

                    public void RegisterEvent<T>(string eventName, Func<EventInfo<T>, Task> eventInvoker)
                    {
                    }

                    public void RegisterEventPrefix<T>(string eventNamePrefix, Func<EventInfo<T>, Task> eventInvoker)
                    {
                    }

                    public void RegisterTypeInfoResolver(System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver resolver)
                    {
                    }
                }

                public class TestClass
                {
                    public async Task TestMethod(RecordingExecutor executor)
                    {
                        await {|#0:executor.ExecuteCommandAsync(new StatusCommandParameters())|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("ExecuteCommandAsync");

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }


    /// <summary>
    /// Tests that a type implementing a user's own interface that merely shares the name
    /// <c>IBiDiModuleHost</c> is not treated as the driver. The interface match requires
    /// the library's namespace, exactly as the base-class match does.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ExecuteCommandAsync_OnForeignInterfaceImplementer_NoDiagnostic()
    {
        string test = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            namespace UserApp
            {
                public interface IBiDiModuleHost
                {
                    Task<int> ExecuteCommandAsync(string name);
                }

                public class RecordingExecutor : IBiDiModuleHost
                {
                    public Task<int> ExecuteCommandAsync(string name) => Task.FromResult(0);

                    public Task<int> ExecuteCommandAsync(string name, CancellationToken cancellationToken) => Task.FromResult(0);
                }

                public class TestClass
                {
                    public async Task TestMethod(RecordingExecutor executor)
                    {
                        await executor.ExecuteCommandAsync("status");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }


    [Fact]
    public async Task ModuleCall_WhoseTokenOverloadDoesNotTakeItsArguments_IsReportedOnlyWhereATokenFits()
    {
        // SendAsync(int) has no overload taking an int and a token, so no token can be added to the call as written;
        // FetchAsync(int) has one, and is reported through a conditional access too.
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost host)
                        : base(host)
                    {
                    }

                    public override string ModuleName => "custom";

                    public Task<int> SendAsync(int value) => Task.FromResult(value);

                    public Task<int> SendAsync(string value, CancellationToken token) => Task.FromResult(1);

                    public Task<int> SendManyAsync(params int[] values) => Task.FromResult(1);

                    public Task<int> SendManyAsync(CancellationToken token, params int[] values) => Task.FromResult(1);

                    public Task<int> FetchAsync(int value) => Task.FromResult(value);

                    public Task<int> FetchAsync(int value, CancellationToken stop) => Task.FromResult(value);

                    public Task<int> NavigateAsync(int value) => Task.FromResult(value);

                    public Task<int> NavigateAsync(string value, CancellationToken token) => Task.FromResult(1);

                    public Task<int> ReloadAsync(int value) => Task.FromResult(value);

                    public Task<int> ReloadAsync(int value, CancellationToken stop) => Task.FromResult(value);
                }

                public class TestClass
                {
                    public async Task TestMethod(CustomModule module, CustomModule? maybe)
                    {
                        await module.SendAsync(1);
                        await module.SendManyAsync(1, 2);
                        await maybe?.SendAsync(1)!;
                        await {|#0:module.FetchAsync(1)|};
                        await maybe?{|#1:.FetchAsync(1)|}!;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Info).WithLocation(0).WithArguments("FetchAsync"),
            new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Info).WithLocation(1).WithArguments("FetchAsync"));
    }
}
