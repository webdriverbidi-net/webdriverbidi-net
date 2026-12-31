// <copyright file="BiDiDriver008AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver008 analyzer that detects unsafe EvaluateResult casts.
/// </summary>
public class BiDiDriver008AnalyzerTests
{
    /// <summary>
    /// Tests that direct cast to EvaluateResultSuccess reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EvaluateResult_DirectCast_ReportsWarning()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = {|#0:(EvaluateResultSuccess)result|};
                        var title = success.Result;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that 'as' cast to EvaluateResultSuccess reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EvaluateResult_AsCast_ReportsWarning()
    {
        string test = """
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
                            var title = success.Result;
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that pattern matching with 'is' does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EvaluateResult_PatternMatching_NoDiagnostic()
    {
        string test = """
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
                            var title = success.Result;
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that direct cast to EvaluateResultException reports a warning.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EvaluateResult_CastToException_ReportsWarning()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var exception = {|#0:(EvaluateResultException)result|};
                        var details = exception.ExceptionDetails;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultException", "exception");

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that cast inside try-catch does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EvaluateResult_CastInTryCatch_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        try
                        {
                            var success = (EvaluateResultSuccess)result;
                            var title = success.Result;
                        }
                        catch (InvalidCastException)
                        {
                            // Handle exception case
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that casts to non-EvaluateResult derived types do not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_ToNonEvaluateResultDerivedType_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(CommandResult result)
                    {
                        // Target GetRealmsCommandResult is a CommandResult, not an EvaluateResult subtype.
                        var other = (GetRealmsCommandResult)result;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that casts from non-EvaluateResult types do not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_FromNonEvaluateResultType_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(GetRealmsCommandResult result)
                    {
                        // The immediate operand of the cast is typed CommandResult, not EvaluateResult.
                        var success = (EvaluateResultSuccess)(CommandResult)result;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that cast inside local function statements are detected.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_InsideLocalFunction_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        void ProcessResult()
                        {
                            try
                            {
                                var success = (EvaluateResultSuccess)result;
                                var title = success.Result;
                            }
                            catch (InvalidCastException)
                            {
                                // Handle exception case
                            }
                        }

                        ProcessResult();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that 'as' cast with null check is still flagged as warning to encourage pattern matching.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AsCast_WithNullCheck_StillReportsWarning()
    {
        string test = """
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
                            var title = success.Result;
                        }
                        else
                        {
                            // Handle failure case
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that non-invocation member access is not analyzed for casts.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonCast_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var type = result.GetType();
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that direct cast with variable declaration triggers the analyzer.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DirectCast_WithVariableDeclaration_ReportsWarning()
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
                        var success = {|#0:(EvaluateResultSuccess)result|};
                        var title = success.Result.Type;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that 'as' cast with variable declaration triggers the analyzer.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AsCast_WithVariableDeclaration_ReportsWarning()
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
                        var success = {|#0:result as EvaluateResultSuccess|};
                        if (success != null)
                        {
                            var title = success.Result.Type;
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that cast to EvaluateResultException triggers the analyzer.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DirectCast_ToException_ReportsWarning()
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
                        var exception = {|#0:(EvaluateResultException)result|};
                        var text = exception.ExceptionDetails.Text;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultException", "exception");

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that cast with multiple dependent statements triggers the analyzer.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DirectCast_WithMultipleDependentStatements_ReportsWarning()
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
                        var success = {|#0:(EvaluateResultSuccess)result|};
                        var value = success.Result.Type;
                        var realm = success.RealmId;
                        Console.WriteLine(value);
                        Console.WriteLine(realm);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests SupportedDiagnostics property.
    /// </summary>
    [Fact]
    public void SupportedDiagnostics_ContainsBIDI008()
    {
        BiDiDriver008_UnsafeEvaluateResultCastAnalyzer analyzer = new();
        System.Collections.Immutable.ImmutableArray<Microsoft.CodeAnalysis.DiagnosticDescriptor> diagnostics = analyzer.SupportedDiagnostics;

        Assert.Single(diagnostics);
        Assert.Equal(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, diagnostics[0].Id);
    }

    /// <summary>
    /// Tests that cast with unresolved target type is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DirectCast_UnresolvedTargetType_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = ({|CS0246:UnknownType|})result;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that cast from unresolved expression type is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DirectCast_UnresolvedExpressionType_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var success = (EvaluateResultSuccess){|CS0103:unknownVariable|};
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that 'as' cast with unresolved target type is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AsCast_UnresolvedTargetType_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = result as {|CS0246:UnknownType|};
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that 'as' cast from unresolved expression type is handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AsCast_UnresolvedExpressionType_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var success = {|CS0103:unknownVariable|} as EvaluateResultSuccess;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests GetFixAllProvider property.
    /// </summary>
    [Fact]
    public void GetFixAllProvider_ReturnsSequentialFixer()
    {
        BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider provider = new();
        Microsoft.CodeAnalysis.CodeFixes.FixAllProvider fixAllProvider = provider.GetFixAllProvider();

        Assert.NotNull(fixAllProvider);
        Assert.NotEqual(Microsoft.CodeAnalysis.CodeFixes.WellKnownFixAllProviders.BatchFixer, fixAllProvider);
    }

    /// <summary>
    /// Tests FixableDiagnosticIds property.
    /// </summary>
    [Fact]
    public void FixableDiagnosticIds_ContainsBIDI008()
    {
        BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider provider = new();
        System.Collections.Immutable.ImmutableArray<string> ids = provider.FixableDiagnosticIds;

        Assert.Single(ids);
        Assert.Equal(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, ids[0]);
    }

    /// <summary>
    /// Tests that a cast to an unresolvable type does not report a diagnostic —
    /// exercises targetType == null guard in AnalyzeCastExpression (line 62).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastExpression_WithUnresolvableTargetType_DoesNotReportDiagnostic()
    {
        string test = """
            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(object value)
                    {
                        var x = ({|CS0246:NonExistentType|})value;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an 'as' expression targeting an unresolvable type does not report a
    /// diagnostic — exercises targetType == null guard in AnalyzeAsExpression (line 74).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AsExpression_WithUnresolvableTargetType_DoesNotReportDiagnostic()
    {
        string test = """
            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(object value)
                    {
                        var x = value as {|CS0246:NonExistentType|};
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast where the source expression type is unresolvable does not report a
    /// diagnostic — exercises expressionType == null guard in AnalyzeCastExpression (line 98).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastExpression_WithUnresolvableSourceType_DoesNotReportDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var x = (EvaluateResultSuccess)({|CS0103:unknownVariable|});
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an 'as' expression where the left-hand side is unresolvable does not report
    /// a diagnostic — exercises expressionType == null guard in AnalyzeAsExpression (line 110).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AsExpression_WithUnresolvableSourceType_DoesNotReportDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var x = ({|CS0103:unknownVariable|}) as EvaluateResultSuccess;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that casting to a type that is not EvaluateResultSuccess/Exception does not
    /// fire — exercises the IsEvaluateResultDerivedType false branch (line 61 `||` and
    /// line 114 false arm).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastToUnrelatedType_DoesNotReportDiagnostic()
    {
        string test = """
            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(object value)
                    {
                        // Cast to a type that is NOT EvaluateResultSuccess/Exception.
                        var x = (string)value;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an EvaluateResult type in a different namespace does not fire —
    /// exercises the ContainingNamespace check in IsEvaluateResultBaseType (line 105).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    /// <remarks>
    /// This test keeps a hand-written stub rather than the real assembly because it deliberately
    /// declares <c>EvaluateResult</c>/<c>EvaluateResultSuccess</c> in a namespace other than
    /// <c>WebDriverBiDi.Script</c>. The real library types always live in <c>WebDriverBiDi.Script</c>,
    /// so the namespace-mismatch branch of <c>IsEvaluateResultBaseType</c> cannot be reproduced
    /// against the real API.
    /// </remarks>
    [Fact]
    public async Task CastFromEvaluateResultInWrongNamespace_DoesNotReportDiagnostic()
    {
        // EvaluateResult in a non-WebDriverBiDi.Script namespace — namespace check fails.
        string test = """
            namespace NotScript
            {
                public abstract record EvaluateResult { }
                public record EvaluateResultSuccess : EvaluateResult { }
            }

            namespace TestApp
            {
                using NotScript;

                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        var success = (EvaluateResultSuccess)result;
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that casting a non-EvaluateResult source to EvaluateResultSuccess does not
    /// fire — exercises the IsEvaluateResultBaseType false branch (line 109 &amp;&amp; short-circuit).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastFromNonEvaluateResultType_DoesNotReportDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(object value)
                    {
                        // Source is 'object', not EvaluateResult — IsEvaluateResultBaseType returns false.
                        var success = (EvaluateResultSuccess)value;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that an 'as' expression to an unrelated type does not fire — exercises
    /// the IsEvaluateResultDerivedType false branch (line 89 `||` and line 114 false).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AsExpressionToUnrelatedType_DoesNotReportDiagnostic()
    {
        string test = """
            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(object value)
                    {
                        var x = value as string;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast inside an expression-bodied local function stops at the
    /// LocalFunctionStatementSyntax boundary — exercises block=33 branch=1 (line 130),
    /// where is-MethodDeclarationSyntax is false and is-LocalFunctionStatementSyntax is true.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastInsideExpressionBodiedLocalFunction_ReportsDiagnostic()
    {
        // Expression-bodied local function has no BlockSyntax, so the walk reaches
        // LocalFunctionStatementSyntax before finding a safe context.
        string test = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        // Expression-bodied: cast.Parent is ArrowExpressionClause → LocalFunctionStatement.
                        EvaluateResultSuccess? Cast(EvaluateResult r) => {|#0:(EvaluateResultSuccess)r|};
                        var s = Cast(result);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast inside a local-function body is in a safe context — exercises
    /// the LocalFunctionStatementSyntax branch of IsInSafeContext (line 134).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastInsideLocalFunction_InSafeContext_DoesNotReportDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        // The cast is inside a local function — IsInSafeContext should detect
                        // the LocalFunctionStatementSyntax boundary (line 134).
                        EvaluateResultSuccess? Process(EvaluateResult r)
                        {
                            try
                            {
                                return (EvaluateResultSuccess)r;
                            }
                            catch
                            {
                                return null;
                            }
                        }

                        var s = Process(result);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task DirectCast_FromNullLiteral_DoesNotCrashAnalyzer()
    {
        // (EvaluateResultSuccess)null! has a resolvable target type in WebDriverBiDi.Script but a
        // null operand type; the analyzer must not dereference a null ITypeSymbol (which would throw
        // and surface as AD0001, disabling the rule for the whole compilation).
        string test = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        EvaluateResultSuccess success = (EvaluateResultSuccess)null!;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast in a try block whose catch is the ordinary catch (Exception) is not reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EvaluateResult_CastInTryCatchException_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        try
                        {
                            var success = (EvaluateResultSuccess)result;
                            var title = success.Result;
                        }
                        catch (Exception)
                        {
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast in a try block whose catch is a base type of InvalidCastException is not reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EvaluateResult_CastInTryCatchSystemException_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        try
                        {
                            var success = (EvaluateResultSuccess)result;
                            var title = success.Result;
                        }
                        catch (SystemException)
                        {
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast in a try block whose catch carries a when filter, a deliberate handling idiom is not reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EvaluateResult_CastInTryCatchWithFilter_NoDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        try
                        {
                            var success = (EvaluateResultSuccess)result;
                            var title = success.Result;
                        }
                        catch (Exception ex) when (ex is InvalidCastException)
                        {
                        }
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast in a try statement that has no catch clause at all, so nothing handles the failure is reported. Treating any enclosing try statement as protection
    /// suppressed this.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EvaluateResult_CastInTryFinally_ReportsDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        try
                        {
                            var success = {|#0:(EvaluateResultSuccess)result|};
                            var title = success.Result;
                        }
                        finally
                        {
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast whose only catch clause catches an unrelated exception type is reported. Treating any enclosing try statement as protection
    /// suppressed this.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EvaluateResult_CastInTryCatchUnrelatedType_ReportsDiagnostic()
    {
        string test = """
            using System;
            using System.IO;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        try
                        {
                            var success = {|#0:(EvaluateResultSuccess)result|};
                            var title = success.Result;
                        }
                        catch (IOException)
                        {
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast in the catch block of a try statement, which that try does not cover is reported. Treating any enclosing try statement as protection
    /// suppressed this.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EvaluateResult_CastInCatchBlock_ReportsDiagnostic()
    {
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        try
                        {
                        }
                        catch (Exception)
                        {
                            var success = {|#0:(EvaluateResultSuccess)result|};
                            var title = success.Result;
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast in the then-branch of an <c>if</c> on the library's discriminator (<c>result.ResultType == EvaluateResultType.Success</c>) is not reported, in either operand order and through parentheses.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_GuardedByDiscriminatorIf_NoDiagnostic()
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
                        if (result.ResultType == EvaluateResultType.Success)
                        {
                            var success = (EvaluateResultSuccess)result;
                        }

                        if ((EvaluateResultType.Exception == (result).ResultType))
                        {
                            var exception = (EvaluateResultException)(result);
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a cast in the then-branch of an <c>if</c> on a type test of the operand is not reported, for the <c>is T</c>, <c>is T x</c> and <c>is T { }</c> spellings.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_GuardedByTypeTestIf_NoDiagnostic()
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
                        if (result is EvaluateResultSuccess)
                        {
                            var success = (EvaluateResultSuccess)result;
                        }

                        if (result is EvaluateResultSuccess named)
                        {
                            var success = (EvaluateResultSuccess)result;
                        }

                        if (result is EvaluateResultSuccess { })
                        {
                            var success = (EvaluateResultSuccess)result;
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a guard reaches a cast on the right of an <c>&amp;&amp;</c>, in the true arm of a conditional expression, and through a conjunction in an <c>if</c> condition.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_GuardedByConjunctionOrConditionalOrAndOperand_NoDiagnostic()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public string TestMethod(EvaluateResult result, bool flag)
                    {
                        string first = result.ResultType == EvaluateResultType.Success && ((EvaluateResultSuccess)result).RealmId.Length > 0 ? "a" : "b";
                        string second = result is EvaluateResultSuccess ? ((EvaluateResultSuccess)result).RealmId : "none";
                        if (flag && result.ResultType == EvaluateResultType.Success)
                        {
                            return ((EvaluateResultSuccess)result).RealmId;
                        }

                        if (result is EvaluateResultSuccess && flag)
                        {
                            return ((EvaluateResultSuccess)result).RealmId;
                        }

                        return first + second;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a cast in a switch section selected by the discriminator value, by a constant pattern of it, or by a type pattern on the operand is not reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_GuardedBySwitchSection_NoDiagnostic()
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
                        switch (result.ResultType)
                        {
                            case EvaluateResultType.Success:
                                var success = (EvaluateResultSuccess)result;
                                break;
                            case EvaluateResultType.Exception when result is not null:
                                var exception = (EvaluateResultException)result;
                                break;
                        }

                        switch (result)
                        {
                            case EvaluateResultSuccess when result.RealmId.Length > 0:
                                var guarded = (EvaluateResultSuccess)result;
                                break;
                            case EvaluateResultSuccess:
                                var typed = (EvaluateResultSuccess)result;
                                break;
                            case EvaluateResultException { } exception:
                                var declared = (EvaluateResultException)result;
                                break;
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a cast after an <c>if</c> that leaves the block whenever the operand is not of the target type is not reported, for the <c>!=</c>, <c>is not</c>, <c>!(is)</c> and <c>||</c> spellings and for a block body ending in a throw.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_AfterEarlyExitGuard_NoDiagnostic()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void NotEqualsGuard(EvaluateResult result)
                    {
                        if (result.ResultType != EvaluateResultType.Success)
                        {
                            return;
                        }

                        var first = (EvaluateResultSuccess)result;
                    }

                    public void IsNotGuard(EvaluateResult result)
                    {
                        if (result is not EvaluateResultSuccess) return;
                        var second = (EvaluateResultSuccess)result;
                    }

                    public void LogicalNotGuard(EvaluateResult result)
                    {
                        if (!(result is EvaluateResultSuccess))
                        {
                            Console.WriteLine("no");
                            throw new InvalidOperationException();
                        }

                        var third = (EvaluateResultSuccess)result;
                    }

                    public void DisjunctionGuard(EvaluateResult result, bool flag)
                    {
                        foreach (int i in new[] { 1 })
                        {
                            if (flag || result.ResultType != EvaluateResultType.Success)
                            {
                                continue;
                            }

                            var fourth = (EvaluateResultSuccess)result;
                        }

                        while (flag)
                        {
                            if (EvaluateResultType.Success != result.ResultType)
                            {
                                break;
                            }

                            var fifth = (EvaluateResultSuccess)result;
                        }

                        do
                        {
                            if (result.ResultType != EvaluateResultType.Success || flag)
                            {
                                break;
                            }

                            var sixth = (EvaluateResultSuccess)result;
                        }
                        while (flag);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a guard for the other result type, for a different operand, in the else-branch, in a switch section with an unrelated label, or an early-exit guard whose body does not exit, does not suppress the report.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_WithGuardThatDoesNotEstablishTheType_ReportsWarning()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, EvaluateResult other, bool flag)
                    {
                        if (result.ResultType == EvaluateResultType.Exception)
                        {
                            var first = {|#0:(EvaluateResultSuccess)result|};
                        }

                        if (other is EvaluateResultSuccess)
                        {
                            var second = {|#1:(EvaluateResultSuccess)result|};
                        }

                        if (result is EvaluateResultSuccess)
                        {
                        }
                        else
                        {
                            var third = {|#2:(EvaluateResultSuccess)result|};
                        }

                        switch (result.ResultType)
                        {
                            case EvaluateResultType.Success:
                            default:
                                var fourth = {|#3:(EvaluateResultSuccess)result|};
                                break;
                        }

                        if (result.ResultType != EvaluateResultType.Success)
                        {
                            Console.WriteLine("not exiting");
                        }

                        var fifth = {|#4:(EvaluateResultSuccess)result|};

                        if (result.ResultType != EvaluateResultType.Success && flag)
                        {
                            return;
                        }

                        var sixth = {|#5:(EvaluateResultSuccess)result|};
                        var seventh = flag ? "x" : ({|#6:(EvaluateResultSuccess)result|}).RealmId;
                        var eighth = flag || ({|#7:(EvaluateResultSuccess)result|}).RealmId.Length > 0;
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

        DiagnosticResult expected3 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(3)
            .WithArguments("EvaluateResultSuccess", "success");

        DiagnosticResult expected4 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(4)
            .WithArguments("EvaluateResultSuccess", "success");

        DiagnosticResult expected5 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(5)
            .WithArguments("EvaluateResultSuccess", "success");

        DiagnosticResult expected6 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(6)
            .WithArguments("EvaluateResultSuccess", "success");

        DiagnosticResult expected7 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(7)
            .WithArguments("EvaluateResultSuccess", "success");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode, expected0, expected1, expected2, expected3, expected4, expected5, expected6, expected7);
    }

    /// <summary>
    /// Tests that a guard outside a lambda does not protect a cast inside it when the variable changes: the lambda runs when
    /// invoked, not where it is written.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_InsideLambdaUnderGuard_ReportsWarning()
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
                        if (result is EvaluateResultSuccess)
                        {
                            Func<string> read = () => ({|#0:(EvaluateResultSuccess)result|}).RealmId;
                            result = null!;
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode, expected0);
    }

    /// <summary>
    /// Tests that a guard outside a lambda protects a cast inside it of a variable that is never assigned again, but not one
    /// of a property, nor one in a local function, which may be called before the guard.
    /// </summary>
    /// <param name="statements">The statements under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("if (result is EvaluateResultSuccess) { Func<string> read = () => ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result is not EvaluateResultSuccess) { return; } Func<string> read = delegate { return ((EvaluateResultSuccess)result).RealmId; };")]
    [InlineData("EvaluateResult local = result; if (local is EvaluateResultSuccess) { Func<Func<string>> read = () => () => ((EvaluateResultSuccess)local).RealmId; }")]
    [InlineData("Func<string> read = () => ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("if (this.Result is EvaluateResultSuccess) { Func<string> read = () => ({|#0:(EvaluateResultSuccess)this.Result|}).RealmId; }")]
    [InlineData("if (Result is EvaluateResultSuccess) { Func<string> read = () => ({|#0:(EvaluateResultSuccess)Result|}).RealmId; }")]
    [InlineData("if (result is EvaluateResultSuccess) { Func<string> read = () => ({|#0:(EvaluateResultSuccess)result|}).RealmId; Replace(ref result); }")]
    [InlineData("Read(); if (result is not EvaluateResultSuccess) { return; } string Read() => ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    public async Task Cast_InsideLambdaUnderGuard_ReportedUnlessTheVariableNeverChanges(string statements)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public EvaluateResult Result { get; set; } = null!;

                    public void TestMethod(EvaluateResult result)
                    {
                        {{statements}}
                    }

                    private static void Replace(ref EvaluateResult result) => result = null!;
                }
            }
            """;

        DiagnosticResult[] expected = statements.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("EvaluateResultSuccess", "success")]
            : [];

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that comparisons that are not the discriminator test — a different member, a non-enum value, a not-equals in a positive guard, a pattern that is not a type pattern — do not suppress the report.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_GuardedByUnrelatedComparisons_ReportsWarning()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, EvaluateResult other, EvaluateResultType type, bool flag)
                    {
                        if (result.RealmId == "x")
                        {
                            var first = {|#0:(EvaluateResultSuccess)result|};
                        }

                        if (result.ResultType == type)
                        {
                            var second = {|#1:(EvaluateResultSuccess)result|};
                        }

                        if (result.ResultType != EvaluateResultType.Success)
                        {
                            var third = {|#2:(EvaluateResultSuccess)result|};
                        }

                        if (result is { RealmId: "x" })
                        {
                            var fourth = {|#3:(EvaluateResultSuccess)result|};
                        }

                        if (result is not null)
                        {
                            var fifth = {|#4:(EvaluateResultSuccess)result|};
                        }

                        if (result is var anything)
                        {
                            var sixth = {|#5:(EvaluateResultSuccess)result|};
                        }

                        if (other is EvaluateResultSuccess named)
                        {
                            var otherNamed = {|#7:(EvaluateResultSuccess)result|};
                        }

                        if (result is not { RealmId: "x" })
                        {
                            return;
                        }

                        if (other is not EvaluateResultSuccess)
                        {
                            return;
                        }

                        if (!flag)
                        {
                            return;
                        }

                        var afterGuards = {|#8:(EvaluateResultSuccess)result|};

                        if (!(result.ResultType == EvaluateResultType.Exception))
                        {
                        }

                        if (result is not EvaluateResultException)
                        {
                        }

                        var seventh = {|#6:(EvaluateResultSuccess)result|};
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

        DiagnosticResult expected3 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(3)
            .WithArguments("EvaluateResultSuccess", "success");

        DiagnosticResult expected4 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(4)
            .WithArguments("EvaluateResultSuccess", "success");

        DiagnosticResult expected5 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(5)
            .WithArguments("EvaluateResultSuccess", "success");

        DiagnosticResult expected6 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(6)
            .WithArguments("EvaluateResultSuccess", "success");

        DiagnosticResult expected7 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(7)
            .WithArguments("EvaluateResultSuccess", "success");

        DiagnosticResult expected8 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(8)
            .WithArguments("EvaluateResultSuccess", "success");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode, expected0, expected1, expected2, expected3, expected4, expected5, expected6, expected7, expected8);
    }

    /// <summary>
    /// Tests that comparing the discriminator with a same-named member of an unrelated enum is not
    /// the library's type test, so the cast is still reported (alongside the compiler's own complaint).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_GuardedByComparisonWithUnrelatedEnum_ReportsWarning()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public enum Outcome
                {
                    Success,
                }

                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        if ({|CS0019:result.ResultType == Outcome.Success|})
                        {
                            var success = {|#0:(EvaluateResultSuccess)result|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode, expected0);
    }

    /// <summary>
    /// Tests that the pattern spelling of the discriminator test suppresses the report, both as a
    /// positive guard and as an early-exit guard.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_AfterDiscriminatorConstantPatternGuard_NoDiagnostic()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void PositiveGuard(EvaluateResult result)
                    {
                        if (result.ResultType is EvaluateResultType.Success)
                        {
                            var first = (EvaluateResultSuccess)result;
                        }
                    }

                    public void EarlyExitGuard(EvaluateResult result)
                    {
                        if (result.ResultType is not EvaluateResultType.Success) return;
                        var second = (EvaluateResultSuccess)result;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that an `is` test naming the other derived type does not suppress the report, since that
    /// guard establishes the operand is not the type being cast to.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_GuardedByIsTestForOtherType_ReportsDiagnostic()
    {
        string testCode = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void OtherTypeGuard(EvaluateResult result)
                    {
                        if (result is EvaluateResultException)
                        {
                            var value = {|#0:(EvaluateResultSuccess)result|};
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a cast in a switch expression arm selected by the discriminator value or by a type pattern on the operand, or guarded by the arm's <c>when</c> clause, is not reported, and that a section label's <c>when</c> clause guards the section's statements.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_GuardedBySwitchExpressionArmOrWhenClause_NoDiagnostic()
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
                        object byDiscriminator = result.ResultType switch
                        {
                            EvaluateResultType.Success => ((EvaluateResultSuccess)result).Result,
                            EvaluateResultType.Exception => ((EvaluateResultException)result).ExceptionDetails,
                            _ => null,
                        };

                        object byType = result switch
                        {
                            EvaluateResultSuccess => ((EvaluateResultSuccess)result).Result,
                            EvaluateResultException { } => ((EvaluateResultException)result).ExceptionDetails,
                            EvaluateResult other when other.RealmId.Length > 0 && result is EvaluateResultSuccess => ((EvaluateResultSuccess)result).Result,
                            _ => null,
                        };

                        object byWhenClause = result switch
                        {
                            _ when result.ResultType == EvaluateResultType.Success => ((EvaluateResultSuccess)result).Result,
                            _ => null,
                        };

                        switch (result.ResultType)
                        {
                            case EvaluateResultType resultType when result is EvaluateResultException:
                                EvaluateResultException guardedByWhenClause = (EvaluateResultException)result;
                                break;
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a cast is still reported in a switch expression arm that selects the other type or nothing, under a <c>when</c> clause that does not establish the type, and inside the very <c>when</c> clause that would establish it, for arms and for section labels alike.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_InSwitchExpressionArmOrWhenClauseThatDoesNotEstablishItsType_ReportsDiagnostic()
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
                        object wrongArm = result.ResultType switch
                        {
                            EvaluateResultType.Exception when result.RealmId.Length > 0 => {|#0:(EvaluateResultSuccess)result|},
                            _ => {|#1:(EvaluateResultSuccess)result|},
                        };

                        object unrelatedWhenClause = result switch
                        {
                            _ when result.RealmId.Length > 0 => {|#2:(EvaluateResultSuccess)result|},
                            _ => null,
                        };

                        object castInsideWhenClause = result switch
                        {
                            _ when ({|#3:(EvaluateResultSuccess)result|}).Result != null && result.ResultType == EvaluateResultType.Success => 1,
                            _ => null,
                        };

                        switch (result.ResultType)
                        {
                            case EvaluateResultType resultType when ({|#4:(EvaluateResultSuccess)result|}).Result != null && result is EvaluateResultSuccess:
                                break;
                            case EvaluateResultType otherType:
                                EvaluateResultSuccess unguarded = {|#5:(EvaluateResultSuccess)result|};
                                break;
                        }
                    }
                }
            }
            """;

        DiagnosticResult[] expected = new DiagnosticResult[6];
        for (int i = 0; i < expected.Length; i++)
        {
            expected[i] = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
                .WithLocation(i)
                .WithArguments("EvaluateResultSuccess", "success");
        }

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a cast whose type name does not bind to a type, as while a qualified cast is being typed, is not
    /// reported and does not fail the analyzer.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CastToUnboundTypeName_NoDiagnostic()
    {
        string test = """
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        object value = ({|#0:System|})result;
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(DiagnosticResult.CompilerError("CS0118").WithLocation(0));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task EvaluateResult_CastGuardedByNegatedTest_ReportedOnlyOnUnguardedArm()
    {
        // The else branch of an if on the negated test, the false arm of a conditional on it, and the right of an ||
        // on it run only when the result is the target type; the arms the negation selects do not.
        string test = """
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result)
                    {
                        if (result is not EvaluateResultSuccess)
                        {
                            Console.WriteLine("failed");
                        }
                        else
                        {
                            Console.WriteLine(((EvaluateResultSuccess)result).Result);
                        }

                        RemoteValue? value = result is not EvaluateResultSuccess ? null : ((EvaluateResultSuccess)result).Result;
                        bool empty = result is not EvaluateResultSuccess || ((EvaluateResultSuccess)result).Result is null;

                        RemoteValue? wrong = result is not EvaluateResultSuccess ? ({|#0:(EvaluateResultSuccess)result|}).Result : null;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(
            test,
            new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("EvaluateResultSuccess", "success"));
    }

    /// <summary>
    /// Tests that a guard does not excuse a cast when the operand is given a new value between the two: assigned, or
    /// passed as a ref or out argument.
    /// </summary>
    /// <param name="statements">The statements, with the reported cast marked.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("if (result is EvaluateResultSuccess) { result = other; var success = {|#0:(EvaluateResultSuccess)result|}; }")]
    [InlineData("if (result is not EvaluateResultSuccess) { return; } result = other; var success = {|#0:(EvaluateResultSuccess)result|};")]
    [InlineData("if (result is not EvaluateResultSuccess) { return; } Replace(ref result); var success = {|#0:(EvaluateResultSuccess)result|};")]
    [InlineData("if (result is not EvaluateResultSuccess) { return; } Fetch(out result); var success = {|#0:(EvaluateResultSuccess)result|};")]
    [InlineData("switch (result) { case EvaluateResultSuccess: result = other; var success = {|#0:(EvaluateResultSuccess)result|}; break; }")]
    [InlineData("switch (count) { case 1: if (result is not EvaluateResultSuccess) { break; } result = other; var success = {|#0:(EvaluateResultSuccess)result|}; break; }")]
    [InlineData("switch (count) { case 1: if (result is not EvaluateResultSuccess) { break; } break; case 2: var success = {|#0:(EvaluateResultSuccess)result|}; break; }")]
    [InlineData("var success = result is EvaluateResultSuccess ? Use(result = other, {|#0:(EvaluateResultSuccess)result|}) : null;")]
    public async Task GuardedCast_OperandReassignedAfterTheGuard_ReportsWarning(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(
            CreateReassignmentTestCode(statements),
            new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("EvaluateResultSuccess", "success"));
    }

    /// <summary>
    /// Tests that a guard still excuses a cast when the operand keeps its value from the guard to the cast: it is
    /// assigned before the guard or after the cast, only read, or assigned inside a nested function.
    /// </summary>
    /// <param name="statements">The statements.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("result = other; if (result is not EvaluateResultSuccess) { return; } var success = (EvaluateResultSuccess)result;")]
    [InlineData("if (result is EvaluateResultSuccess) { other = result; Read(in result); Use(result, null); var success = (EvaluateResultSuccess)result; }")]
    [InlineData("if (result is not EvaluateResultSuccess) { return; } Action later = () => result = other; var success = (EvaluateResultSuccess)result;")]
    [InlineData("if (result is not EvaluateResultSuccess) { return; } result = other; if (result is not EvaluateResultSuccess) { return; } var success = (EvaluateResultSuccess)result;")]
    [InlineData("if (result is EvaluateResultSuccess) { var success = (EvaluateResultSuccess)result; result = other; }")]
    [InlineData("var success = result switch { EvaluateResultSuccess => (EvaluateResultSuccess)result, _ => null };")]
    [InlineData("switch (count) { case 1: if (result is not EvaluateResultSuccess) { break; } var success = (EvaluateResultSuccess)result; break; }")]
    [InlineData("switch (count) { case 1: if (result.ResultType != EvaluateResultType.Success) return; Use(result, (EvaluateResultSuccess)result); break; }")]
    public async Task GuardedCast_OperandUnchangedBetweenGuardAndCast_NoDiagnostic(string statements)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(CreateReassignmentTestCode(statements));
    }

    private static string CreateReassignmentTestCode(string statements)
    {
        return $$"""
            using System;
            using WebDriverBiDi.Script;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(EvaluateResult result, EvaluateResult other, int count)
                    {
                        {{statements}}
                    }

                    private static object? Use(EvaluateResult first, EvaluateResultSuccess? second) => second;

                    private static void Read(in EvaluateResult value)
                    {
                    }

                    private static void Replace(ref EvaluateResult value)
                    {
                    }

                    private static void Fetch(out EvaluateResult value) => value = null!;
                }
            }
            """;
    }

    /// <summary>
    /// Tests that an early-exit guard excuses the casts after it in a top-level program, but neither one written after
    /// the operand is assigned again nor one in a type declared after the program.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Cast_AfterEarlyExitGuardInTopLevelProgram_ReportedOnlyWhereTheGuardDoesNotHold()
    {
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.Script;

            BiDiDriver driver = new BiDiDriver();
            EvaluateResult result = await driver.Script.EvaluateAsync(new EvaluateCommandParameters("1", new ContextTarget("context"), true));
            if (result.ResultType != EvaluateResultType.Success) return;
            EvaluateResultSuccess guarded = (EvaluateResultSuccess)result;
            result = await driver.Script.EvaluateAsync(new EvaluateCommandParameters("2", new ContextTarget("context"), true));
            EvaluateResultSuccess unguarded = {|#0:(EvaluateResultSuccess)result|};

            public class Holder
            {
                private EvaluateResult result = null!;

                public EvaluateResultSuccess Success => {|#1:(EvaluateResultSuccess)result|};
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer> testState = new()
        {
            TestCode = testCode,
            TestState = { OutputKind = OutputKind.ConsoleApplication },
        };
        for (int location = 0; location < 2; location++)
        {
            testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
                .WithLocation(location)
                .WithArguments("EvaluateResultSuccess", "success"));
        }

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a cast is not reported where the result is known to be of the type it is cast to.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("if (result.ResultType == EvaluateResultType.Exception) { throw new Exception(); } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is EvaluateResultException) { return; } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is EvaluateResultException exception) { return; } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is EvaluateResultException { }) { return; } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is EvaluateResultException) { } else { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result.ResultType != EvaluateResultType.Exception) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (!(result.ResultType == EvaluateResultType.Exception)) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result.ResultType is not EvaluateResultType.Exception) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result is not EvaluateResultSuccess) { if (flag) { return; } else { throw new Exception(); } } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is not EvaluateResultSuccess) { using (null as IDisposable) { return; } } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is EvaluateResultSuccess) { } else { return; } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is EvaluateResultSuccess) { flag = false; } else { throw new Exception(); } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is not EvaluateResultSuccess) { return; } else { flag = false; } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is { ResultType: EvaluateResultType.Success }) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result is { ResultType: not EvaluateResultType.Exception }) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result is not { ResultType: EvaluateResultType.Success }) { return; } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is EvaluateResult { ResultType: EvaluateResultType.Success, RealmId: not null }) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result?.ResultType == EvaluateResultType.Success) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result?.ResultType is EvaluateResultType.Success) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result!.ResultType == EvaluateResultType.Success) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (((EvaluateResult)result) is EvaluateResultSuccess) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result is EvaluateResultSuccess and not null) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result is EvaluateResultSuccess { RealmId: \"realm\" } or EvaluateResultSuccess) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result is not null and EvaluateResultSuccess) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result is (EvaluateResultSuccess)) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result is not (EvaluateResultException or null)) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result is null or EvaluateResultException) { return; } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is EvaluateResultSuccess || result.ResultType == EvaluateResultType.Success) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (flag && !(result is not EvaluateResultSuccess || flag)) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (!(result is EvaluateResultSuccess && result.ResultType == EvaluateResultType.Success)) { return; } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (this.field is EvaluateResultSuccess) { _ = ((EvaluateResultSuccess)field).RealmId; }")]
    [InlineData("if (field is EvaluateResultSuccess) { _ = ((EvaluateResultSuccess)this.field!).RealmId; }")]
    [InlineData("if (this.field.ResultType == EvaluateResultType.Success) { _ = ((EvaluateResultSuccess)this.field).RealmId; }")]
    [InlineData("while (result is EvaluateResultSuccess) { _ = ((EvaluateResultSuccess)result).RealmId; result = other; }")]
    [InlineData("for (int i = 0; result is EvaluateResultSuccess; i++) { _ = ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("switch (result) { case EvaluateResultException: break; default: _ = ((EvaluateResultSuccess)result).RealmId; break; }")]
    [InlineData("switch (result) { default: _ = ((EvaluateResultSuccess)result).RealmId; break; case EvaluateResultException: break; }")]
    [InlineData("switch (result) { case EvaluateResultException exception: break; case not null: _ = ((EvaluateResultSuccess)result).RealmId; break; }")]
    [InlineData("switch (result.ResultType) { case EvaluateResultType.Exception: break; default: _ = ((EvaluateResultSuccess)result).RealmId; break; }")]
    [InlineData("_ = result switch { EvaluateResultException => string.Empty, _ => ((EvaluateResultSuccess)result).RealmId };")]
    [InlineData("_ = result.ResultType switch { EvaluateResultType.Exception => string.Empty, _ => ((EvaluateResultSuccess)result).RealmId };")]
    [InlineData("if (result is not EvaluateResultSuccess) { result = other; return; } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is EvaluateResultSuccess) { int.TryParse(\"1\", out int number); _ = ((EvaluateResultSuccess)result).RealmId; }")]
    public async Task GuardedCast_NoDiagnostic(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using WebDriverBiDi.Script;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private EvaluateResult field = null!;
                    private EvaluateResult unrelated = null!;

                    public void Test(EvaluateResult result, EvaluateResult other, bool flag)
                    {
                        {{statement}}
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that leaving an iterator guards the cast that follows.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task GuardedCast_AfterYieldBreak_NoDiagnostic()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;
            using WebDriverBiDi.Script;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private EvaluateResult field = null!;
                    private EvaluateResult unrelated = null!;

                    public IEnumerable<int> Yield(EvaluateResult result, bool flag)
                    {
                        if (result is not EvaluateResultSuccess) { yield break; }
                        _ = ((EvaluateResultSuccess)result).RealmId;
                        yield return 1;
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a condition the result can pass with either type guards nothing.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("if (result is EvaluateResultException) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("if (result.ResultType != EvaluateResultType.Success) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("if (result is EvaluateResultException { ExceptionDetails: not null }) { return; } _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("if (result is EvaluateResultException && flag) { return; } _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("if (result is EvaluateResultSuccess || flag) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("if (result is EvaluateResultSuccess or not null) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("if (result is { ResultType: EvaluateResultType.Exception, RealmId: not null }) { return; } _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("if (result is { }) { return; } _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("if (result is var any) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("if (result.ResultType is { }) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("{ TestClass peer = new(); if (this.field is EvaluateResultSuccess) { _ = ({|#0:(EvaluateResultSuccess)peer.field|}).RealmId; } }")]
    [InlineData("{ TestClass peer = new(); if (result is EvaluateResultSuccess) { _ = ({|#0:(EvaluateResultSuccess)peer.field|}).RealmId; } }")]
    [InlineData("{ TestClass peer = new(); TestClass second = new(); if (second.field is EvaluateResultSuccess) { _ = ({|#0:(EvaluateResultSuccess)peer.field|}).RealmId; } }")]
    [InlineData("{ TestClass peer = new(); if (peer.unrelated is EvaluateResultSuccess) { _ = ({|#0:(EvaluateResultSuccess)peer.field|}).RealmId; } }")]
    [InlineData("if (result is { }) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("if (result is not { }) { return; } _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("if (result is { RealmId: not null }) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("if (result is not EvaluateResultSuccess) { if (flag) { return; } } _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("if (result is not EvaluateResultSuccess) { while (flag) { break; } } _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("if (result is EvaluateResultSuccess) { result = other; } else { return; } _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("if (result is EvaluateResultSuccess) { (result, flag) = (other, true); _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("if (other is EvaluateResultSuccess) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("if (other.ResultType == EvaluateResultType.Success) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("if (this.field is EvaluateResultSuccess) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("{ EvaluateResult field = other; if (this.field is EvaluateResultSuccess) { _ = ({|#0:(EvaluateResultSuccess)field|}).RealmId; } }")]
    [InlineData("while (flag) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("for (int i = 0; ; i++) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("switch (result) { case EvaluateResultException when flag: break; default: _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; break; }")]
    [InlineData("switch (result) { case null: break; default: _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; break; }")]
    [InlineData("switch (result) { case EvaluateResult: _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; break; }")]
    [InlineData("_ = result switch { EvaluateResultException when flag => string.Empty, _ => ({|#0:(EvaluateResultSuccess)result|}).RealmId };")]
    [InlineData("if (flag) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("_ = flag ? ({|#0:(EvaluateResultSuccess)result|}).RealmId : string.Empty;")]
    [InlineData("_ = flag ? string.Empty : ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("_ = flag && ({|#0:(EvaluateResultSuccess)result|}).RealmId is null;")]
    [InlineData("_ = flag || ({|#0:(EvaluateResultSuccess)result|}).RealmId is null;")]
    [InlineData("_ = (({|#0:(EvaluateResultSuccess)result|}).RealmId is null && result is EvaluateResultSuccess) && flag;")]
    [InlineData("_ = (({|#0:(EvaluateResultSuccess)result|}).RealmId is null || result is not EvaluateResultSuccess) || flag;")]
    [InlineData("_ = result is not EvaluateResultSuccess | ({|#0:(EvaluateResultSuccess)result|}).RealmId is null;")]
    [InlineData("_ = result is EvaluateResultSuccess & ({|#0:(EvaluateResultSuccess)result|}).RealmId is null;")]
    [InlineData("if (flag || result is EvaluateResultSuccess) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("if (result.ResultType is EvaluateResultType.Exception or EvaluateResultType.Success) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("switch (result.ResultType) { case EvaluateResultType.Exception: _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; break; }")]
    [InlineData("switch (result) { case EvaluateResult when flag: _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; break; }")]
    [InlineData("_ = result switch { null => string.Empty, _ => ({|#0:(EvaluateResultSuccess)result|}).RealmId };")]
    [InlineData("if (result is not EvaluateResultSuccess) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; return; }")]
    [InlineData("if (flag) { } else { return; } _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("if (this.field is EvaluateResultSuccess) { this.field = other; _ = ({|#0:(EvaluateResultSuccess)this.field|}).RealmId; }")]
    [InlineData("if (result is { ResultType: EvaluateResultType.Exception }) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("try { void Local() { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; } Local(); } catch (InvalidCastException) { }")]
    public async Task CastUnderConditionThatDoesNotEstablishType_ReportsWarning(string statement)
    {
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using WebDriverBiDi.Script;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private EvaluateResult field = null!;
                    private EvaluateResult unrelated = null!;

                    public void Test(EvaluateResult result, EvaluateResult other, bool flag)
                    {
                        {{statement}}
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a type test around a LINQ query guards a cast in the query.
    /// </summary>
    /// <param name="statements">The statements under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("if (result is EvaluateResultSuccess) { IEnumerable<string> ids = from url in urls select url + ((EvaluateResultSuccess)result).RealmId; }")]
    [InlineData("if (result is not EvaluateResultSuccess) { return; } List<string> ids = (from url in urls select url + ((EvaluateResultSuccess)result).RealmId).ToList();")]
    public async Task CastInQueryInsideGuard_NoDiagnostic(string statements)
    {
        string testCode = $$"""
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Threading;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Script;

            public class TestClass
            {
                public async Task TestMethod(EvaluateResult result, string[] urls)
                {
                    {{statements}}
                    await Task.Yield();
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that part of a pattern that cannot fail, a discard or a variable, does not keep the pattern's failing from
    /// ruling a type out.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("if (result is EvaluateResultException { ExceptionDetails: var details }) { throw new InvalidOperationException(details.Text); } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is EvaluateResultException { ExceptionDetails: _ }) { return; } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is EvaluateResultException { ExceptionDetails: var _, RealmId: var realm }) { return; } _ = ((EvaluateResultSuccess)result).RealmId;")]
    [InlineData("if (result is { ResultType: EvaluateResultType.Exception, RealmId: var realm }) { return; } _ = ((EvaluateResultSuccess)result).RealmId;")]
    public async Task CastAfterPatternWithPartThatCannotFail_NoDiagnostic(string statement)
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(CreatePatternSource(statement));
    }

    /// <summary>
    /// Tests that a variable in a pattern guards nothing by itself, nor when reaching or deconstructing its value can fail,
    /// nor while the pattern does not yet name the property.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("if (result is { RealmId: var realm }) { return; } _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("if (result is { RealmId: var realm }) { _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId; }")]
    [InlineData("if (result is EvaluateResultException { ExceptionDetails.Text: var text }) { return; } _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("if (result is EvaluateResultException { ExceptionDetails: var (text, line) }) { return; } _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    [InlineData("if (result is EvaluateResultException { {|CS8503:var details|} }) { return; } _ = ({|#0:(EvaluateResultSuccess)result|}).RealmId;")]
    public async Task CastWithVariablePatternThatSettlesNothing_ReportsWarning(string statement)
    {
        DiagnosticResult expected = new DiagnosticResult(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EvaluateResultSuccess", "success");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver008_UnsafeEvaluateResultCastAnalyzer>(CreatePatternSource(statement), expected);
    }

    private static string CreatePatternSource(string statement)
    {
        return $$"""
            using System;
            using WebDriverBiDi.Script;

            public static class TestClass
            {
                public static void Deconstruct(this ExceptionDetails details, out string text, out long line)
                {
                    text = details.Text;
                    line = 0;
                }

                public static void Test(EvaluateResult result)
                {
                    {{statement}}
                }
            }
            """;
    }
}
