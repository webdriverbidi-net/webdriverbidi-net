// <copyright file="BiDiDriver037CodeFixProviderTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver037 code fix provider.
/// </summary>
public class BiDiDriver037CodeFixProviderTests
{
    [Fact]
    public async Task CodeFix_AddsJsonIncludeAttribute()
    {
        string testCode = """
            using System.Text.Json.Serialization;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record MyResult : CommandResult
                {
                    [JsonPropertyName("value")]
                    public string {|#0:Value|} { get; internal set; } = string.Empty;
                }
            }
            """;

        string fixedCode = """
            using System.Text.Json.Serialization;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record MyResult : CommandResult
                {
                    [JsonPropertyName("value")]
                    [JsonInclude]
                    public string Value { get; internal set; } = string.Empty;
                }
            }
            """;

        await VerifyFixAsync(testCode, fixedCode, "Value", "value", "its setter is not public", "MyResult");
    }

    [Fact]
    public async Task CodeFix_QualifiesTheAttributeWhenTheNamespaceIsNotImported()
    {
        // The name attribute is written out in full, which is the one sign available here that the
        // attribute namespace may not be in scope; the fix writes its own attribute the same way
        // rather than adding a using directive the file may not want.
        string testCode = """
            using WebDriverBiDi;

            namespace TestApp
            {
                public record MyResult : CommandResult
                {
                    [System.Text.Json.Serialization.JsonPropertyName("value")]
                    public string {|#0:Value|} { get; internal set; } = string.Empty;
                }
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;

            namespace TestApp
            {
                public record MyResult : CommandResult
                {
                    [System.Text.Json.Serialization.JsonPropertyName("value")]
                    [System.Text.Json.Serialization.JsonInclude]
                    public string Value { get; internal set; } = string.Empty;
                }
            }
            """;

        await VerifyFixAsync(testCode, fixedCode, "Value", "value", "its setter is not public", "MyResult");
    }

    /// <summary>
    /// Tests that the attribute is qualified where only the name attribute is imported, under an alias.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CodeFix_QualifiesTheAttributeWhenOnlyTheNameAttributeIsImported()
    {
        string testCode = """
            using WebDriverBiDi;
            using JsonPropertyName = System.Text.Json.Serialization.JsonPropertyNameAttribute;

            public record MyResult : CommandResult
            {
                [JsonPropertyName("value")]
                public string {|#0:Value|} { get; internal set; } = string.Empty;
            }
            """;

        string fixedCode = """
            using WebDriverBiDi;
            using JsonPropertyName = System.Text.Json.Serialization.JsonPropertyNameAttribute;

            public record MyResult : CommandResult
            {
                [JsonPropertyName("value")]
                [System.Text.Json.Serialization.JsonInclude]
                public string Value { get; internal set; } = string.Empty;
            }
            """;

        await VerifyFixAsync(testCode, fixedCode, "Value", "value", "its setter is not public", "MyResult");
    }

    [Fact]
    public async Task CodeFix_KeepsTheDocumentationCommentAboveTheProperty()
    {
        string testCode = """
            using System.Text.Json.Serialization;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record MyResult : CommandResult
                {
                    /// <summary>
                    /// Gets the value the remote end sent.
                    /// </summary>
                    [JsonPropertyName("value")]
                    public string {|#0:Value|} { get; internal set; } = string.Empty;
                }
            }
            """;

        string fixedCode = """
            using System.Text.Json.Serialization;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record MyResult : CommandResult
                {
                    /// <summary>
                    /// Gets the value the remote end sent.
                    /// </summary>
                    [JsonPropertyName("value")]
                    [JsonInclude]
                    public string Value { get; internal set; } = string.Empty;
                }
            }
            """;

        await VerifyFixAsync(testCode, fixedCode, "Value", "value", "its setter is not public", "MyResult");
    }

