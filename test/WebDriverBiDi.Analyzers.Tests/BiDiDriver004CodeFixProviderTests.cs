// <copyright file="BiDiDriver004CodeFixProviderTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver004 code fix provider. These compile against the real
/// <c>WebDriverBiDi.dll</c> so the fixed code is verified against the actual method signatures,
/// which place an optional <see cref="System.TimeSpan"/> parameter before the trailing
/// <see cref="System.Threading.CancellationToken"/>. A positionally appended token would bind to
/// that parameter and fail to compile (CS1503); the fix must therefore use a named argument.
/// </summary>
public class BiDiDriver004CodeFixProviderTests
{
    /// <summary>
    /// Tests that the code fix adds CancellationToken.None as a named argument.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task GetTreeAsync_CodeFixAddsCancellationTokenNone()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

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

        string fixedCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.BrowsingContext.GetTreeAsync(cancellationToken: CancellationToken.None);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyCodeFixTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix adds a cancellationToken named argument referencing an in-scope token.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task GetTreeAsync_CodeFixAddsCancellationTokenParameter()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, CancellationToken cancellationToken)
                    {
                        await {|#0:driver.BrowsingContext.GetTreeAsync()|};
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, CancellationToken cancellationToken)
                    {
                        await driver.BrowsingContext.GetTreeAsync(cancellationToken: cancellationToken);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyCodeFixTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            CodeActionEquivalenceKey = "AddCancellationTokenParameter",
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that <c>CancellationToken.None</c> is written fully qualified when the file has no using
    /// for <c>System.Threading</c>. Emitting the short name there produced code that does not compile —
    /// and that is the common case, because the diagnostic fires precisely on calls that pass no token
    /// and so had no reason to import the namespace.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFixQualifiesCancellationTokenWhenNamespaceNotImported()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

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

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.BrowsingContext.GetTreeAsync(cancellationToken: System.Threading.CancellationToken.None);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyCodeFixTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            CodeActionIndex = 0,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the fix uses the name of the token actually in scope rather than assuming
    /// <c>cancellationToken</c>.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFixUsesTheInScopeTokenName()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, CancellationToken stoppingToken)
                    {
                        await {|#0:driver.BrowsingContext.GetTreeAsync()|};
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, CancellationToken stoppingToken)
                    {
                        await driver.BrowsingContext.GetTreeAsync(cancellationToken: stoppingToken);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("GetTreeAsync");

        RealAssemblyCodeFixTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            CodeActionIndex = 1,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that only the <c>CancellationToken.None</c> action is offered when no token is in scope.
    /// The second action inserted a bare <c>cancellationToken</c> identifier unconditionally, which
    /// produced code that does not compile wherever no such symbol existed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OffersOnlyTheNoneActionWhenNoTokenIsInScope()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);
        Assert.Equal("Add CancellationToken.None parameter", action.Title);
    }

    /// <summary>
    /// Tests that both actions are offered when a token is in scope.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OffersBothActionsWhenATokenIsInScope()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, CancellationToken cancellationToken)
                    {
                        await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        Assert.Equal(2, actions.Count);
        Assert.Equal("Add cancellationToken parameter", actions[1].Title);
    }


    /// <summary>
    /// Tests that a token held in a local variable is found and offered by name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OffersTokenHeldInLocal()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        CancellationToken localToken = CancellationToken.None;
                        await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        Assert.Equal(2, actions.Count);
        Assert.Equal("Add localToken parameter", actions[1].Title);
    }

    /// <summary>
    /// Tests that a token held in a field is found and offered by name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OffersTokenHeldInField()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly CancellationToken fieldToken = CancellationToken.None;

                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        Assert.Equal(2, actions.Count);
        Assert.Equal("Add fieldToken parameter", actions[1].Title);
    }

    /// <summary>
    /// Tests that a token held in a property is found and offered by name.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OffersTokenHeldInProperty()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    private CancellationToken PropertyToken { get; } = CancellationToken.None;

                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        Assert.Equal(2, actions.Count);
        Assert.Equal("Add PropertyToken parameter", actions[1].Title);
    }

    /// <summary>
    /// Tests that the first token found is offered when several are in scope and none is named
    /// <c>cancellationToken</c>, rather than the search continuing past a match.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OffersOneTokenWhenSeveralAreInScope()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, CancellationToken firstToken, CancellationToken secondToken)
                    {
                        await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        Assert.Equal(2, actions.Count);
        Assert.Contains(actions[1].Title, new[] { "Add firstToken parameter", "Add secondToken parameter" });
    }


    /// <summary>
    /// Tests that the same provider fixes BIDI013, which reports the identical shape — a call with a
    /// cancellation-token overload that passes no token — at Warning severity. Registering only
    /// BIDI004 left the more severe rule with no fix at all.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task BIDI013_IsFixedByTheSameProvider()
    {
        string testCode = """
            using System.Threading;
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
                        await {|#0:driver.BrowsingContext.NavigateAsync(navParams)|};
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading;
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
                        await driver.BrowsingContext.NavigateAsync(navParams, cancellationToken: CancellationToken.None);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyCodeFixTest<BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            CodeActionIndex = 0,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CustomModuleWithADifferentlyNamedTokenParameter_NamesTheArgumentAfterIt()
    {
        // The rule reports calls on user-written Module subclasses, whose token parameter can be named
        // anything. Hard-coding "cancellationToken:" would produce CS1739 here.
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestNamespace
            {
                public class CustomModule : Module
                {
                    public CustomModule(BiDiDriver driver)
                        : base(driver)
                    {
                    }

                    public override string ModuleName => "custom";

                    public Task EvaluateAsync(CancellationToken token = default) => Task.CompletedTask;
                }

                public class TestClass
                {
                    public async Task TestMethod(CustomModule module)
                    {
                        await {|#0:module.EvaluateAsync()|};
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestNamespace
            {
                public class CustomModule : Module
                {
                    public CustomModule(BiDiDriver driver)
                        : base(driver)
                    {
                    }

                    public override string ModuleName => "custom";

                    public Task EvaluateAsync(CancellationToken token = default) => Task.CompletedTask;
                }

                public class TestClass
                {
                    public async Task TestMethod(CustomModule module)
                    {
                        await module.EvaluateAsync(token: CancellationToken.None);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("EvaluateAsync");

        RealAssemblyCodeFixTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            CodeActionIndex = 0,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CustomModuleWhoseTokenIsOnASiblingOverload_NamesTheArgumentAfterIt()
    {
        // The call binds to the overload without a token, so the name comes from the sibling that has
        // one, which is the overload the argument makes the call bind to.
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestNamespace
            {
                public class CustomModule : Module
                {
                    public CustomModule(BiDiDriver driver)
                        : base(driver)
                    {
                    }

                    public override string ModuleName => "custom";

                    public Task EvaluateAsync() => Task.CompletedTask;

                    public Task EvaluateAsync(CancellationToken abortToken) => Task.CompletedTask;
                }

                public class TestClass
                {
                    public async Task TestMethod(CustomModule module)
                    {
                        await {|#0:module.EvaluateAsync()|};
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Protocol;

            namespace TestNamespace
            {
                public class CustomModule : Module
                {
                    public CustomModule(BiDiDriver driver)
                        : base(driver)
                    {
                    }

                    public override string ModuleName => "custom";

                    public Task EvaluateAsync() => Task.CompletedTask;

                    public Task EvaluateAsync(CancellationToken abortToken) => Task.CompletedTask;
                }

                public class TestClass
                {
                    public async Task TestMethod(CustomModule module)
                    {
                        await module.EvaluateAsync(abortToken: CancellationToken.None);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId,
            DiagnosticSeverity.Info)
            .WithLocation(0)
            .WithArguments("EvaluateAsync");

        RealAssemblyCodeFixTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            CodeActionIndex = 0,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a token local declared after the call is not offered, since naming it there does not compile
    /// (CS0841).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DoesNotOfferLocalTokenDeclaredAfterTheCall()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, CancellationTokenSource source)
                    {
                        await driver.BrowsingContext.GetTreeAsync();
                        CancellationToken token = source.Token;
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);
        Assert.Equal("Add CancellationToken.None parameter", action.Title);
    }

    /// <summary>
    /// Tests that a token local declared before the call is offered.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OffersLocalTokenDeclaredBeforeTheCall()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, CancellationTokenSource source)
                    {
                        CancellationToken token = source.Token;
                        await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        Assert.Equal(2, actions.Count);
        Assert.Equal("Add token parameter", actions[1].Title);
    }

    /// <summary>
    /// Tests that an instance token field is not offered in a static method, since naming it there does not
    /// compile (CS0120).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DoesNotOfferInstanceTokenInStaticMethod()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    private CancellationToken instanceToken;

                    public static async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);
        Assert.Equal("Add CancellationToken.None parameter", action.Title);
    }

    /// <summary>
    /// Tests that a lambda inside a static method reaches only what that method reaches.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DoesNotOfferInstanceTokenInLambdaOfStaticMethod()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    private CancellationToken instanceToken;

                    public static void TestMethod(BiDiDriver driver)
                    {
                        Func<Task> run = async () => await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);
        Assert.Equal("Add CancellationToken.None parameter", action.Title);
    }

    /// <summary>
    /// Tests that a local function inside a static method reaches only what that method reaches.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DoesNotOfferInstanceTokenInLocalFunctionOfStaticMethod()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    private CancellationToken instanceToken;

                    public static void TestMethod(BiDiDriver driver)
                    {
                        async Task RunAsync() => await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);
        Assert.Equal("Add CancellationToken.None parameter", action.Title);
    }

    /// <summary>
    /// Tests that a static lambda inside an instance method cannot reach instance members.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DoesNotOfferInstanceTokenInStaticLambda()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    private CancellationToken instanceToken;

                    public void TestMethod()
                    {
                        Func<BiDiDriver, Task> run = static async driver => await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);
        Assert.Equal("Add CancellationToken.None parameter", action.Title);
    }

    /// <summary>
    /// Tests that an instance token field is offered in an instance method.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OffersInstanceTokenInInstanceMethod()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    private CancellationToken instanceToken;

                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        Assert.Equal(2, actions.Count);
        Assert.Equal("Add instanceToken parameter", actions[1].Title);
    }

    /// <summary>
    /// Tests that a static token field is offered in a static method.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task OffersStaticTokenInStaticMethod()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    private static CancellationToken sharedToken;

                    public static async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.BrowsingContext.GetTreeAsync();
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        Assert.Equal(2, actions.Count);
        Assert.Equal("Add sharedToken parameter", actions[1].Title);
    }

    [Fact]
    public async Task CodeFix_EditsTheReportedCallWhenItsReceiverIsAnotherCall()
    {
        string testCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, CancellationToken token)
                    {
                        await {|#0:driver.GetModule<CustomModule>("custom").DoAsync()|};
                        await {|#1:GetDriver(token).Session.StatusAsync()|};
                    }

                    private static BiDiDriver GetDriver(CancellationToken token) => new BiDiDriver();
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver)
                        : base(driver)
                    {
                    }

                    public override string ModuleName => "custom";

                    public Task<StatusCommandResult> DoAsync(CancellationToken requestToken = default) => Task.FromResult<StatusCommandResult>(null!);
                }
            }
            """;

        string fixedCode = """
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver, CancellationToken token)
                    {
                        await driver.GetModule<CustomModule>("custom").DoAsync(requestToken: CancellationToken.None);
                        await GetDriver(token).Session.StatusAsync(cancellationToken: CancellationToken.None);
                    }

                    private static BiDiDriver GetDriver(CancellationToken token) => new BiDiDriver();
                }

                public class CustomModule : Module
                {
                    public CustomModule(IBiDiModuleHost driver)
                        : base(driver)
                    {
                    }

                    public override string ModuleName => "custom";

                    public Task<StatusCommandResult> DoAsync(CancellationToken requestToken = default) => Task.FromResult<StatusCommandResult>(null!);
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            CodeActionEquivalenceKey = "AddCancellationTokenNone",
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, DiagnosticSeverity.Info).WithLocation(0).WithArguments("DoAsync"));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, DiagnosticSeverity.Info).WithLocation(1).WithArguments("StatusAsync"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CodeFix_InStaticFunction_PassesOnlyATokenTheFunctionCanReach()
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
                    public async Task TestMethod(BiDiDriver driver, CancellationToken cancellationToken)
                    {
                        static async Task RunAsync(BiDiDriver target, CancellationToken inner) => await {|#0:target.Session.StatusAsync()|};
                        Func<BiDiDriver, CancellationToken, Task> run = static async (target, inner) => await {|#1:target.Session.StatusAsync()|};
                        Func<Task> capturing = async () => await {|#2:driver.Session.StatusAsync()|};
                        await RunAsync(driver, cancellationToken);
                        await run(driver, cancellationToken);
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
                    public async Task TestMethod(BiDiDriver driver, CancellationToken cancellationToken)
                    {
                        static async Task RunAsync(BiDiDriver target, CancellationToken inner) => await target.Session.StatusAsync(cancellationToken: inner);
                        Func<BiDiDriver, CancellationToken, Task> run = static async (target, inner) => await target.Session.StatusAsync(cancellationToken: inner);
                        Func<Task> capturing = async () => await driver.Session.StatusAsync(cancellationToken: cancellationToken);
                        await RunAsync(driver, cancellationToken);
                        await run(driver, cancellationToken);
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            CodeActionEquivalenceKey = "AddCancellationTokenParameter",
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, DiagnosticSeverity.Info).WithLocation(0).WithArguments("StatusAsync"));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, DiagnosticSeverity.Info).WithLocation(1).WithArguments("StatusAsync"));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId, DiagnosticSeverity.Info).WithLocation(2).WithArguments("StatusAsync"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }


    /// <summary>
    /// Tests that an instance token field is not offered inside a field initializer, where it cannot be
    /// named (CS0236); only <c>CancellationToken.None</c> is.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CallInFieldInitializer_OffersOnlyCancellationTokenNone()
    {
        string testCode = """
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public class TestClass
                {
                    private static readonly BiDiDriver Shared = new BiDiDriver(TimeSpan.FromSeconds(30));

                    private readonly CancellationToken token = CancellationToken.None;

                    private readonly Task<StatusCommandResult> pending = Shared.Session.StatusAsync();
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        CodeAction action = Assert.Single(actions);
        Assert.Equal("Add CancellationToken.None parameter", action.Title);
        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(action, document);
        Assert.Contains("Shared.Session.StatusAsync(cancellationToken: CancellationToken.None)", fixedText);
    }

    /// <summary>
    /// Tests that on a user-written module the argument is named after the token parameter of the overload
    /// that accepts the call's arguments, not after that of another overload declared first.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CallWithSeveralTokenOverloads_NamesTheParameterOfTheOneThatFits()
    {
        string testCode = CustomModuleSource("await module.SendAsync(1);");

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        CodeAction action = Assert.Single(actions);
        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(action, document);
        Assert.Contains("await module.SendAsync(1, stop: CancellationToken.None);", fixedText);
    }

    /// <summary>
    /// Tests that no fix is offered when the call does not compile with a token added under any overload's
    /// parameter name, here because an argument it already passes does not bind.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CallThatDoesNotCompileWithAToken_OffersNoCodeFix()
    {
        string testCode = CustomModuleSource("await module.SendAsync((int)missing);");

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode);
    }

    private static string CustomModuleSource(string statement)
    {
        return $$"""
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

                    public Task<int> SendAsync(string value, CancellationToken token) => Task.FromResult(1);

                    public Task<int> SendAsync(int value) => Task.FromResult(value);

                    public Task<int> SendAsync(int value, CancellationToken stop) => Task.FromResult(value);
                }

                public class TestClass
                {
                    public async Task TestMethod(CustomModule module)
                    {
                        {{statement}}
                    }
                }
            }
            """;
    }

    /// <summary>
    /// Tests that, of several tokens, the one offered can be named at the call: not a local declared after it, nor an
    /// instance field in a static method.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <param name="expected">Text the fixed code must contain.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("async Task Run(BiDiDriver driver, CancellationToken parameterToken) { await driver.Session.StatusAsync(); CancellationToken laterToken = CancellationToken.None; }", "parameterToken")]
    [InlineData("static async Task Run(BiDiDriver driver) { await driver.Session.StatusAsync(); }", "staticToken")]
    [InlineData("static void Run(BiDiDriver driver) { Func<Task> run = async () => await driver.Session.StatusAsync(); }", "staticToken")]
    public async Task TokenThatCanBeNamedAtTheCall_IsPreferredToOneThatCannot(string statement, string expected)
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
                private CancellationToken instanceToken;
                private static CancellationToken staticToken;

                public {{statement}}
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions, action => action.Title == $"Add {expected} parameter"), document);
        Assert.Contains($"StatusAsync(cancellationToken: {expected})", fixedText);
    }

    /// <summary>
    /// Tests that a token called cancellationToken is offered even when another token is found first.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task TokenNamedCancellationToken_IsPreferredToOneDeclaredEarlier()
    {
        string testCode = """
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
                public async Task Run(BiDiDriver driver, CancellationToken firstToken, CancellationToken cancellationToken)
                {
                    await driver.Session.StatusAsync();
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions, action => action.Title == "Add cancellationToken parameter"), document);
        Assert.Contains("StatusAsync(cancellationToken: cancellationToken)", fixedText);
    }

    /// <summary>
    /// Tests that a token whose name is a keyword is passed under its escaped name.
    /// </summary>
    /// <param name="code">The code before the fix.</param>
    /// <param name="expected">The code after it.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("""CancellationToken @params""", """cancellationToken: @params)""")]
    [InlineData("""CancellationToken @default""", """cancellationToken: @default)""")]
    [InlineData("""CancellationToken @await""", """cancellationToken: @await)""")]
    public async Task TokenNamedAsAKeyword_IsEscaped(string code, string expected)
    {
        string testCode = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver driver, {{code}})
                {
                    await driver.Session.StatusAsync();
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions, action => action.Title != "Add CancellationToken.None parameter"), document);
        Assert.Contains(expected, string.Join(" ", fixedText.Split((char[]?)null, System.StringSplitOptions.RemoveEmptyEntries)));
    }

    /// <summary>
    /// Tests that a token parameter whose name is a keyword is named with its escape.
    /// </summary>
    /// <param name="code">The code before the fix.</param>
    /// <param name="expected">The code after it.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("""CancellationToken @default""", """DoAsync(@default: CancellationToken.None)""")]
    public async Task TokenParameterNamedAsAKeyword_IsEscaped(string code, string expected)
    {
        string testCode = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(CustomModule module)
                {
                    await module.DoAsync();
                }
            }

            public class CustomModule(IBiDiCommandExecutor driver) : Module(driver)
            {
                public override string ModuleName => "custom";

                public Task DoAsync({{code}} = default) => Task.CompletedTask;
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains(expected, string.Join(" ", fixedText.Split((char[]?)null, System.StringSplitOptions.RemoveEmptyEntries)));
    }

    /// <summary>
    /// Tests that the token is given to the reported call: when that call is another call's only argument, and when the
    /// compiler warns about it, which does not keep it from compiling.
    /// </summary>
    /// <param name="statement">The statement before the fix.</param>
    /// <param name="expected">The statement after it.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await Task.WhenAll(driver.Session.StatusAsync());", "await Task.WhenAll(driver.Session.StatusAsync(cancellationToken: CancellationToken.None));")]
    [InlineData("await driver.Session.SubscribeAsync(maybe);", "await driver.Session.SubscribeAsync(maybe, cancellationToken: CancellationToken.None);")]
    public async Task CallInsideAnotherCallOrWithAWarning_GetsTheToken(string statement, string expected)
    {
        string testCode = $$"""
            #nullable enable
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver driver, SubscribeCommandParameters? maybe)
                {
                    {{statement}}
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver004_CancellationTokenSuggestionAnalyzer, BiDiDriver004_CancellationTokenSuggestionCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains(expected, fixedText);
    }
}
