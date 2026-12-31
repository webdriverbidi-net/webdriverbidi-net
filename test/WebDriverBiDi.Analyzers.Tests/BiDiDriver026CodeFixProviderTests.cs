// <copyright file="BiDiDriver026CodeFixProviderTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver026 code fix provider.
/// </summary>
public class BiDiDriver026CodeFixProviderTests
{
    [Fact]
    public async Task CodeFix_ChangesTypeArgumentToCommandResultType()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public record WrongResult : CommandResult
                {
                }

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.ExecuteCommandAsync<{|#0:WrongResult|}>(new StatusCommandParameters());
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public record WrongResult : CommandResult
                {
                }

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.ExecuteCommandAsync<StatusCommandResult>(new StatusCommandParameters());
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WrongResult", "StatusCommandResult");

        RealAssemblyCodeFixTest<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer, BiDiDriver026_ExecuteCommandResultTypeMismatchCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            CodeActionEquivalenceKey = "ChangeExecuteCommandTypeArgument",
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CodeFix_RemovesExplicitTypeArgument()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public record WrongResult : CommandResult
                {
                }

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.ExecuteCommandAsync<{|#0:WrongResult|}>(new StatusCommandParameters());
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public record WrongResult : CommandResult
                {
                }

                public class TestClass
                {
                    public async Task TestMethod(BiDiDriver driver)
                    {
                        await driver.ExecuteCommandAsync(new StatusCommandParameters());
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer.DiagnosticId,
            DiagnosticSeverity.Error)
            .WithLocation(0)
            .WithArguments("WrongResult", "StatusCommandResult");

        RealAssemblyCodeFixTest<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer, BiDiDriver026_ExecuteCommandResultTypeMismatchCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            CodeActionEquivalenceKey = "RemoveExecuteCommandTypeArgument",
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CodeFix_ChangesTypeArgumentOnImplicitThisAndConditionalReceiver()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public record WrongResult : CommandResult
                {
                }

                public class CustomDriver : BiDiDriver
                {
                    public async Task CheckAsync(BiDiDriver? other)
                    {
                        await ExecuteCommandAsync<{|#0:WrongResult|}>(new StatusCommandParameters());
                        _ = other?.ExecuteCommandAsync<{|#1:WrongResult|}>(new StatusCommandParameters());
                    }
                }
            }
            """;

        string fixedCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public record WrongResult : CommandResult
                {
                }

                public class CustomDriver : BiDiDriver
                {
                    public async Task CheckAsync(BiDiDriver? other)
                    {
                        await ExecuteCommandAsync<StatusCommandResult>(new StatusCommandParameters());
                        _ = other?.ExecuteCommandAsync<StatusCommandResult>(new StatusCommandParameters());
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer, BiDiDriver026_ExecuteCommandResultTypeMismatchCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            CodeActionEquivalenceKey = "ChangeExecuteCommandTypeArgument",
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(0).WithArguments("WrongResult", "StatusCommandResult"));
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer.DiagnosticId, DiagnosticSeverity.Error).WithLocation(1).WithArguments("WrongResult", "StatusCommandResult"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no fix is offered when the code uses the result as the mismatched type, which would not compile with
    /// the command's result type.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <summary>
    /// Tests that both fixes are offered for a method written in parentheses.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_ChangesTypeArgumentOfParenthesizedMethod()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            public record WrongResult : CommandResult
            {
            }

            public class TestDriver : BiDiDriver
            {
                public async Task TestMethod()
                {
                    await (this.ExecuteCommandAsync<WrongResult>)(new StatusCommandParameters());
                }
            }
            """;

        AnalyzerTestHelpers.CodeActionsResult result = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer, BiDiDriver026_ExecuteCommandResultTypeMismatchCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        Assert.Equal(2, result.Actions.Count);
        Assert.Equal(testCode.Replace("<WrongResult>", "<StatusCommandResult>"), await AnalyzerTestHelpers.ApplyCodeActionAsync(result.Actions[0], result.Document));
        Assert.Equal(testCode.Replace("<WrongResult>", string.Empty), await AnalyzerTestHelpers.ApplyCodeActionAsync(result.Actions[1], result.Document));
    }

    [Fact]
    public async Task CodeFix_NotOfferedWhenTheResultIsUsedAsTheMismatchedType()
    {
        string testCode = """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            namespace TestApp
            {
                public record WrongResult : CommandResult
                {
                }

                public class TestClass
                {
                    public async Task<WrongResult> TestMethod(BiDiDriver driver)
                    {
                        WrongResult result = await driver.ExecuteCommandAsync<WrongResult>(new StatusCommandParameters());
                        return result;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver026_ExecuteCommandResultTypeMismatchAnalyzer, BiDiDriver026_ExecuteCommandResultTypeMismatchCodeFixProvider>(testCode);
    }
}
