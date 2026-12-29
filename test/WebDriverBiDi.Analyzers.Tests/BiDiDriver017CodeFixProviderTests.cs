// <copyright file="BiDiDriver017CodeFixProviderTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver017 code fix provider.
/// </summary>
public class BiDiDriver017CodeFixProviderTests
{
    /// <summary>
    /// Tests that the code fix correctly applies ??= to the receiver.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task BelowCSharp8_ReportsNothingSoTheFixIsNeverAskedFor()
    {
        // The fix emits ??=, which is C# 8, and offers no fallback for older language versions, so the
        // analyzer does not report below it. The rule reads the property's declared annotation, which
        // metadata carries whatever the consumer's language version or nullable context, so the guard
        // is explicit rather than a side effect of the annotation being invisible.
        string testCode = """
            using System.Collections.Generic;
            using WebDriverBiDi.UserAgentClientHints;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        ClientHintsMetadata parameters = new ClientHintsMetadata();
                        parameters.Brands.Add(new BrandVersion("brand", "1"));
                    }
                }
            }
            """;

        (IReadOnlyList<CodeAction> actions, Document _) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver017_NullableListAddAnalyzer, BiDiDriver017_NullableListAddCodeFixProvider>(
            testCode,
            referenceWebDriverBiDi: true,
            languageVersion: LanguageVersion.CSharp7_3);

        Assert.Empty(actions);
    }

    [Fact]
    public async Task CodeFix_WrapsReceiverWithNullCoalescing()
    {
        string testCode = """
            #nullable enable
            using System.Collections.Generic;
            using WebDriverBiDi.UserAgentClientHints;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        ClientHintsMetadata parameters = new ClientHintsMetadata();
                        {|#0:parameters.Brands|}.Add(new BrandVersion("brand", "1"));
                    }
                }
            }
            """;

        string fixedCode = """
            #nullable enable
            using System.Collections.Generic;
            using WebDriverBiDi.UserAgentClientHints;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        ClientHintsMetadata parameters = new ClientHintsMetadata();
                        (parameters.Brands ??= new List<BrandVersion>()).Add(new BrandVersion("brand", "1"));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("BrandVersion", "Brands");

        RealAssemblyCodeFixTest<BiDiDriver017_NullableListAddAnalyzer, BiDiDriver017_NullableListAddCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task NullableListOnUnrelatedType_NoDiagnostic()
    {
        // A nullable List<?>.Add() call on a class that does not inherit from
        // CommandParameters should not trigger BIDI017.
        string testCode = """
            #nullable enable
            using System.Collections.Generic;

            namespace TestApp
            {
                public class MyClass
                {
                    public List<string>? Items { get; set; }
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        var obj = new MyClass();
                        obj.Items?.Add("item");
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that the element type of the new list is qualified when the file does not import its namespace, so the fixed code compiles; the message still names the type minimally.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_QualifiesElementTypeWhenItsNamespaceIsNotImported()
    {
        string testCode = """
            #nullable enable
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        WebDriverBiDi.Network.ContinueRequestCommandParameters parameters = new("request");
                        {|#0:parameters.Headers|}.Add(new WebDriverBiDi.Network.Header("name", "value"));
                    }
                }
            }
            """;

        string fixedCode = """
            #nullable enable
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        WebDriverBiDi.Network.ContinueRequestCommandParameters parameters = new("request");
                        (parameters.Headers ??= new List<WebDriverBiDi.Network.Header>()).Add(new WebDriverBiDi.Network.Header("name", "value"));
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Header", "Headers");

        RealAssemblyCodeFixTest<BiDiDriver017_NullableListAddAnalyzer, BiDiDriver017_NullableListAddCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected0);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CodeFix_ReceiverStartingWithCallOrAfterDirective_RewritesTheReceiverOnly()
    {
        string testCode = """
            #nullable enable
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly Factory factory = new Factory();

                    public void TestMethod(Header header)
                    {
                        {|#0:GetParameters().Headers|}.Add(header);
                        {|#1:this.factory.Create().Headers|}.Add(header);
            #if true
                        {|#2:GetParameters().Headers|}.Add(header);
            #endif
                    }

                    private static ContinueRequestCommandParameters GetParameters() => new ContinueRequestCommandParameters("requestId");
                }

                public class Factory
                {
                    public ContinueRequestCommandParameters Create() => new ContinueRequestCommandParameters("requestId");
                }
            }
            """;

        string fixedCode = """
            #nullable enable
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    private readonly Factory factory = new Factory();

                    public void TestMethod(Header header)
                    {
                        (GetParameters().Headers ??= new System.Collections.Generic.List<Header>()).Add(header);
                        (this.factory.Create().Headers ??= new System.Collections.Generic.List<Header>()).Add(header);
            #if true
                        (GetParameters().Headers ??= new System.Collections.Generic.List<Header>()).Add(header);
            #endif
                    }

                    private static ContinueRequestCommandParameters GetParameters() => new ContinueRequestCommandParameters("requestId");
                }

                public class Factory
                {
                    public ContinueRequestCommandParameters Create() => new ContinueRequestCommandParameters("requestId");
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver017_NullableListAddAnalyzer, BiDiDriver017_NullableListAddCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        for (int location = 0; location < 3; location++)
        {
            testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(location).WithArguments("Header", "Headers"));
        }

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that no fix is offered for a receiver reached through a conditional access, which cannot be assigned.
    /// </summary>
    /// <param name="call">The call that adds to the list.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("parameters?.Headers.Add(header);")]
    [InlineData("holder?.Parameters.Headers.Add(header);")]
    [InlineData("holders?[0].Parameters.Headers.Add(header);")]
    public async Task CodeFix_ReceiverThroughConditionalAccess_NotOffered(string call)
    {
        string testCode = $$"""
            #nullable enable
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(ContinueRequestCommandParameters? parameters, Holder? holder, Holder[]? holders, Header header)
                    {
                        {{call}}
                    }
                }

                public class Holder
                {
                    public ContinueRequestCommandParameters Parameters { get; } = new ContinueRequestCommandParameters("requestId");
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver017_NullableListAddAnalyzer, BiDiDriver017_NullableListAddCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests that a null-forgiving operator on the receiver, which may not be assigned through, is dropped along with
    /// the parentheses around it.
    /// </summary>
    /// <param name="receiver">The receiver of the call.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("parameters.Headers!")]
    [InlineData("(parameters.Headers!)")]
    [InlineData("(parameters.Headers)")]
    public async Task CodeFix_WrappedReceiver_AssignsTheProperty(string receiver)
    {
        string testCode = $$"""
            #nullable disable
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(ContinueRequestCommandParameters parameters, Header header)
                    {
                        // Adds one header.
                        {|#0:{{receiver}}|}.Add(header);
                    }
                }
            }
            """;

        RealAssemblyCodeFixTest<BiDiDriver017_NullableListAddAnalyzer, BiDiDriver017_NullableListAddCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = testCode.Replace($"{{|#0:{receiver}|}}.Add", "(parameters.Headers ??= new System.Collections.Generic.List<Header>()).Add", StringComparison.Ordinal),
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Header", "Headers"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }
}
