// <copyright file="BiDiDriver008CodeFixProviderTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver008 code fix provider.
/// </summary>
public class BiDiDriver008CodeFixProviderTests
{
    /// <summary>
    /// Tests that the fix leaves the document's line endings alone. The fix used to format the whole
    /// root and reparse its text with every CRLF rewritten to LF, which changed every line of a CRLF
    /// document, not the few the fix touched.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_OnCarriageReturnLineFeedDocument_PreservesLineEndings()
    {
        string testCode = string.Join(
            "\r\n",
            "using WebDriverBiDi.Script;",
            string.Empty,
            "namespace TestApp",
            "{",
            "    public class TestClass",
            "    {",
            "        public void TestMethod(EvaluateResult result)",
            "        {",
            "            var success = (EvaluateResultSuccess)result;",
            "            var value = success.RealmId;",
            "        }",
            "    }",
            "}",
            string.Empty);

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(action, document);

        // The lines the fix never touched keep the endings they came in with. Reformatting and
        // reparsing the whole root used to rewrite all of them to LF.
        Assert.Contains("using WebDriverBiDi.Script;\r\n\r\nnamespace TestApp\r\n{\r\n", fixedText);
        Assert.Contains("    }\r\n}", fixedText);
    }

    /// <summary>
    /// Tests code fix for direct cast with variable declaration.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_DirectCast_AppliesPatternMatching()
    {
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = {|#0:(EvaluateResultSuccess)result|};
                        var value = success.RealmId;
                    }
                }
            }
            """;

        // Expected output: code fix converts cast to pattern matching
        string fixedCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        if (result is EvaluateResultSuccess success)
                        {
                            var value = success.RealmId;
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests code fix for 'as' cast with variable declaration.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_AsCast_AppliesPatternMatching()
    {
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = {|#0:result as EvaluateResultSuccess|};
                        if (success != null)
                        {
                            var value = success.RealmId;
                        }
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        if (result is EvaluateResultSuccess success)
                        {
                            if (success != null)
                            {
                                var value = success.RealmId;
                            }
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CodeFix_DirectCast_WithTrailingStatement_PreservesTrailingStatements()
    {
        // Exercises the i > declarationIndex + dependentStatements.Count branch in
        // ConvertCastInVariableDeclarationAsync: a statement after the dependent block
        // that does NOT reference 'success' stays outside the if block.
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = {|#0:(EvaluateResultSuccess)result|};
                        var value = success.RealmId;
                        var unrelated = 42;
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        if (result is EvaluateResultSuccess success)
                        {
                            var value = success.RealmId;
                        }
                        var unrelated = 42;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CodeFix_AsCast_WithTrailingStatement_PreservesTrailingStatements()
    {
        // Exercises the i > declarationIndex + dependentStatements.Count branch in
        // ConvertAsInVariableDeclarationAsync, plus the else { break; } path when
        // the statement after the null-check doesn't reference 'success'.
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = {|#0:result as EvaluateResultSuccess|};
                        if (success != null)
                        {
                            var value = success.RealmId;
                        }
                        var unrelated = 42;
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        if (result is EvaluateResultSuccess success)
                        {
                            if (success != null)
                            {
                                var value = success.RealmId;
                            }
                        }
                        var unrelated = 42;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CodeFix_InlineCast_WrapsInIfStatement()
    {
        // Exercises the inline-cast path in ConvertCastToPatternMatchingAsync:
        // the cast is not in a variable declaration (parent is not EqualsValueClauseSyntax),
        // so the fix generates a fresh variable name and wraps the statement in an if block.
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var value = ({|#0:(EvaluateResultSuccess)result|}).RealmId;
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        if (result is EvaluateResultSuccess success)
                        {
                            var value = success.RealmId;
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that when an 'as' expression appears in a non-variable-declaration context
    /// (e.g. directly as a method argument) the code fix returns the document unchanged —
    /// exercises the "other cases" return at line 280 of the code fix provider.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AsExpression_InMethodArgument_OffersNoCodeAction()
    {
        string testCode = """
            using WebDriverBiDi.Script;
            using System;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        // 'as' expression passed directly as an argument, not a declaration.
                        Consume({|#0:result as EvaluateResultSuccess|});
                    }

                    private static void Consume(EvaluateResultSuccess? s) { }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix converts a cast in a variable declaration when there are
    /// no dependent statements after the declaration — exercises the
    /// dependentStatements.LastOrDefault()?.GetTrailingTrivia() null branch.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastInVariableDeclaration_NoDependentStatements_AppliesFixCorrectly()
    {
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        int before = 1;
                        var success = {|#0:(EvaluateResultSuccess)result|};
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        int before = 1;
                        if (result is EvaluateResultSuccess success)
                        {
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the code fix converts an 'as' expression in a variable declaration when
    /// there are no dependent statements after the declaration — exercises the
    /// dependentStatements.LastOrDefault()?.GetTrailingTrivia() null branch for 'as'.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AsInVariableDeclaration_NoDependentStatements_AppliesFixCorrectly()
    {
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        int before = 1;
                        var success = {|#0:result as EvaluateResultSuccess|};
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        int before = 1;
                        if (result is EvaluateResultSuccess success)
                        {
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a following statement containing an identifier whose text matches the declared
    /// variable but whose symbol is a different member — here a field of the same name reached
    /// through <c>this</c> — is not treated as depending on the cast result.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_IdentifierWithMatchingTextButDifferentSymbol_IsNotADependentStatement()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    private string success = string.Empty;

                    public void TestMethod(EvaluateResult result)
                    {
                        EvaluateResultSuccess success = {|#0:(EvaluateResultSuccess)result|};

                        // Contains an identifier whose text is "success" but whose symbol is the
                        // field, not the local declared above.
                        Console.WriteLine(this.success);
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    private string success = string.Empty;

                    public void TestMethod(EvaluateResult result)
                    {
                        if (result is EvaluateResultSuccess success)
                        {
                        }

                        // Contains an identifier whose text is "success" but whose symbol is the
                        // field, not the local declared above.
                        Console.WriteLine(this.success);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0);

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            NumberOfIncrementalIterations = 1,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CodeFix_DirectCast_WithInterveningStatement_KeepsVariableInScope()
    {
        // A statement that does not reference 'success' appears between the declaration and a later
        // statement that does. The fix must move every statement through the last reference into the
        // if block so 'success' remains in scope; stopping at the first non-referencing statement
        // would strand the later reference (CS0103/CS0165).
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = {|#0:(EvaluateResultSuccess)result|};
                        var unrelated = 42;
                        var value = success.RealmId;
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        if (result is EvaluateResultSuccess success)
                        {
                            var unrelated = 42;
                            var value = success.RealmId;
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CodeFix_InlineCastInReturn_OffersNoCodeAction()
    {
        // A cast inside a return statement cannot be wrapped in an if without leaving a code path
        // that does not return a value (CS0161), so the fix leaves such casts unchanged.
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public EvaluateResultSuccess GetSuccess(EvaluateResult result)
                    {
                        return {|#0:(EvaluateResultSuccess)result|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no code action is offered for a cast in a return statement. Wrapping that statement
    /// in an <c>if</c> would leave a path that no longer returns, so the conversion declined to change
    /// anything — while still putting an item on the light-bulb menu that did nothing when chosen.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InlineCastInReturn_RegistersNoAction()
    {
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public EvaluateResultSuccess GetSuccess(EvaluateResult result)
                    {
                        return (EvaluateResultSuccess)result;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no code action is offered for an <c>as</c> expression that does not initialize a
    /// local, which is the only shape the conversion knows how to rewrite.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AsExpressionInMethodArgument_RegistersNoAction()
    {
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        Consume(result as EvaluateResultSuccess);
                    }

                    private static void Consume(EvaluateResultSuccess? s) { }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that the action is still offered for the shapes the conversion can rewrite, so the
    /// applicability gate did not turn the fix off.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastInitializingALocal_RegistersTheAction()
    {
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = (EvaluateResultSuccess)result;
                        var value = success.Result;
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);
        Assert.Equal("Use pattern matching with 'is' expression", action.Title);
    }


    /// <summary>
    /// Tests that the action is offered for an inline cast in an expression statement, which the
    /// conversion rewrites by wrapping that statement in an <c>if</c>.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InlineCastInExpressionStatement_RegistersTheAction()
    {
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        Consume((EvaluateResultSuccess)result);
                    }

                    private static void Consume(EvaluateResultSuccess s) { }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        Assert.Single(actions);
    }

    /// <summary>
    /// Tests that the action is offered for a cast nested inside a local declaration without being
    /// that local's initializer, which the conversion also rewrites by wrapping the statement.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InlineCastWithinLocalDeclaration_RegistersTheAction()
    {
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        int length = Describe((EvaluateResultSuccess)result).Length;
                    }

                    private static string Describe(EvaluateResultSuccess s) => string.Empty;
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        Assert.Single(actions);
    }


    /// <summary>
    /// Tests that no action is offered for a cast in a field initializer. It has the same
    /// declaration shape as a local, but is not a statement the conversion can wrap.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastInFieldInitializer_OffersNoCodeAction()
    {
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    private static readonly EvaluateResult Shared = null!;

                    private readonly EvaluateResultSuccess success = (EvaluateResultSuccess)Shared;
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode);
    }


    /// <summary>
    /// Tests that no action is offered for a cast in a property initializer, whose enclosing syntax is
    /// not a variable declarator at all.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastInPropertyInitializer_OffersNoCodeAction()
    {
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    private static readonly EvaluateResult Shared = null!;

                    private EvaluateResultSuccess Success { get; } = (EvaluateResultSuccess)Shared;
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that a cast nested in a declaration's initializer is rewritten by moving the declaration, and the statements that use its variable, into the pattern block — rather than wrapping the declaration alone, which would leave the later use out of scope (CS0103). A local declared by a moved statement is tracked in turn, so a later use of it moves as well; a statement using none of them stays.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_CastNestedInDeclarationInitializer_KeepsDeclaredVariableInScope()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        dynamic sink = 1;
                        string realm = ({|#0:(EvaluateResultSuccess)result|}).RealmId;
                        int alongside = 1;
                        Console.WriteLine(realm);
                        sink.Consume(alongside);
                        Console.WriteLine("done");
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        dynamic sink = 1;
                        if (result is EvaluateResultSuccess success)
                        {
                            string realm = success.RealmId;
                            int alongside = 1;
                            Console.WriteLine(realm);
                            sink.Consume(alongside);
                        }
                        Console.WriteLine("done");
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a declaration of several variables is rewritten as a nested conversion, so that no declarator is lost.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_CastInitializingOneOfSeveralDeclarators_KeepsEveryDeclarator()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        EvaluateResultSuccess first = {|#0:(EvaluateResultSuccess)result|}, second = null;
                        Console.WriteLine(second);
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        if (result is EvaluateResultSuccess success)
                        {
                            EvaluateResultSuccess first = success, second = null;
                            Console.WriteLine(second);
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast or <c>as</c> initializing a declaration placed directly in a switch section, which has no enclosing block whose statements could move, offers no action.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_DeclarationsDirectlyInSwitchSection_OfferNoCodeAction()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, int mode)
                    {
                        switch (mode)
                        {
                            case 1:
                                var success = {|#0:(EvaluateResultSuccess)result|};
                                break;
                            case 2:
                                var maybe = {|#1:result as EvaluateResultSuccess|};
                                break;
                        }
                    }
                }
            }
            """;

        
        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");
        DiagnosticResult expected1 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(1)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);
        testState.ExpectedDiagnostics.Add(expected1);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast inside an expression statement is rewritten by wrapping just that statement,
    /// which declares nothing that later statements could use.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_CastInExpressionStatement_WrapsThatStatement()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        Console.WriteLine(({|#0:(EvaluateResultSuccess)result|}).RealmId);
                        Console.WriteLine("done");
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        if (result is EvaluateResultSuccess success)
                        {
                            Console.WriteLine(success.RealmId);
                        }
                        Console.WriteLine("done");
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast initializing a for-loop variable, whose declaration is not a statement of a
    /// block, offers no action.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_CastInForInitializer_OffersNoCodeAction()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        for (var success = {|#0:(EvaluateResultSuccess)result|}; success != null; success = null)
                        {
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an <c>as</c> expression that does not directly initialize a single block-local
    /// variable — a property initializer, a for-loop initializer, one of several declarators —
    /// offers no action.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_AsExpressionsNotInitializingASingleLocal_OfferNoCodeAction()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    private static EvaluateResult result = null!;

                    public EvaluateResultSuccess? Initialized { get; } = {|#0:result as EvaluateResultSuccess|};

                    public void TestMethod()
                    {
                        for (var success = {|#1:result as EvaluateResultSuccess|}; success != null; success = null)
                        {
                        }

                        EvaluateResultSuccess? first = {|#2:result as EvaluateResultSuccess|}, second = first;
                        Console.WriteLine(second);
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        DiagnosticResult expected1 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(1)
            .WithArguments("EvaluateResultSuccess", "success");

        DiagnosticResult expected2 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(2)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);
        testState.ExpectedDiagnostics.Add(expected1);
        testState.ExpectedDiagnostics.Add(expected2);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CastFollowedByAReturnThatUsesIt_OffersNoCodeAction()
    {
        // Moving the return into the if block would leave the method with no return on the path where
        // the pattern does not match, which does not compile (CS0161).
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public RemoteValue TestMethod(EvaluateResult result)
                    {
                        var success = {|#0:(EvaluateResultSuccess)result|};
                        return success.Result;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CastFollowedByAThrowThatUsesIt_OffersNoCodeAction()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public RemoteValue TestMethod(EvaluateResult result)
                    {
                        var success = {|#0:(EvaluateResultSuccess)result|};
                        throw new InvalidOperationException(success.RealmId);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CastFollowedByAConditionalReturn_StillAppliesPatternMatching()
    {
        // The moved statement can return, but the method still returns on every path afterwards, so
        // the rewrite compiles and the fix is offered.
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public string TestMethod(EvaluateResult result, bool wanted)
                    {
                        var success = {|#0:(EvaluateResultSuccess)result|};
                        if (wanted)
                        {
                            return success.RealmId;
                        }

                        return null;
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public string TestMethod(EvaluateResult result, bool wanted)
                    {
                        if (result is EvaluateResultSuccess success)
                        {
                            if (wanted)
                            {
                                return success.RealmId;
                            }
                        }

                        return null;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AsCastWithAnExitingNullGuard_OffersNoCodeAction()
    {
        // The pattern variable is never null, so the guard would become dead code and the failing case
        // would stop returning early and fall out of the if instead.
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = {|#0:result as EvaluateResultSuccess|};
                        if (success == null)
                        {
                            return;
                        }

                        System.Console.WriteLine(success.RealmId);
                        System.Console.WriteLine("done");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AsCastWithAnIsNullGuardThatThrows_OffersNoCodeAction()
    {
        // The `is null` spelling of the same guard.
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = {|#0:result as EvaluateResultSuccess|};
                        if (success is null)
                        {
                            throw new InvalidOperationException();
                        }

                        Console.WriteLine(success.RealmId);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AsCastWithANullGuardThatFallsThrough_StillAppliesPatternMatching()
    {
        // A guard that merely wraps the work leaves the failing case doing nothing either way, which
        // is what the rewrite produces, so the fix is still offered.
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = {|#0:result as EvaluateResultSuccess|};
                        if (success != null)
                        {
                            Console.WriteLine(success.RealmId);
                        }
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        if (result is EvaluateResultSuccess success)
                        {
                            if (success != null)
                            {
                                Console.WriteLine(success.RealmId);
                            }
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AsCastWithAReversedNullGuard_OffersNoCodeAction()
    {
        // The same guard with the operands the other way round.
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = {|#0:result as EvaluateResultSuccess|};
                        if (null == success)
                        {
                            return;
                        }

                        Console.WriteLine(success.RealmId);
                        Console.WriteLine("done");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AsCastWithAnExitingGuardThatIsNotANullTest_StillAppliesPatternMatching()
    {
        // An equality test against something other than null says nothing about the conversion, so it
        // does not withhold the fix.
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, EvaluateResultSuccess other)
                    {
                        var success = {|#0:result as EvaluateResultSuccess|};
                        if (success == other)
                        {
                            return;
                        }

                        Console.WriteLine(success.RealmId);
                        Console.WriteLine("done");
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, EvaluateResultSuccess other)
                    {
                        if (result is EvaluateResultSuccess success)
                        {
                            if (success == other)
                            {
                                return;
                            }

                            Console.WriteLine(success.RealmId);
                        }
                        Console.WriteLine("done");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no code action is offered for a cast whose operand is a lambda parameter. The pattern
    /// is hoisted to the enclosing statement, where the parameter is not in scope, so the rewrite
    /// <c>if (r is EvaluateResultSuccess success) { ... Select(r => success.Result) ... }</c> would not
    /// compile.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastOfLambdaParameterInExpressionLambda_RegistersNoAction()
    {
        string testCode = """
            using System.Collections.Generic;
            using System.Linq;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(List<EvaluateResult> results)
                    {
                        var values = results.Select(r => ((EvaluateResultSuccess)r).Result).ToList();
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that a cast inside a statement lambda is still converted, within the lambda's own block:
    /// the operand is the lambda parameter, but the statement holding the cast is inside the lambda,
    /// so the parameter is in scope where the pattern is placed.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastOfLambdaParameterInStatementLambda_ConvertsWithinLambdaBlock()
    {
        string testCode = """
            using System.Collections.Generic;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(List<EvaluateResult> results)
                    {
                        results.ForEach(r =>
                        {
                            var success = (EvaluateResultSuccess)r;
                            Consume(success.RealmId);
                        });
                    }

                    private static void Consume(string value) { }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(action, document);
        Assert.Contains("if (r is EvaluateResultSuccess success)", fixedText);
        Assert.Contains("Consume(success.RealmId);", fixedText);
        Assert.DoesNotContain("(EvaluateResultSuccess)r", fixedText);
    }

    /// <summary>
    /// Tests that an identifier in the operand that binds to no symbol (a member of a dynamic receiver,
    /// converted to the base type so that the cast is one the rule reports) is skipped by the scope check
    /// rather than tripping it, so the fix is still offered.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastOfDynamicMemberAccess_StillConverts()
    {
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(dynamic holder)
                    {
                        Consume(((EvaluateResultSuccess)(EvaluateResult)holder.Result).RealmId);
                    }

                    private static void Consume(string value) { }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(action, document);
        Assert.Contains("if ((EvaluateResult)holder.Result is EvaluateResultSuccess success)", fixedText);
    }

    /// <summary>
    /// Tests that the pattern variable the fix introduces does not collide with a name already in use:
    /// a parameter, a local, a foreach variable, or a pattern variable declared elsewhere in the member.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task IntroducedPatternVariable_AvoidsNamesAlreadyInUse()
    {
        string testCode = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, string success)
                    {
                        int success1 = 0;
                        foreach (int success2 in new int[0])
                        {
                        }

                        if (result is EvaluateResultSuccess success3)
                        {
                        }

                        Consume(((EvaluateResultSuccess)result).RealmId);
                    }

                    private static void Consume(string value) { }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(action, document);
        Assert.Contains("if (result is EvaluateResultSuccess success4)", fixedText);
        Assert.Contains("Consume(success4.RealmId);", fixedText);
    }

    /// <summary>
    /// Tests that no fix is offered where wrapping would change what the code does for the failing case or stop it
    /// compiling: an <c>as</c> result tested for null, read through a conditional access or coalesced, and a cast whose
    /// statement assigns a local read after it.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("var success = result as EvaluateResultSuccess; if (success is null) { Console.WriteLine(\"failed\"); } else { Console.WriteLine(success.Result); }")]
    [InlineData("var success = result as EvaluateResultSuccess; if (success != null) { Console.WriteLine(success.Result); } else { Console.WriteLine(\"failed\"); }")]
    [InlineData("var success = result as EvaluateResultSuccess; bool failed = success is null; Console.WriteLine(failed);")]
    [InlineData("var success = result as EvaluateResultSuccess; if (success is not null) { Console.WriteLine(success.Result); } else { Console.WriteLine(\"failed\"); }")]
    [InlineData("var success = result as EvaluateResultSuccess; Console.WriteLine(success?.Result?.ToString() ?? \"failed\");")]
    [InlineData("var success = result as EvaluateResultSuccess; RemoteValue value = success ?? throw new InvalidOperationException();")]
    [InlineData("RemoteValue value; value = ((EvaluateResultSuccess)result).Result; Console.WriteLine(value);")]
    [InlineData("var success = result as EvaluateResultSuccess; if (success is { }) { Console.WriteLine(success.Result); } else { Console.WriteLine(\"failed\"); }")]
    [InlineData("var success = result as EvaluateResultSuccess; if (success is not { } present) { Console.WriteLine(\"failed\"); return; } Console.WriteLine(present.Result);")]
    [InlineData("var success = result as EvaluateResultSuccess; if (success is not EvaluateResultSuccess present) { Console.WriteLine(\"failed\"); return; } Console.WriteLine(present.Result);")]
    [InlineData("var success = result as EvaluateResultSuccess; if (success is (null)) { Console.WriteLine(\"failed\"); }")]
    [InlineData("var success = result as EvaluateResultSuccess; if (success is null or { RealmId: null }) { Console.WriteLine(\"failed\"); }")]
    [InlineData("var success = result as EvaluateResultSuccess; if (success is object) { Console.WriteLine(success.Result); } else { Console.WriteLine(\"failed\"); }")]
    [InlineData("var success = result as EvaluateResultSuccess; if (success is { RealmId: var id }) { Console.WriteLine(id); } else { Console.WriteLine(\"failed\"); }")]
    [InlineData("var success = result as EvaluateResultSuccess; if (success == default) { Console.WriteLine(\"failed\"); }")]
    [InlineData("var success = result as EvaluateResultSuccess; if (null == success) { Console.WriteLine(\"failed\"); }")]
    [InlineData("var success = result as EvaluateResultSuccess; if (success is not EvaluateResultSuccess) { Console.WriteLine(\"failed\"); }")]
    [InlineData("var success = result as EvaluateResultSuccess; if (ReferenceEquals(success, null)) { Console.WriteLine(\"failed\"); }")]
    [InlineData("var success = result as EvaluateResultSuccess; switch (success) { case null: Console.WriteLine(\"failed\"); break; default: Console.WriteLine(success.Result); break; }")]
    [InlineData("var success = result as EvaluateResultSuccess; Console.WriteLine(success switch { null => \"failed\", _ => success.RealmId });")]
    public async Task CodeFix_WhereWrappingChangesTheFailingCase_NotOffered(string statements)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        {{statements}}
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that the fix is offered where a null test of the variable only wraps what is done with it.
    /// </summary>
    /// <param name="test">The test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("success != null")]
    [InlineData("default != success")]
    [InlineData("success is not null")]
    [InlineData("success is { }")]
    [InlineData("success is not (null)")]
    [InlineData("success is not (null or { RealmId: null })")]
    [InlineData("success is object")]
    [InlineData("success is EvaluateResultSuccess present")]
    public async Task CodeFix_WhereANullTestOnlyWrapsTheWork_Offered(string test)
    {
        string statements = $"var success = result as EvaluateResultSuccess; if ({test}) {{ Console.WriteLine(success.Result); }}";
        Assert.Single((await GetActionsForOrderTestAsync(statements)).Actions);
    }

    /// <summary>
    /// Tests that the fix is offered only where testing the operand ahead of the statement cannot give another result
    /// than reading it where the cast is written.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <param name="isOffered">Whether the fix is offered.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Use(Next(), (EvaluateResultSuccess)Get());", false)]
    [InlineData("Use(new object().GetHashCode(), (EvaluateResultSuccess)results[0]);", false)]
    [InlineData("Use(index++, (EvaluateResultSuccess)results[index]);", false)]
    [InlineData("Use(--index, (EvaluateResultSuccess)results[index]);", false)]
    [InlineData("Use(index = 1, (EvaluateResultSuccess)results[index]);", false)]
    [InlineData("Use(Replace(ref result), (EvaluateResultSuccess)result);", false)]
    [InlineData("Use(this.Change(), (EvaluateResultSuccess)this.current);", false)]
    [InlineData("Use(this.count, (EvaluateResultSuccess)this.Load());", false)]
    [InlineData("Use(index, (EvaluateResultSuccess)results[index++]);", false)]
    [InlineData("Compare(await GetAsync(1), (EvaluateResultSuccess)await GetAsync(2));", false)]
    [InlineData("int first = Next(), second = ((EvaluateResultSuccess)Get()).RealmId.Length;", false)]
    [InlineData("Use(result is null ? throw new Exception() : 1, (EvaluateResultSuccess)result);", false)]
    [InlineData("Use(Next(), (EvaluateResultSuccess)result);", true)]
    [InlineData("Use(index, (EvaluateResultSuccess)results[index]);", true)]
    [InlineData("Use(1, (EvaluateResultSuccess)Get());", true)]
    [InlineData("this.count = ((EvaluateResultSuccess)this.Load()).RealmId.Length;", true)]
    [InlineData("holder.count = ((EvaluateResultSuccess)Get()).RealmId.Length;", true)]
    [InlineData("results[index++] = (EvaluateResultSuccess)results[index];", false)]
    [InlineData("results[0] = (EvaluateResultSuccess)results[index];", true)]
    public async Task CodeFix_IsOfferedOnlyWhereTheOrderOfEvaluationDoesNotMatter(string statements, bool isOffered)
    {
        AnalyzerTestHelpers.CodeActionsResult result = await GetActionsForOrderTestAsync(statements);
        Assert.Equal(isOffered ? 1 : 0, result.Actions.Count);
    }

    /// <summary>
    /// Tests that the fix is not offered where a <c>using</c> declaration holds the cast, whose resource would be
    /// disposed ahead of the statements after it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_ForUsingDeclarationHoldingTheCast_NotOffered()
    {
        Assert.Empty((await GetActionsForOrderTestAsync("using IDisposable scope = Begin(((EvaluateResultSuccess)result).RealmId); Next();")).Actions);
    }

    private static async Task<AnalyzerTestHelpers.CodeActionsResult> GetActionsForOrderTestAsync(string statements)
    {
        string testCode = $$"""
            using System;
            using System.IO;
            using System.Threading.Tasks;
            using WebDriverBiDi.Script;

            public class TestClass
            {
                private EvaluateResult current;
                private int count;

                public async Task TestMethod(EvaluateResult result, EvaluateResult[] results, int index, TestClass holder)
                {
                    await Task.Yield();
                    {{statements}}
                }

                private static int Next() => 1;

                private static EvaluateResult Get() => null;

                private static int Replace(ref EvaluateResult result) => 1;

                private static Task<EvaluateResult> GetAsync(int value) => Task.FromResult<EvaluateResult>(null);

                private static void Use(int value, EvaluateResultSuccess success) { }

                private static void Compare(EvaluateResult first, EvaluateResult second) { }

                private static IDisposable Begin(string name) => new MemoryStream();

                private int Change()
                {
                    this.current = null;
                    return this.count;
                }

                private EvaluateResult Load()
                {
                    this.count++;
                    return this.current;
                }
            }
            """;
        AnalyzerTestHelpers.CodeActionsResult result = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        Assert.Empty((await result.Document.GetSemanticModelAsync(TestContext.Current.CancellationToken))!.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return result;
    }

    [Fact]
    public async Task CodeFix_InUnbracedIfWithElse_KeepsTheElseOnTheOuterIf()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, bool flag)
                    {
                        if (flag)
                            Console.WriteLine({|#0:(EvaluateResultSuccess)result|});
                        else
                            Console.WriteLine("skipped");
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, bool flag)
                    {
                        if (flag)
                        {
                            if (result is EvaluateResultSuccess success)
                            {
                                Console.WriteLine(success);
                            }
                        }
                        else
                            Console.WriteLine("skipped");
                    }
                }
            }
            """;

        await VerifyFixAsync(testCode, fixedCode);
    }

    [Fact]
    public async Task CodeFix_KeepsEveryCommentOnce()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        // before the cast
                        var success = {|#0:(EvaluateResultSuccess)result|}; // after the cast
                        // before the use
                        Console.WriteLine(success.Result); // after the use
                        Console.WriteLine("done");
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        // before the cast
                        if (result is EvaluateResultSuccess success) // after the cast
                        {
                            // before the use
                            Console.WriteLine(success.Result); // after the use
                        }
                        Console.WriteLine("done");
                    }
                }
            }
            """;

        await VerifyFixAsync(testCode, fixedCode);
    }

    private static async Task VerifyFixAsync(string testCode, string fixedCode)
    {
        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("EvaluateResultSuccess", "success"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CodeFix_WritingOnlyAParameterOrALocalOfItsOwn_WrapsTheStatement()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, RemoteValue? last)
                    {
                        last = ({|#0:(EvaluateResultSuccess)result|}).Result;
                        Console.WriteLine(({|#1:(EvaluateResultSuccess)result|}).Result is { } value ? value : null);
                        var guarded = {|#2:result as EvaluateResultSuccess|};
                        if (guarded is not null)
                        {
                            Console.WriteLine(guarded.Result);
                        }
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, RemoteValue? last)
                    {
                        if (result is EvaluateResultSuccess success)
                        {
                            last = success.Result;
                        }
                        if (result is EvaluateResultSuccess success1)
                        {
                            Console.WriteLine(success1.Result is { } value ? value : null);
                        }
                        if (result is EvaluateResultSuccess guarded)
                        {
                            if (guarded is not null)
                            {
                                Console.WriteLine(guarded.Result);
                            }
                        }
                    }
                }
            }
            """;

        // Fix All applies the fixes one after another too, so the second sees the first's pattern variable.
        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
            BatchFixedCode = fixedCode,
        };
        for (int location = 0; location < 3; location++)
        {
            testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(location).WithArguments("EvaluateResultSuccess", "success"));
        }

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }


    /// <summary>
    /// Tests that no fix is offered where moving statements into the <c>if</c> block would stop the code compiling or
    /// change what it does: a local function or a label left out of scope, a variable left unassigned, a local whose
    /// type would narrow, and a <c>using</c> declaration that would dispose earlier.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("var success = (EvaluateResultSuccess)result; void Local() { Console.WriteLine(); } Console.WriteLine(success); Local();")]
    [InlineData("var success = (EvaluateResultSuccess)result; again: Console.WriteLine(success); if (DateTime.Now.Ticks == 0) { goto again; }")]
    [InlineData("string text; var success = (EvaluateResultSuccess)result; text = success.ToString(); Console.WriteLine(text);")]
    [InlineData("EvaluateResult success = (EvaluateResultSuccess)result; Console.WriteLine(success); success = result; Console.WriteLine(success);")]
    [InlineData("var success = (EvaluateResultSuccess)result; using var scope = new System.IO.MemoryStream(); Console.WriteLine(success); Console.WriteLine(scope.Length);")]
    public async Task CodeFix_WhereMovingStatementsBreaksOrChangesTheCode_NotOffered(string statements)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        {{statements}}
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered for a cast its statement evaluates only on some paths, or only when a delegate is
    /// invoked: guarding the whole statement would skip it where it used to run to completion.
    /// </summary>
    /// <param name="statement">The statement holding the cast.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Console.WriteLine(flag ? ((EvaluateResultSuccess)result).Result : null);")]
    [InlineData("Console.WriteLine(flag && ((EvaluateResultSuccess)result).Result != null);")]
    [InlineData("Console.WriteLine(flag || ((EvaluateResultSuccess)result).Result != null);")]
    [InlineData("Console.WriteLine(text ?? ((EvaluateResultSuccess)result).RealmId);")]
    [InlineData("Console.WriteLine(text?.Insert(0, ((EvaluateResultSuccess)result).RealmId));")]
    [InlineData("Console.WriteLine(flag switch { true => ((EvaluateResultSuccess)result).RealmId, false => text });")]
    [InlineData("Console.WriteLine((from item in new[] { 1 } select ((EvaluateResultSuccess)result).RealmId).Count());")]
    [InlineData("Action log = () => Console.WriteLine(((EvaluateResultSuccess)result).RealmId);")]
    [InlineData("this.cached ??= ((EvaluateResultSuccess)result).RealmId;")]
    public async Task CodeFix_ForCastEvaluatedConditionally_NotOffered(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Linq;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    private string? cached;

                    public void TestMethod(EvaluateResult result, bool flag, string? text)
                    {
                        {{statement}}
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that a cast its statement always evaluates is still converted when it sits beside a conditional
    /// construct rather than inside its conditional part.
    /// </summary>
    /// <param name="statement">The statement holding the cast.</param>
    /// <param name="expected">The statement expected inside the generated <c>if</c> block.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Console.WriteLine(((EvaluateResultSuccess)result).RealmId == null ? 1 : 2);", "Console.WriteLine(success.RealmId == null ? 1 : 2);")]
    [InlineData("Console.WriteLine(((EvaluateResultSuccess)result).RealmId?.Length);", "Console.WriteLine(success.RealmId?.Length);")]
    [InlineData("Console.WriteLine(text + ((EvaluateResultSuccess)result).RealmId);", "Console.WriteLine(text + success.RealmId);")]
    public async Task CodeFix_ForCastBesideAConditionalConstruct_StillWraps(string statement, string expected)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, string? text)
                    {
                        {{statement}}
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);
        CodeAction action = Assert.Single(actions);
        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(action, document);
        Assert.Contains("if (result is EvaluateResultSuccess success)", fixedText);
        Assert.Contains(expected, fixedText);
    }

    /// <summary>
    /// Tests that a statement which uses only a local declared before the cast stays outside the <c>if</c> block.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_StatementUsingOnlyAnEarlierLocal_StaysOutsideTheBlock()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        int count = 0;
                        var success = {|#0:(EvaluateResultSuccess)result|};
                        Console.WriteLine(success);
                        Console.WriteLine("unrelated");
                        Console.WriteLine(count);
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        int count = 0;
                        if (result is EvaluateResultSuccess success)
                        {
                            Console.WriteLine(success);
                        }
                        Console.WriteLine("unrelated");
                        Console.WriteLine(count);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that the inserted <c>if</c> is wrapped in braces when an <c>else</c> further out would otherwise attach to
    /// it, and only then.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_InUnbracedBodiesBeforeAnElse_KeepsTheElseOnItsIf()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, List<EvaluateResult> results, bool flag, bool other)
                    {
                        if (flag)
                            foreach (EvaluateResult each in results)
                                Console.WriteLine({|#0:(EvaluateResultSuccess)each|});
                        else
                            Console.WriteLine("skipped");

                        if (flag)
                            if (other)
                                Console.WriteLine("other");
                            else
                                Console.WriteLine({|#1:(EvaluateResultSuccess)result|});
                        else
                            Console.WriteLine("skipped");

                        if (flag)
                            Console.WriteLine("flag");
                        else
                            Console.WriteLine({|#2:(EvaluateResultSuccess)result|});
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Collections.Generic;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, List<EvaluateResult> results, bool flag, bool other)
                    {
                        if (flag)
                            foreach (EvaluateResult each in results)
                            {
                                if (each is EvaluateResultSuccess success)
                                {
                                    Console.WriteLine(success);
                                }
                            }
                        else
                            Console.WriteLine("skipped");

                        if (flag)
                            if (other)
                                Console.WriteLine("other");
                            else
                            {
                                if (result is EvaluateResultSuccess success1)
                                {
                                    Console.WriteLine(success1);
                                }
                            }
                        else
                            Console.WriteLine("skipped");

                        if (flag)
                            Console.WriteLine("flag");
                        else
                            if (result is EvaluateResultSuccess success2)
                            {
                                Console.WriteLine(success2);
                            }
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        for (int location = 0; location < 3; location++)
        {
            testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
                .WithLocation(location)
                .WithArguments("EvaluateResultSuccess", "success"));
        }

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a parenthesized cast is replaced together with its parentheses, which a null-forgiving operator
    /// after them would turn into a cast.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <param name="expected">Text the fixed code must contain.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Console.WriteLine(((EvaluateResultSuccess)result)!.RealmId);", "Console.WriteLine(success!.RealmId);")]
    [InlineData("EvaluateResultSuccess value = ((EvaluateResultSuccess)result)!; Console.WriteLine(value);", "EvaluateResultSuccess value = success!;")]
    [InlineData("Console.WriteLine((((EvaluateResultSuccess)result)).RealmId);", "Console.WriteLine(success.RealmId);")]
    public async Task ConversionUnderNullForgivingOperator_IsReplacedWithItsParentheses(string statement, string expected)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi.Script;

            public class TestClass
            {
                public void TestMethod(EvaluateResult result)
                {
                    {{statement}}
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains(expected, fixedText);
    }

    /// <summary>
    /// Tests that no fix is offered where replacing the conversion would delete a comment.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("EvaluateResultSuccess success = /* why */ (EvaluateResultSuccess)result; Console.WriteLine(success);")]
    [InlineData("EvaluateResultSuccess success /* why */ = (EvaluateResultSuccess)result; Console.WriteLine(success);")]
    [InlineData("Console.WriteLine((/* why */ (EvaluateResultSuccess)result).RealmId);")]
    public async Task CommentTheFixWouldDelete_OffersNoCodeFix(string statement)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi.Script;

            public class TestClass
            {
                public void TestMethod(EvaluateResult result)
                {
                    {{statement}}
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that a cast in the left operand of a short-circuiting operator, which is always evaluated, is converted.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastInTheLeftOperandOfAnAnd_IsConverted()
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
                public void Run(EvaluateResult result, bool flag)
                {
                    bool matches = ((EvaluateResultSuccess)result).RealmId == "a" && flag;
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("if (result is EvaluateResultSuccess success)", fixedText);
        Assert.Contains("success.RealmId == \"a\" && flag;", fixedText);
    }

    /// <summary>
    /// Tests that code for a null value of another variable does not prevent the fix of an as conversion.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AsConversionFollowedByANullTestOfAnotherVariable_IsConverted()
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
                public void Run(EvaluateResult result, string other)
                {
                    EvaluateResultSuccess success = result as EvaluateResultSuccess;
                    if (other == null)
                    {
                        return;
                    }

                    Console.WriteLine(success.RealmId);
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("if (result is EvaluateResultSuccess success)", fixedText);
    }

    /// <summary>
    /// Tests that a null test after a cast, which throws rather than yielding null for the wrong type, does not
    /// prevent the fix.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastFollowedByANullTestOfItsVariable_IsConverted()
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
                public void Run(EvaluateResult result)
                {
                    EvaluateResultSuccess success = (EvaluateResultSuccess)result;
                    if (success == null)
                    {
                        return;
                    }

                    Console.WriteLine(success.RealmId);
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("if (result is EvaluateResultSuccess success)", fixedText);
    }

    /// <summary>
    /// Tests that a comment after a declaration that moves into the block goes with it, and is not repeated after the
    /// condition.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CommentAfterADeclarationThatMovesIntoTheBlock_IsKeptOnce()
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
                public void Run(EvaluateResult result)
                {
                    string realm = ((EvaluateResultSuccess)result).RealmId; // the realm
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("RealmId; // the realm", fixedText);
        Assert.Equal(2, fixedText.Split("// the realm").Length);
    }

    /// <summary>
    /// Tests that the pattern variable takes no name that a nested block or a lambda later in the member declares.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("if (result != null) { string success = string.Empty; Console.WriteLine(success); }")]
    [InlineData("Action<string> write = success => Console.WriteLine(success);")]
    [InlineData("void Write(string success) => Console.WriteLine(success);")]
    public async Task NameOfThePatternVariable_AvoidsNamesDeclaredLaterInTheMember(string statement)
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
                public void Run(EvaluateResult result)
                {
                    Console.WriteLine(((EvaluateResultSuccess)result).RealmId);
                    {{statement}}
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("result is EvaluateResultSuccess success1", fixedText);
    }

    /// <summary>
    /// Tests that a local whose name is a keyword keeps its escape as the pattern variable.
    /// </summary>
    /// <param name="code">The code before the fix.</param>
    /// <param name="expected">The code after it.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("""var @event = (EvaluateResultSuccess)result; Console.WriteLine(@event.Result);""", """if (result is EvaluateResultSuccess @event) { Console.WriteLine(@event.Result); }""")]
    [InlineData("""var @event = result as EvaluateResultSuccess; Console.WriteLine(@event.Result);""", """if (result is EvaluateResultSuccess @event) { Console.WriteLine(@event.Result); }""")]
    public async Task CodeFix_EscapedLocalName_IsKept(string code, string expected)
    {
        string testCode = $$"""
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Script;

            public class TestClass
            {
                public void TestMethod(EvaluateResult result)
                {
                    {{code}}
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains(expected, string.Join(" ", fixedText.Split((char[]?)null, System.StringSplitOptions.RemoveEmptyEntries)));
    }

    /// <summary>
    /// Tests that no fix is offered when the variable is given to a call that checks it for null, which the pattern would skip.
    /// </summary>
    /// <param name="statements">The statements after the conversion.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("ArgumentNullException.ThrowIfNull(success);")]
    [InlineData("Check.NotNull(success);")]
    [InlineData("Check.That(success, Check.Null);")]
    [InlineData("success.Should().NotBeNull();")]
    public async Task AsConversionFollowedByANullGuard_OffersNoCodeFix(string statements)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi.Script;

            public static class Check
            {
                public static object Not => new();

                public static object Null => new();

                public static void NotNull(object? value) => ArgumentNullException.ThrowIfNull(value);

                public static void That(object? value, object expectation) => NotNull(value);

                public static void Use(object? value) => Console.WriteLine(value);

                public static Assertion Should(this EvaluateResultSuccess? value) => new(value);
            }

            public class Assertion(object? value)
            {
                public void NotBeNull() => Check.NotNull(value);
            }

            public class TestClass
            {
                public void TestMethod(EvaluateResult result, string? text)
                {
                    EvaluateResultSuccess? success = result as EvaluateResultSuccess;
                    {{statements}}
                    Console.WriteLine(success!.Result);
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that a call that checks nothing, or checks something else, does not stop the fix.
    /// </summary>
    /// <param name="statements">The statements after the conversion.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Check.Use(success);")]
    [InlineData("Check.NotNull(text);")]
    [InlineData("Check.NotNull(success.Result);")]
    public async Task AsConversionFollowedByAnotherCall_IsConverted(string statements)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi.Script;

            public static class Check
            {
                public static object Not => new();

                public static object Null => new();

                public static void NotNull(object? value) => ArgumentNullException.ThrowIfNull(value);

                public static void That(object? value, object expectation) => NotNull(value);

                public static void Use(object? value) => Console.WriteLine(value);

                public static Assertion Should(this EvaluateResultSuccess? value) => new(value);
            }

            public class Assertion(object? value)
            {
                public void NotBeNull() => Check.NotNull(value);
            }

            public class TestClass
            {
                public void TestMethod(EvaluateResult result, string? text)
                {
                    EvaluateResultSuccess? success = result as EvaluateResultSuccess;
                    {{statements}}
                    Console.WriteLine(success!.Result);
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        string fixedText = await AnalyzerTestHelpers.ApplyCodeActionAsync(Assert.Single(actions), document);
        Assert.Contains("if (result is EvaluateResultSuccess success)", fixedText);
    }
}
