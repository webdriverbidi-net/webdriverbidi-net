// <copyright file="BiDiDriver006CodeFixProviderTests.cs" company="WebDriverBiDi.NET Committers">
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
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver006 code fix provider.
/// </summary>
public class BiDiDriver006CodeFixProviderTests
{
    /// <summary>
    /// Tests that the code fix adds using declaration.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task EventObserver_CodeFixAddsUsingDeclaration()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var {|#0:observer|} = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                    }
                }
            }
            """;

        string fixedCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        using var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        RealAssemblyCodeFixTest<BiDiDriver006_ObserverDisposalAnalyzer, BiDiDriver006_ObserverDisposalCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ObserverDeclaredAsField_NoDiagnostic()
    {
        // BIDI006 only watches local variable declarations; field-level declarations
        // must not trigger the diagnostic.
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly EventObserver<EntryAddedEventArgs> _observer;

                    public TestClass(BiDiDriver driver)
                    {
                        _observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver006_ObserverDisposalAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that no fix is offered when the project's language version predates C# 8, which is when
    /// the using declaration this fix emits was introduced. The diagnostic still reports; only the
    /// automated edit is withheld, because there is no equivalent one-line spelling to fall back to.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task BelowCSharp8_OffersNoFix()
    {
        string testCode = """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        var observer = driver.Log.OnEntryAdded.AddObserver(args => Task.CompletedTask);
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> belowCSharp8Actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver006_ObserverDisposalAnalyzer, BiDiDriver006_ObserverDisposalCodeFixProvider>(
            testCode,
            referenceWebDriverBiDi: true,
            languageVersion: LanguageVersion.CSharp7_3);

        Assert.Empty(belowCSharp8Actions);

        // The same source at C# 8 does get a fix, which pins that the empty result above comes from the
        // language version and not from the diagnostic failing to appear.
        (IReadOnlyList<CodeAction> cSharp8Actions, Document __) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver006_ObserverDisposalAnalyzer, BiDiDriver006_ObserverDisposalCodeFixProvider>(
            testCode,
            referenceWebDriverBiDi: true,
            languageVersion: LanguageVersion.CSharp8);

        Assert.Single(cSharp8Actions);
    }

    [Fact]
    public async Task ObserverDeclaredDirectlyInASwitchSection_OffersNoCodeAction()
    {
        // A using declaration cannot sit directly in a switch section (CS8647), so adding the keyword
        // would produce code that does not compile.
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, int mode)
                    {
                        switch (mode)
                        {
                            case 1:
                                EventObserver<NavigationEventArgs> {|#0:observer|} = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                                break;
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        RealAssemblyCodeFixTest<BiDiDriver006_ObserverDisposalAnalyzer, BiDiDriver006_ObserverDisposalCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ObserverReassignedLater_OffersNoCodeAction()
    {
        // A using variable is read-only, so the later assignment would not compile (CS1656).
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        EventObserver<NavigationEventArgs> {|#0:observer|} = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        RealAssemblyCodeFixTest<BiDiDriver006_ObserverDisposalAnalyzer, BiDiDriver006_ObserverDisposalCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ObserverInASwitchSectionBlock_StillOffersTheFix()
    {
        // Braces delimit the scope, so the using declaration is legal there.
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, int mode)
                    {
                        switch (mode)
                        {
                            case 1:
                                {
                                    EventObserver<NavigationEventArgs> {|#0:observer|} = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                                    break;
                                }
                        }
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, int mode)
                    {
                        switch (mode)
                        {
                            case 1:
                                {
                                    using EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                                    break;
                                }
                        }
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        RealAssemblyCodeFixTest<BiDiDriver006_ObserverDisposalAnalyzer, BiDiDriver006_ObserverDisposalCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ObserverWithAnUnrelatedAssignmentNearby_StillOffersTheFix()
    {
        // Only an assignment to the observer itself blocks the rewrite.
        string testCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        int count = 0;
                        EventObserver<NavigationEventArgs> {|#0:observer|} = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        count = 1;
                    }
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        int count = 0;
                        using EventObserver<NavigationEventArgs> observer = driver.BrowsingContext.OnLoad.AddObserver(args => { });
                        count = 1;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("EventObserver", "observer");

        RealAssemblyCodeFixTest<BiDiDriver006_ObserverDisposalAnalyzer, BiDiDriver006_ObserverDisposalCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no using is added where the declared type cannot be disposed by a plain using.
    /// </summary>
    /// <param name="declaration">The declaration.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("object observer = driver.Log.OnEntryAdded.AddObserver(e => { });")]
    [InlineData("IAsyncDisposable collector = driver.Log.OnEntryAdded.AddDataCollector();")]
    public async Task CodeFix_ForTypeAPlainUsingCannotDispose_NotOffered(string declaration)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver)
                    {
                        {{declaration}}
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver006_ObserverDisposalAnalyzer, BiDiDriver006_ObserverDisposalCodeFixProvider>(testCode);
    }


    /// <summary>
    /// Tests that no fix is offered where a goto would jump across the using declaration, forwards
    /// (CS8648) or backwards (CS8649).
    /// </summary>
    /// <param name="statements">The statements of the method.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("if (flag) { goto end; } EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { }); Console.WriteLine(observer.ToString()); end: Console.WriteLine();")]
    [InlineData("top: EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { }); Console.WriteLine(observer.ToString()); if (flag) { goto top; }")]
    public async Task GotoAcrossTheDeclaration_OffersNoCodeFix(string statements)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, bool flag)
                    {
                        {{statements}}
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver006_ObserverDisposalAnalyzer, BiDiDriver006_ObserverDisposalCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that the fix makes the statement a using declaration in the syntax tree, not a declaration
    /// with a <c>using</c> modifier that only reads like one, and is still offered beside a label that
    /// no goto crosses the declaration to reach.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_ProducesAUsingDeclarationNode()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BiDiDriver driver, bool flag)
                    {
                        EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                        again: Console.WriteLine(observer.ToString());
                        if (flag)
                        {
                            goto again;
                        }
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver006_ObserverDisposalAnalyzer, BiDiDriver006_ObserverDisposalCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        CodeAction action = Assert.Single(actions);
        ImmutableArray<CodeActionOperation> operations = await action.GetOperationsAsync(TestContext.Current.CancellationToken);
        Document changedDocument = Assert.Single(operations.OfType<ApplyChangesOperation>()).ChangedSolution.GetDocument(document.Id)!;
        SyntaxNode changedRoot = (await changedDocument.GetSyntaxRootAsync(TestContext.Current.CancellationToken))!;
        LocalDeclarationStatementSyntax declaration = Assert.Single(changedRoot.DescendantNodes().OfType<LocalDeclarationStatementSyntax>());
        Assert.True(declaration.UsingKeyword.IsKind(SyntaxKind.UsingKeyword));
        Assert.Empty(declaration.Modifiers);
        Assert.Equal("using EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });", declaration.ToString());
    }

    /// <summary>
    /// Tests that the fix, which disposes every variable of the declaration, is offered only when the code keeps none
    /// of them.
    /// </summary>
    /// <param name="use">What the code does with the second variable.</param>
    /// <param name="actionCount">The number of fixes offered, one for each reported variable.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("return second;", 0)]
    [InlineData("this.kept = second; return null;", 0)]
    [InlineData("second.Dispose(); return null;", 0)]
    [InlineData("return null;", 2)]
    public async Task CodeFix_DeclarationOfSeveralVariables_OfferedOnlyWhenAllAreReported(string use, int actionCount)
    {
        string testCode = $$"""
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            public class TestClass
            {
                private EventObserver<EntryAddedEventArgs>? kept;

                public EventObserver<EntryAddedEventArgs>? TestMethod(BiDiDriver driver)
                {
                    EventObserver<EntryAddedEventArgs> first = driver.Log.OnEntryAdded.AddObserver(e => { }), second = driver.Log.OnEntryAdded.AddObserver(e => { });
                    {{use}}
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver006_ObserverDisposalAnalyzer, BiDiDriver006_ObserverDisposalCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        Assert.Equal(actionCount, actions.Count);
    }

    /// <summary>
    /// Tests that the fix is offered only where nothing that outlives the scope of the handle may still use it.
    /// </summary>
    /// <param name="statements">The statements after the declaration of the handle.</param>
    /// <param name="isOffered">Whether the fix is offered.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("return observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.Zero);", false)]
    [InlineData("return flag ? (observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.Zero)) : null;", false)]
    [InlineData("Task wait = observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.Zero).WaitAsync(TimeSpan.Zero); return wait;", false)]
    [InlineData("this.pending = observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.Zero); return null;", false)]
    [InlineData("this.Pending = observer?.WaitForCapturedTasksCompleteAsync(1, TimeSpan.Zero); return null;", false)]
    [InlineData("this.all.Add(observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.Zero)); return null;", false)]
    [InlineData("Task[] waits = { observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.Zero) }; return null;", false)]
    [InlineData("Func<Task> wait = () => observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.Zero); return wait();", false)]
    [InlineData("async Task WaitAsync() { await Task.Yield(); observer.StopCapturingTasks(); } return WaitAsync();", false)]
    [InlineData("Task wait; wait = observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.Zero); return null;", true)]
    [InlineData("observer.StartCapturingTasks(); return null;", true)]
    [InlineData("return observer.IsCapturing;", true)]
    [InlineData("return observer.ToString();", true)]
    [InlineData("return Task.FromResult(observer.IsCapturing);", true)]
    [InlineData("Console.WriteLine(observer.GetType()); return null;", true)]
    [InlineData("this.all.Add(null); observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.Zero); return null;", true)]
    public async Task HandleThatMayBeUsedAfterItsScope_OffersNoCodeFix(string statements, bool isOffered)
    {
        string source = CreateScopeSource("object TestMethod(BiDiDriver driver, bool flag)", statements);
        AnalyzerTestHelpers.CodeActionsResult result = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver006_ObserverDisposalAnalyzer, BiDiDriver006_ObserverDisposalCodeFixProvider>(source, referenceWebDriverBiDi: true);
        Assert.Equal(isOffered ? 1 : 0, result.Actions.Count);
    }

    /// <summary>
    /// Tests that the fix is offered where the work that uses the handle is awaited in its scope.
    /// </summary>
    /// <param name="statements">The statements after the declaration of the handle.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("await observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.Zero);")]
    [InlineData("return await observer.WaitForCapturedTasksAsync(1, TimeSpan.Zero);")]
    [InlineData("await Task.WhenAll(observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.Zero), Task.Delay(1));")]
    [InlineData("Task wait = observer.WaitForCapturedTasksCompleteAsync(1, TimeSpan.Zero); await wait;")]
    public async Task HandleUsedByAwaitedWork_OffersTheFix(string statements)
    {
        string source = CreateScopeSource("async Task<object> TestMethod(BiDiDriver driver, bool flag)", statements + " return null;");
        AnalyzerTestHelpers.CodeActionsResult result = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver006_ObserverDisposalAnalyzer, BiDiDriver006_ObserverDisposalCodeFixProvider>(source, referenceWebDriverBiDi: true);
        Assert.Single(result.Actions);
    }

    private static string CreateScopeSource(string signature, string statements)
    {
        return $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            public class TestClass
            {
                private readonly List<Task> all = new List<Task>();
                private Task pending;

                private Task Pending { get; set; }

                public {{signature}}
                {
                    EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                    {{statements}}
                }
            }
            """;
    }
}
