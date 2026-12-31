// <copyright file="BiDiDriver010CodeFixProviderTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver010 code fix provider, which awaits a fire-and-forget module command.
/// </summary>
public class BiDiDriver010CodeFixProviderTests
{
    /// <summary>
    /// Tests that the fix awaits the discarded command in an async method.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task FireAndForgetInAsyncMethod_IsAwaited()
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
                        {|#0:driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"))|};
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
                        await driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("NavigateAsync");

        RealAssemblyCodeFixTest<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a command reached through a null-conditional receiver is awaited as a whole,
    /// rather than the `await` being spliced into the middle of the conditional access.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task FireAndForgetThroughConditionalAccess_IsAwaitedAsAWhole()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        driver?{|#0:.Session.StatusAsync()|};
                    }
                }
            }
            """;

        // Coalescing is what keeps the null receiver meaning "do nothing", as `?.` asked: awaiting the
        // conditional access alone would throw a NullReferenceException the discarded call never had.
        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await (driver?.Session.StatusAsync() ?? Task.CompletedTask);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync");

        RealAssemblyCodeFixTest<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a chain of null-conditional accesses is awaited as a whole, so that the fix climbs
    /// past every conditional access the call is the right-hand side of, not just the innermost.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task FireAndForgetThroughChainedConditionalAccess_IsAwaitedAsAWhole()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        driver?.Session?{|#0:.StatusAsync()|};
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await (driver?.Session?.StatusAsync() ?? Task.CompletedTask);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync");

        RealAssemblyCodeFixTest<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a <see cref="ValueTask"/>-returning operation reached through a null-conditional
    /// receiver coalesces to <c>default</c>, since its conditional access yields a nullable value type
    /// that <c>Task.CompletedTask</c> could not stand in for.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task FireAndForgetValueTaskThroughConditionalAccess_CoalescesToDefault()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(Transport transport)
                    {
                        transport?{|#0:.DisposeAsync()|};
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi.Protocol;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(Transport transport)
                    {
                        await (transport?.DisposeAsync() ?? default);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("DisposeAsync");

        RealAssemblyCodeFixTest<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no fix is offered in a synchronous method, where <c>await</c> would not compile.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task FireAndForgetInSynchronousMethod_OffersNoCodeAction()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered inside members that cannot be made async. A constructor and a
    /// property accessor carry executable code but take no async modifier, so awaiting inside one
    /// would replace the reported problem with a compiler error.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task FireAndForgetInMemberThatCannotBeAsync_OffersNoCodeAction()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly BiDiDriver driver;

                    public TestClass(BiDiDriver driver)
                    {
                        this.driver = driver;
                        driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                    }

                    public int Count
                    {
                        get
                        {
                            this.driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                            return 0;
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that the fix is offered inside an async lambda, and that the enclosing method's own
    /// modifier does not decide the question.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task FireAndForgetInAsyncLambdaInSynchronousMethod_OffersTheAction()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        Func<Task> run = async () =>
                        {
                            driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                        };
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);
        Assert.Equal("Await the command", action.Title);
    }

    /// <summary>
    /// Tests that no fix is offered inside a synchronous lambda, even when the enclosing method is
    /// async: the nearest enclosing function decides.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task FireAndForgetInSynchronousLambdaInAsyncMethod_OffersNoCodeAction()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        Action run = () =>
                        {
                            driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                        };
                        await Task.CompletedTask;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that the fix is offered inside an async local function.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task FireAndForgetInAsyncLocalFunction_OffersTheAction()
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
                        async Task RunAsync()
                        {
                            driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
                        }
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);
        Assert.Equal("Await the command", action.Title);
    }

    /// <summary>
    /// Tests that the fix is offered in a top-level program, where the compiler generates an
    /// asynchronous entry point.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task FireAndForgetInTopLevelProgram_OffersTheAction()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
            driver.BrowsingContext.NavigateAsync(new NavigateCommandParameters("ctx", "https://example.com"));
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);
        Assert.Equal("Await the command", action.Title);
    }

    [Fact]
    public async Task CodeFix_InsideConditionalAccessChain_NotOffered()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    private BiDiDriver? driver;

                    public async Task TestMethod()
                    {
                        this.driver?.StopAsync().ConfigureAwait(false);
                        await Task.CompletedTask;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider>(testCode);
    }


    /// <summary>
    /// Tests that a command whose receiver begins with another call is awaited as a whole, rather than
    /// the inner call being awaited.
    /// </summary>
    /// <param name="statement">The fire-and-forget statement, with the reported call marked.</param>
    /// <param name="fixedStatement">The statement expected after the fix.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("{|#0:holder.GetDriver().Session.StatusAsync()|};", "await holder.GetDriver().Session.StatusAsync();")]
    [InlineData("holder?{|#0:.GetDriver().Session.StatusAsync()|};", "await (holder?.GetDriver().Session.StatusAsync() ?? Task.CompletedTask);")]
    public async Task FireAndForgetOnReceiverBeginningWithACall_IsAwaitedAsAWhole(string statement, string fixedStatement)
    {
        const string Template = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class Holder
                {
                    public BiDiDriver GetDriver() => new BiDiDriver();
                }

                public class TestClass
                {
                    public async Task TestMethod(Holder holder)
                    {
                        STATEMENT
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("StatusAsync");

        RealAssemblyCodeFixTest<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider> testState = new()
        {
            TestCode = Template.Replace("STATEMENT", statement, System.StringComparison.Ordinal),
            FixedCode = Template.Replace("STATEMENT", fixedStatement, System.StringComparison.Ordinal),
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a command a longer chain continues from is awaited through the end of that chain in
    /// the syntax tree, as the text of the fix reads, rather than inside it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task FireAndForgetContinuedByAChain_IsAwaitedThroughTheEndOfTheChain()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        driver.Session.StatusAsync().ConfigureAwait(false);
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        CodeAction action = Assert.Single(actions);
        ImmutableArray<CodeActionOperation> operations = await action.GetOperationsAsync(TestContext.Current.CancellationToken);
        Document changedDocument = Assert.Single(operations.OfType<ApplyChangesOperation>()).ChangedSolution.GetDocument(document.Id)!;
        SyntaxNode changedRoot = (await changedDocument.GetSyntaxRootAsync(TestContext.Current.CancellationToken))!;
        AwaitExpressionSyntax awaitExpression = Assert.Single(changedRoot.DescendantNodes().OfType<AwaitExpressionSyntax>());
        Assert.Equal("driver.Session.StatusAsync().ConfigureAwait(false)", awaitExpression.Expression.ToString());
        Assert.IsType<ExpressionStatementSyntax>(awaitExpression.Parent);
    }

    /// <summary>
    /// Tests that no fix is offered inside a statement that cannot hold an <c>await</c>, and that one is offered in an
    /// <c>async</c> lambda written there.
    /// </summary>
    /// <param name="statement">The statement that holds the command.</param>
    /// <param name="actionCount">The number of fixes offered.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("lock (this) { driver.Session.StatusAsync(); }", 0)]
    [InlineData("unsafe { driver.Session.StatusAsync(); }", 0)]
    [InlineData("lock (this) { Func<Task> send = async () => { driver.Session.StatusAsync(); await Task.Yield(); }; }", 1)]
    public async Task FireAndForgetInStatementThatCannotAwait_OffersNoCodeAction(string statement, int actionCount)
    {
        string testCode = $$"""
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await Task.Yield();
                        {{statement}}
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        Assert.Equal(actionCount, actions.Count);
    }

    /// <summary>
    /// Tests that a call in parentheses, or with a null-forgiving operator, that a chain continues from is awaited
    /// through the end of the chain.
    /// </summary>
    /// <param name="statement">The statement that holds the command.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("(driver.StopAsync()).ConfigureAwait(false);")]
    [InlineData("driver.StopAsync()!.ConfigureAwait(false);")]
    [InlineData("((driver.Session.StatusAsync()!)).ConfigureAwait(false);")]
    [InlineData("(driver?.StopAsync())!.ConfigureAwait(false);")]
    public async Task ChainContinuingFromAWrappedCall_IsAwaitedAsAWhole(string statement)
    {
        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider>(CreateStatementSource(statement), referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("await " + statement, fixedText);
    }

    /// <summary>
    /// Tests that no fix is offered where the awaited result could not be used by what follows it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ConditionalChainContinuingFromAWrappedCall_OffersNoCodeFix()
    {
        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider>(CreateStatementSource("(driver.StopAsync())?.ConfigureAwait(false);"));
    }

    private static string CreateStatementSource(string statement)
    {
        return $$"""
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver driver)
                {
                    await Task.Yield();
                    {{statement}}
                }
            }
            """;
    }

    /// <summary>
    /// Tests that a call in the header of a for statement is awaited, in parentheses where the header could declare a variable.
    /// </summary>
    /// <param name="code">The code before the fix.</param>
    /// <param name="expected">The code after it.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("""for (driver.StopAsync(); driver.IsStarted;) { }""", """for (await (driver.StopAsync()); driver.IsStarted;) { }""")]
    [InlineData("""for (; driver.IsStarted; driver.StopAsync()) { }""", """for (; driver.IsStarted; await driver.StopAsync()) { }""")]
    public async Task FireAndForgetInForStatement_IsAwaited(string code, string expected)
    {
        string testCode = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            public class TestClass
            {
                public async Task TestMethod(BiDiDriver driver)
                {
                    {{code}}
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer, BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains(expected, string.Join(" ", fixedText.Split((char[]?)null, System.StringSplitOptions.RemoveEmptyEntries)));
    }
}