    /// <summary>
    /// Tests that a partial property is fixed on the part that carries the name attribute, whichever
    /// part that is.
    /// </summary>
    /// <param name="definitionAttributes">The attributes written on the defining part.</param>
    /// <param name="implementationAttributes">The attributes written on the implementing part.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("[JsonPropertyName(\"value\")] ", "")]
    [InlineData("", "[JsonPropertyName(\"value\")] ")]
    public async Task PartialProperty_AddsJsonIncludeToThePartWithTheNameAttribute(string definitionAttributes, string implementationAttributes)
    {
        const string Template = """
            using System.Text.Json.Serialization;
            using WebDriverBiDi;

            namespace TestApp
            {
                public partial record MyResult : CommandResult
                {
                    DEFINITIONpublic partial string Value { get; internal set; }
                }

                public partial record MyResult
                {
                    IMPLEMENTATIONpublic partial string Value { get => string.Empty; internal set { } }
                }
            }
            """;

        // A diagnostic on a symbol with two declarations is not local to either, which the fix-verification
        // framework rejects, so the provider is invoked directly.
        bool onDefinition = definitionAttributes.Length > 0;
        string testCode = Template
            .Replace("DEFINITION", definitionAttributes, StringComparison.Ordinal)
            .Replace("IMPLEMENTATION", implementationAttributes, StringComparison.Ordinal);
        string fixedCode = Template
            .Replace("DEFINITION", onDefinition ? "[JsonPropertyName(\"value\")][JsonInclude] " : string.Empty, StringComparison.Ordinal)
            .Replace("IMPLEMENTATION", onDefinition ? string.Empty : "[JsonPropertyName(\"value\")][JsonInclude] ", StringComparison.Ordinal);

        (IReadOnlyList<CodeAction> actions, Document document) = await AnalyzerTestHelpers.GetCodeActionsAsync<BiDiDriver037_UnsettableDeserializedPropertyAnalyzer, BiDiDriver037_UnsettableDeserializedPropertyCodeFixProvider>(testCode, referenceWebDriverBiDi: true);

        CodeAction action = Assert.Single(actions);
        Assert.Equal(fixedCode, await AnalyzerTestHelpers.ApplyCodeActionAsync(action, document));
    }

    /// <summary>
    /// Tests that whatever is written between the last attribute and the declaration appears once in the fixed code.
    /// </summary>
    /// <param name="separator">The line between the attribute and the declaration.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("        // The raw value.")]
    [InlineData("#pragma warning disable CS0649")]
    public async Task TriviaBetweenAttributeAndDeclaration_IsNotRepeated(string separator)
    {
        string testCode = $$"""
            using System.Text.Json.Serialization;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record MyResult : CommandResult
                {
                    [JsonPropertyName("value")]
            {{separator}}
                    public string {|#0:Value|} { get; internal set; } = string.Empty;
                }
            }
            """;

        string fixedCode = $$"""
            using System.Text.Json.Serialization;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record MyResult : CommandResult
                {
                    [JsonPropertyName("value")]
            {{separator}}
                    [JsonInclude]
                    public string Value { get; internal set; } = string.Empty;
                }
            }
            """;

        await VerifyFixAsync(testCode, fixedCode, "Value", "value", "its setter is not public", "MyResult");
    }

    /// <summary>
    /// Tests that no fix is offered when a conditional directive separates the attribute from the declaration.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ConditionalDirectiveBetweenAttributeAndDeclaration_OffersNoCodeFix()
    {
        string testCode = """
            using System.Text.Json.Serialization;
            using WebDriverBiDi;

            namespace TestApp
            {
                public record MyResult : CommandResult
                {
                    [JsonPropertyName("value")]
            #if true
                    public string Value { get; internal set; } = string.Empty;
            #endif
                }
            }
            """;

        await AnalyzerTestHelpers.AssertNoCodeActionAsync<BiDiDriver037_UnsettableDeserializedPropertyAnalyzer, BiDiDriver037_UnsettableDeserializedPropertyCodeFixProvider>(testCode);
    }

    /// <summary>
    /// Tests FixableDiagnosticIds contains BIDI037.
    /// </summary>
    [Fact]
    public void FixableDiagnosticIds_ContainsBIDI037()
    {
        BiDiDriver037_UnsettableDeserializedPropertyCodeFixProvider provider = new();
        ImmutableArray<string> ids = provider.FixableDiagnosticIds;

        Assert.Single(ids);
        Assert.Equal(BiDiDriver037_UnsettableDeserializedPropertyAnalyzer.DiagnosticId, ids[0]);
    }

    /// <summary>
    /// Tests GetFixAllProvider returns the batch fixer.
    /// </summary>
    [Fact]
    public void GetFixAllProvider_ReturnsBatchFixer()
    {
        BiDiDriver037_UnsettableDeserializedPropertyCodeFixProvider provider = new();
        FixAllProvider fixAllProvider = provider.GetFixAllProvider();

        Assert.NotNull(fixAllProvider);
        Assert.Equal(WellKnownFixAllProviders.BatchFixer, fixAllProvider);
    }

    private static async Task VerifyFixAsync(string testCode, string fixedCode, params object[] arguments)
    {
        DiagnosticResult expected = new DiagnosticResult(BiDiDriver037_UnsettableDeserializedPropertyAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments(arguments);

        RealAssemblyCodeFixTest<BiDiDriver037_UnsettableDeserializedPropertyAnalyzer, BiDiDriver037_UnsettableDeserializedPropertyCodeFixProvider> testState = new()
        {
            TestCode = testCode,
            FixedCode = fixedCode,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }
}
