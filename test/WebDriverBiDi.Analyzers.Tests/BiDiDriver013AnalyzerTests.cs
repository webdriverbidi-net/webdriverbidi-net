// <copyright file="BiDiDriver013AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver013 analyzer.
/// </summary>
public class BiDiDriver013AnalyzerTests
{
    [Fact]
    public async Task NavigateAsync_WithoutCancellationToken_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("contextId", "https://example.com"))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task ReloadAsync_WithoutCancellationToken_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await {|#0:driver.BrowsingContext.ReloadAsync(new ReloadCommandParameters("contextId"))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("ReloadAsync");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task PrintAsync_WithoutCancellationToken_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await {|#0:driver.BrowsingContext.PrintAsync(new PrintCommandParameters("contextId"))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("PrintAsync");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task StartAsync_WithoutCancellationToken_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await {|#0:driver.StartAsync("ws://localhost:9222")|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("StartAsync");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task WaitForAsync_WithoutCancellationToken_ReportsWarning()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        await {|#0:observer.WaitForCapturedTasksAsync(5, TimeSpan.FromSeconds(10))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksAsync");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task WaitForCapturedTasksAsync_WithoutCancellationToken_ReportsWarning()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                        await {|#0:observer.WaitForCapturedTasksCompleteAsync(5, TimeSpan.FromSeconds(10))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("WaitForCapturedTasksCompleteAsync");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task NonLongRunningMethod_WithoutCancellationToken_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode);
    }

    [Fact]
    public async Task NonBiDiDriverMethod_WithoutCancellationToken_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace TestNamespace
            {
                public class CustomClass
                {
                    public async Task NavigateAsync(string url)
                    {
                        await Task.Delay(100);
                    }
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        CustomClass custom = new();
                        await custom.NavigateAsync("https://example.com");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode);
    }

    [Fact]
    public async Task MultipleLongRunningOperations_WithoutCancellationToken_ReportsAllWarnings()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        await {|#0:driver.StartAsync("ws://localhost:9222")|};
                        await {|#1:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("contextId", "https://example.com"))|};
                        await {|#2:driver.BrowsingContext.PrintAsync(new PrintCommandParameters("contextId"))|};
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("StartAsync");
        DiagnosticResult expected1 = new DiagnosticResult(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(1)
            .WithArguments("NavigateAsync");
        DiagnosticResult expected2 = new DiagnosticResult(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(2)
            .WithArguments("PrintAsync");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode, expected0, expected1, expected2);
    }

    [Fact]
    public async Task MethodWithoutTokenOverload_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        BiDiDriver driver = new();
                        EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer.StartCapturingTasks();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a call to an unresolvable method name does not report a diagnostic —
    /// exercises methodSymbol == null guard (line 62).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NavigateAsync_OnUnresolvableReceiver_DoesNotReportDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public class BiDiDriver { }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.{|CS1061:NavigateAsync|}("https://example.com");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that calling a long-running method with an explicit CancellationToken does not
    /// report a diagnostic — exercises the hasExplicitToken early return (line 87).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NavigateAsync_WithExplicitCancellationToken_DoesNotReportDiagnostic()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public abstract class Module { }

                public class BrowsingContextModule : Module
                {
                    public Task<string> NavigateAsync(string url, CancellationToken cancellationToken = default)
                        => Task.FromResult(url);
                }

                public class BiDiDriver
                {
                    public BrowsingContextModule BrowsingContext { get; } = new();
                }
            }

            namespace TestApp
            {
                using System.Threading;
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, CancellationToken token)
                    {
                        // Passing an explicit token — hasExplicitToken is true, returns early (line 87).
                        await driver.BrowsingContext.NavigateAsync("https://example.com", token);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a known long-running method name on a type that is NOT a BiDiDriver or
    /// module does not report a diagnostic — exercises IsTargetType returning false (line 87).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NavigateAsync_OnUnrelatedType_DoesNotReportDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;

            namespace TestApp
            {
                public class SomeHelper
                {
                    public Task NavigateAsync(string url) => Task.CompletedTask;
                }

                public class TestClass
                {
                    public async Task TestMethod()
                    {
                        SomeHelper helper = new SomeHelper();
                        await helper.NavigateAsync("https://example.com");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a known long-running method on a target type that has NO overload
    /// accepting CancellationToken does not report a diagnostic — exercises the
    /// hasTokenOverload == false early exit (line 107 path not taken → no diagnostic).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NavigateAsync_WithNoTokenOverload_DoesNotReportDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                public abstract class Module { }

                public class BrowsingContextModule : Module
                {
                    // NavigateAsync exists but has no CancellationToken overload
                    public Task<string> NavigateAsync(string url) => Task.FromResult(url);
                }

                public class BiDiDriver
                {
                    public BrowsingContextModule BrowsingContext { get; } = new();
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.BrowsingContext.NavigateAsync("https://example.com");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a long-running call made through the null-conditional operator is still reported.
    /// Such a call's invocation expression is a <c>MemberBindingExpressionSyntax</c> rather than a
    /// member access, which the analyzer's syntactic name pre-filter must recognize; failing to would
    /// silently lose the diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NavigateAsync_ThroughConditionalAccess_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi;
            using System.Threading.Tasks;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(BrowsingContextModule module)
                    {
                        _ = module?{|#0:.NavigateAsync(new NavigateCommandParameters("contextId", "https://example.com"))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a long-running method name invoked on a <c>dynamic</c> receiver does not report a
    /// diagnostic. The name matches, so the pre-filter admits the call, but a late-bound invocation
    /// resolves to no symbol; the analyzer's null-symbol guard must return rather than dereference it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NavigateAsync_OnDynamicReceiver_DoesNotReportDiagnostic()
    {
        string testCode = """
            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(dynamic receiver)
                    {
                        receiver.NavigateAsync("https://example.com");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that invoking a delegate whose variable name happens to match a long-running operation
    /// is not reported. The syntactic pre-filter matches on that name and admits the call, but the
    /// call resolves to the delegate's <c>Invoke</c> method; the authoritative name test against the
    /// resolved symbol is what rejects it, even though the delegate's containing type is
    /// module-shaped.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DelegateVariableNamedForLongRunningOperation_DoesNotReportDiagnostic()
    {
        string testCode = """
            using System.Threading.Tasks;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public delegate Task PageActionModule(string url);
            }

            namespace TestNamespace
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public async Task TestMethod(PageActionModule NavigateAsync)
                    {
                        await NavigateAsync("https://example.com");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a long-running operation on a custom module whose name does not end in "Module" is
    /// reported: any type deriving from the library's Module base class is a module.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NavigateAsync_OnModuleWithoutModuleSuffix_ReportsWarning()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class GoogleCdp : Module
                {
                    public GoogleCdp(IBiDiModuleHost driver) : base(driver) { }
                    public override string ModuleName => "goog:cdp";
                    public Task NavigateAsync(string url) => Task.CompletedTask;
                    public Task NavigateAsync(string url, CancellationToken cancellationToken) => Task.CompletedTask;
                }

                public class TestClass
                {
                    public async Task TestMethod(GoogleCdp cdp)
                    {
                        await {|#0:cdp.NavigateAsync("https://example.com")|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode, expected);
    }


    [Fact]
    public async Task ModuleCall_WhoseTokenOverloadDoesNotTakeItsArguments_IsReportedOnlyWhereATokenFits()
    {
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
                    public async Task TestMethod(CustomModule module)
                    {
                        await module.NavigateAsync(1);
                        await {|#0:module.ReloadAsync(1)|};
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("ReloadAsync"));
    }

    /// <summary>
    /// Tests that a method of a consumer's own type is not reported for having the name of a long-running operation.
    /// </summary>
    /// <param name="statement">The statement under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await {|#0:driver.StartAsync(\"ws://localhost\")|};")]
    [InlineData("await navigator.StartAsync(\"ws://localhost\");")]
    public async Task MethodOfAnotherTypeWithTheNameOfALongRunningOperation_NoDiagnostic(string statement)
    {
        string testCode = $$"""
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class Navigator
            {
                public Task StartAsync(string url, CancellationToken token = default) => Task.CompletedTask;
            }

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver driver, Navigator navigator)
                {
                    {{statement}}
                }
            }
            """;

        DiagnosticResult[] expected = statement.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("StartAsync")]
            : [];

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer>(testCode, expected);
    }
}
