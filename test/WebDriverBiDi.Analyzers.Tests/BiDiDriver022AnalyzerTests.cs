// <copyright file="BiDiDriver022AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Testing;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Tests for the BiDiDriver022 analyzer.
/// </summary>
public class BiDiDriver022AnalyzerTests
{
    // -----------------------------------------------------------------------
    // Positive cases — should report BIDI022
    // -----------------------------------------------------------------------

    [Fact]
    public async Task IndexerAssignment_OnCommandParametersAdditionalData_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters();
                        {|#0:cmd.AdditionalData["ext"] = new System.Uri("https://example.com")|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("GetTreeCommandParameters", "AdditionalData");

        await VerifyAsync(testCode, expected);
    }

    [Fact]
    public async Task AddMethod_OnCommandParametersAdditionalData_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters();
                        {|#0:cmd.AdditionalData.Add("ext", new System.Uri("https://example.com"))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("GetTreeCommandParameters", "AdditionalData");

        await VerifyAsync(testCode, expected);
    }

    [Fact]
    public async Task TryAddMethod_OnCommandParametersAdditionalData_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters();
                        {|#0:cmd.AdditionalData.TryAdd("ext", new System.Uri("https://example.com"))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("GetTreeCommandParameters", "AdditionalData");

        await VerifyAsync(testCode, expected);
    }

    [Fact]
    public async Task IndexerAssignment_OnStoragePartialCookieAdditionalData_ReportsWarning()
    {
        // Verifies that the analyzer also fires for non-CommandParameters types that expose
        // a Dictionary<string, object?> AdditionalData property.
        string testCode = """
            using WebDriverBiDi.Network;
            using WebDriverBiDi.Storage;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cookie = new PartialCookie("name", BytesValue.FromString("v"), "example.com");
                        {|#0:cookie.AdditionalData["ext"] = new System.Uri("https://example.com")|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("PartialCookie", "AdditionalData");

        await VerifyAsync(testCode, expected);
    }

    // -----------------------------------------------------------------------
    // Negative cases — should produce no diagnostic
    // -----------------------------------------------------------------------

    [Fact]
    public async Task ReadingAdditionalDataByKey_NoDiagnostic()
    {
        // Reading back a value that was already written should not fire again.
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters();
                        {|#0:cmd.AdditionalData["ext"] = new System.Uri("https://example.com")|};
                        object? val = cmd.AdditionalData["ext"];
                    }
                }
            }
            """;

        // Only the write at #0 fires; the read on the next line does not.
        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("GetTreeCommandParameters", "AdditionalData");

        await VerifyAsync(testCode, expected);
    }

    [Fact]
    public async Task RemoveMethod_OnCommandParametersAdditionalData_NoDiagnostic()
    {
        // Remove does not add a new value, so no AOT risk is introduced.
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters();
                        cmd.AdditionalData.Remove("ext");
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task ClearMethod_OnCommandParametersAdditionalData_NoDiagnostic()
    {
        // Clear removes values; it does not introduce new non-AOT-safe objects.
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters();
                        cmd.AdditionalData.Clear();
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task IteratingAdditionalData_NoDiagnostic()
    {
        string testCode = """
            using System.Collections.Generic;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters();
                        foreach (KeyValuePair<string, object?> pair in cmd.AdditionalData)
                        {
                            _ = pair.Value;
                        }
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task CountProperty_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters();
                        int count = cmd.AdditionalData.Count;
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task ContainsKey_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters();
                        bool has = cmd.AdditionalData.ContainsKey("ext");
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task IndexerAssignment_OnUnrelatedDictionary_NoDiagnostic()
    {
        // A locally-declared Dictionary<string, object?> that is not an AdditionalData property should not fire.
        string testCode = """
            using System.Collections.Generic;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var dict = new Dictionary<string, object?>();
                        dict["key"] = "value";
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task AddMethod_OnUnrelatedDictionary_NoDiagnostic()
    {
        string testCode = """
            using System.Collections.Generic;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var dict = new Dictionary<string, object?>();
                        dict.Add("key", "value");
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task IndexerAssignment_OnPropertyNamed_OtherThanAdditionalData_NoDiagnostic()
    {
        // A property named "Data" (not "AdditionalData") with the same type should NOT fire.
        // This exercises the property.Name != "AdditionalData" guard branch.
        string testCode = """
            using System.Collections.Generic;

            namespace TestNamespace
            {
                public class MyClass
                {
                    public Dictionary<string, object?> Data { get; } = new Dictionary<string, object?>();
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        var obj = new MyClass();
                        obj.Data["key"] = "value";
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task IndexerAssignment_OnAdditionalDataWithWrongValueType_NoDiagnostic()
    {
        // A WebDriverBiDi type whose "AdditionalData" property returns Dictionary<string, string>
        // (not object?) should NOT fire — the value type does not match. Declaring the type in the
        // WebDriverBiDi namespace ensures the declaring-type check passes so this exercises
        // IsDictionaryStringObject returning false.
        string testCode = """
            using System.Collections.Generic;

            namespace WebDriverBiDi.Fakes
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public class MyClass
                {
                    public Dictionary<string, string> AdditionalData { get; } = new Dictionary<string, string>();
                }
            }

            namespace TestNamespace
            {
                using WebDriverBiDi.Fakes;

                public class TestClass
                {
                    public void TestMethod()
                    {
                        var obj = new MyClass();
                        obj.AdditionalData["key"] = "value";
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task IndexerAssignment_ViaParenthesizedExpression_ReportsWarning()
    {
        // Accessing AdditionalData via a parenthesized expression exercises the
        // ReceiverTypeName fallback path (non-MemberAccessExpression receiver).
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters();
                        {|#0:(cmd.AdditionalData)["ext"] = new System.Uri("https://example.com")|};
                    }
                }
            }
            """;

        // The fallback path gets ContainingType.Name of the AdditionalData property symbol,
        // which is the declaring type (CommandParameters), not the concrete type.
        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("GetTreeCommandParameters", "AdditionalData");

        await VerifyAsync(testCode, expected);
    }

    /// <summary>
    /// Tests that accessing a property whose return type is not a named type (e.g. an
    /// array type like T[]) does not trigger BIDI022 — exercises the
    /// "property.Type is not INamedTypeSymbol" guard (line 83).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AdditionalData_PropertyWithArrayReturnType_DoesNotReportDiagnostic()
    {
        // A WebDriverBiDi type whose "AdditionalData" property carries [JsonExtensionData] but returns a
        // plain array rather than Dictionary<string, object?>. It passes the name filter, the namespace
        // test and the attribute test, and is rejected only by the dictionary-shape guard, which is what
        // keeps the rule from reporting a dictionary shape it cannot reason about.
        string testCode = """
            using System.Collections.Generic;
            using System.Text.Json.Serialization;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public abstract class CommandParameters
                {
                    // AdditionalData returning an array — not an INamedTypeSymbol path
                    [JsonExtensionData]
                    public string[] AdditionalData { get; } = new string[4];
                }

                public class GetTreeCommandParameters : CommandParameters
                {
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod()
                    {
                        GetTreeCommandParameters cmd = new GetTreeCommandParameters();
                        cmd.AdditionalData[0] = "value";
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    /// <summary>
    /// Tests that an invocation (e.g. Add) on an expression that is not a member access
    /// does not report a diagnostic — exercises the invocation.Expression is not
    /// MemberAccessExpressionSyntax guard in AnalyzeInvocation (line 157).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AdditionalDataAdd_NotMemberAccess_DoesNotReportDiagnostic()
    {
        // Invoke Add through a local variable, not a member access chain.
        string testCode = """
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        Dictionary<string, object?> dict = new Dictionary<string, object?>();
                        // Direct local variable call — not a member-access expression
                        dict.Add("key", "value");
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    /// <summary>
    /// Tests that an AdditionalData property returning a non-Dictionary type does not
    /// fire — exercises the IsDictionaryStringObject false branch (line 80).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AdditionalData_WithNonDictionaryType_DoesNotReportDiagnostic()
    {
        string testCode = """
            using System.Collections.Generic;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public abstract class CommandParameters
                {
                    // AdditionalData returning List, not Dictionary — IsDictionaryStringObject returns false.
                    public List<string> AdditionalData { get; } = new();
                }

                public class GetTreeCommandParameters : CommandParameters { }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod()
                    {
                        GetTreeCommandParameters cmd = new GetTreeCommandParameters();
                        cmd.AdditionalData.Add("value");
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }


    /// <summary>
    /// Tests that calling a non-Add method (e.g. Clear) on AdditionalData does not fire —
    /// exercises the !ValueAddingMethodNames.Contains false branch (line 149).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AdditionalData_Clear_DoesNotReportDiagnostic()
    {
        string testCode = """
            using System.Collections.Generic;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public abstract class CommandParameters
                {
                    public Dictionary<string, object?> AdditionalData { get; } = new();
                }

                public class GetTreeCommandParameters : CommandParameters { }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod()
                    {
                        GetTreeCommandParameters cmd = new GetTreeCommandParameters();
                        // Clear is not in ValueAddingMethodNames — no diagnostic.
                        cmd.AdditionalData.Clear();
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    /// <summary>
    /// Tests that invoking a non-member-access expression (e.g. a delegate variable) named
    /// "Add" does not fire — exercises invocation.Expression is not MemberAccessExpressionSyntax
    /// true path (line 145 branch 1).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task DelegateAdd_NotMemberAccess_DoesNotReportDiagnostic()
    {
        string testCode = """
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        // Invocation where Expression is NOT MemberAccessExpressionSyntax.
                        Action<string> Add = s => { };
                        Add("value");
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    /// <summary>
    /// Tests that a property named <c>AdditionalData</c> whose type is an array rather than a
    /// dictionary is not flagged — exercises the non-INamedTypeSymbol property-type path.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ArrayTypedAdditionalDataProperty_DoesNotReportDiagnostic()
    {
        string testCode = """
            #nullable enable
            namespace TestApp
            {
                public class NotCommandParameters
                {
                    // Named AdditionalData, but the type is an array, not Dictionary<string, object?>.
                    public object?[] AdditionalData { get; } = new object?[4];
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        NotCommandParameters parameters = new NotCommandParameters();
                        parameters.AdditionalData[0] = "value";
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task IndexerAssignment_OnUserTypeAdditionalData_NoDiagnostic()
    {
        // A user's own type that merely has an AdditionalData property of the same shape is not a
        // WebDriverBiDi received-data type, so mutating it must not be flagged.
        string testCode = """
            #nullable enable
            using System.Collections.Generic;

            namespace TestNamespace
            {
                public class MyType
                {
                    public Dictionary<string, object?> AdditionalData { get; } = new();
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        var thing = new MyType();
                        thing.AdditionalData["ext"] = "value";
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task IndexerAssignment_OnUserTypeInNamespaceWithLibraryPrefix_NoDiagnostic()
    {
        // A user's own AdditionalData dictionary on a type in a namespace that merely
        // begins with the library's root namespace name (here, WebDriverBiDiExtensions)
        // is not the library's Extensible plumbing and must not be branded with this
        // library's diagnostic.
        string testCode = """
            using System.Collections.Generic;

            namespace WebDriverBiDiExtensions
            {
                public class UserExtensibleType
                {
                    public Dictionary<string, object?> AdditionalData { get; } = new Dictionary<string, object?>();
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        UserExtensibleType userValue = new UserExtensibleType();
                        userValue.AdditionalData["ext"] = "value";
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    /// <summary>
    /// Tests that the nested object-initializer spelling <c>AdditionalData = { ["key"] = value }</c> is reported once per element.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task IndexerElementInitializer_OnAdditionalData_ReportsWarningPerElement()
    {
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters
                        {
                            AdditionalData =
                            {
                                {|#0:["first"] = new System.Uri("https://example.com")|},
                                {|#1:["second"] = new System.Uri("https://example.com")|},
                            },
                        };
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("GetTreeCommandParameters", "AdditionalData");

        DiagnosticResult expected1 = new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(1)
            .WithArguments("GetTreeCommandParameters", "AdditionalData");

        await VerifyAsync(testCode, expected0, expected1);
    }

    /// <summary>
    /// Tests that the nested collection-initializer spelling <c>AdditionalData = { { "key", value } }</c> is reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task CollectionElementInitializer_OnAdditionalData_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters
                        {
                            AdditionalData = { {|#0:{ "ext", new System.Uri("https://example.com") }|} },
                        };
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("GetTreeCommandParameters", "AdditionalData");

        await VerifyAsync(testCode, expected0);
    }

    /// <summary>
    /// Tests that an AdditionalData initializer nested inside a member initializer (<c>Cookie = { AdditionalData = { ... } }</c>) is reported, naming the member's type.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NestedMemberInitializer_OnAdditionalData_ReportsWarningNamingMemberType()
    {
        string testCode = """
            using WebDriverBiDi.Network;
            using WebDriverBiDi.Storage;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new SetCookieCommandParameters(new PartialCookie("name", BytesValue.FromString("value"), "example.com"))
                        {
                            Cookie =
                            {
                                AdditionalData = { {|#0:["ext"] = new System.Uri("https://example.com")|} },
                            },
                        };
                    }
                }
            }
            """;

        DiagnosticResult expected0 = new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("PartialCookie", "AdditionalData");

        await VerifyAsync(testCode, expected0);
    }

    /// <summary>
    /// Tests that an ordinary member initializer, and an initializer assigning some other property, are not reported.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task PropertyAssignmentInInitializer_OtherThanAdditionalData_NoDiagnostic()
    {
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters
                        {
                            MaxDepth = 2,
                        };
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    /// <summary>
    /// Tests that a null-forgiving receiver is still recognized, so peeling that wrapper matches what
    /// binding the receiver would have resolved to.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task IndexerAssignment_ViaNullForgivingReceiver_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters();
                        {|#0:cmd.AdditionalData!["ext"] = new System.Uri("https://example.com")|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("GetTreeCommandParameters", "AdditionalData");

        await VerifyAsync(testCode, expected);
    }

    /// <summary>
    /// Tests that a local variable that merely shares the name is not reported: the name test is a
    /// cheap filter, and what the receiver actually binds to still decides.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task IndexerAssignment_OnLocalNamedAdditionalData_DoesNotReportDiagnostic()
    {
        string testCode = """
            using System.Collections.Generic;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        Dictionary<string, object?> AdditionalData = new Dictionary<string, object?>();
                        AdditionalData["ext"] = "value";
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    /// <summary>
    /// Tests that a null-conditional receiver, whose member is written as a member binding, is
    /// recognized.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task IndexerAssignment_ViaConditionalAccessReceiver_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        GetTreeCommandParameters? cmd = new GetTreeCommandParameters();
                        cmd?{|#0:.AdditionalData["ext"] = new System.Uri("https://example.com")|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("GetTreeCommandParameters", "AdditionalData");

        await VerifyAsync(testCode, expected);
    }

    /// <summary>
    /// Tests that a receiver that names no member at all, such as the result of a call, is rejected
    /// without binding it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task IndexerAssignment_OnCallResult_DoesNotReportDiagnostic()
    {
        string testCode = """
            using System.Collections.Generic;

            namespace TestNamespace
            {
                public class TestClass
                {
                    private Dictionary<string, object?> GetData() => new Dictionary<string, object?>();

                    public void TestMethod()
                    {
                        this.GetData()["ext"] = "value";
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    /// <summary>
    /// Tests that <c>CapabilityRequest.AdditionalCapabilities</c> is reported. It carries
    /// <c>[JsonExtensionData]</c> and so shares the reflection-serialization hazard, but the rule
    /// previously keyed on the name <c>AdditionalData</c> and left it alone.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task IndexerAssignment_OnAdditionalCapabilities_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        CapabilityRequest capabilities = new CapabilityRequest();
                        {|#0:capabilities.AdditionalCapabilities["vendor:option"] = new System.Uri("https://example.com")|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("CapabilityRequest", "AdditionalCapabilities");

        await VerifyAsync(testCode, expected);
    }

    /// <summary>
    /// Tests that <c>Command.AdditionalCommandProperties</c> is reported, through the <c>Add</c> form.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddMethod_OnAdditionalCommandProperties_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi.Protocol;
            using WebDriverBiDi.Session;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        Command command = new Command(1, new StatusCommandParameters());
                        {|#0:command.AdditionalCommandProperties.Add("vendor:option", new System.Uri("https://example.com"))|};
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId,
            DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Command", "AdditionalCommandProperties");

        await VerifyAsync(testCode, expected);
    }

    /// <summary>
    /// Tests that an extension-data property whose type is a named generic other than
    /// <c>Dictionary&lt;string, object?&gt;</c> is not reported. The dictionary-shape guard is what
    /// decides this, and only a named type reaches it.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ExtensionData_PropertyWithOtherDictionaryValueType_DoesNotReportDiagnostic()
    {
        string testCode = """
            using System.Collections.Generic;
            using System.Text.Json.Serialization;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public abstract class CommandParameters
                {
                    [JsonExtensionData]
                    public Dictionary<string, string> AdditionalData { get; } = new Dictionary<string, string>();
                }

                public class GetTreeCommandParameters : CommandParameters
                {
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod()
                    {
                        GetTreeCommandParameters cmd = new GetTreeCommandParameters();
                        cmd.AdditionalData["ext"] = "value";
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task ConsumerTypeInNamespaceUnderLibraryName_ReportsNothing()
    {
        // A consumer's own extension data in a namespace under WebDriverBiDi is nothing the library sends.
        string testCode = """
            using System.Collections.Generic;
            using System.Text.Json.Serialization;

            namespace WebDriverBiDi.Contrib
            {
                public class Envelope
                {
                    [JsonExtensionData]
                    public Dictionary<string, object?> AdditionalData { get; } = new();
                }

                public class TestClass
                {
                    public void TestMethod(Envelope envelope)
                    {
                        envelope.AdditionalData["key"] = 1;
                    }
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    [Fact]
    public async Task ValuesOfTypesTheLibraryRegisters_NoDiagnostic()
    {
        // The library's own context registers these types, so they need nothing; a value typed object may hold any type,
        // and a write whose value cannot be read is reported as before.
        string testCode = """
            using System;
            using System.Collections.Generic;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod(int? maybe, object anything)
                    {
                        var cmd = new GetTreeCommandParameters();
                        cmd.AdditionalData["string"] = "text";
                        cmd.AdditionalData["bool"] = true;
                        cmd.AdditionalData["int"] = 1;
                        cmd.AdditionalData["long"] = 1L;
                        cmd.AdditionalData["uint"] = 1U;
                        cmd.AdditionalData["ulong"] = 1UL;
                        cmd.AdditionalData["double"] = 1.5;
                        cmd.AdditionalData["decimal"] = 1.5M;
                        cmd.AdditionalData["date"] = DateTime.UnixEpoch;
                        cmd.AdditionalData["nullable"] = maybe;
                        cmd.AdditionalData["null"] = null;
                        cmd.AdditionalData["list"] = new List<object?>();
                        cmd.AdditionalData["map"] = new Dictionary<string, object?>();
                        cmd.AdditionalData.Add(value: 1, key: "named");
                        cmd.AdditionalData.TryAdd("pair", "text");
                        var initialized = new GetTreeCommandParameters { AdditionalData = { ["a"] = 1 } };
                        var paired = new GetTreeCommandParameters { AdditionalData = { { "b", "text" } } };

                        {|#0:cmd.AdditionalData["object"] = anything|};
                        cmd.AdditionalData["strings"] = new List<string>();
                        {|#1:cmd.AdditionalData["number"] = 1.5F|};
                        var erroneous = new GetTreeCommandParameters { AdditionalData = { {|#2:{|CS7036:{ "c" }|}|} } };
                        {|#3:cmd.AdditionalData["array"] = new int[0]|};
                        {|#4:cmd.AdditionalData["characters"] = new char[0]|};
                        {|#5:cmd.AdditionalData["counts"] = new Dictionary<string, int>()|};
                        {|#6:cmd.AdditionalData.{|CS7036:Add|}("unbound")|};
                    }
                }
            }
            """;

        await VerifyAsync(
            testCode,
            new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("GetTreeCommandParameters", "AdditionalData"),
            new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(1).WithArguments("GetTreeCommandParameters", "AdditionalData"),
            new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(2).WithArguments("GetTreeCommandParameters", "AdditionalData"),
            new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(3).WithArguments("GetTreeCommandParameters", "AdditionalData"),
            new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(4).WithArguments("GetTreeCommandParameters", "AdditionalData"),
            new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(5).WithArguments("GetTreeCommandParameters", "AdditionalData"),
            new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(6).WithArguments("GetTreeCommandParameters", "AdditionalData"));
    }

    [Fact]
    public async Task ValueWithNoType_ReportsWarning()
    {
        string testCode = """
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        var cmd = new GetTreeCommandParameters();
                        {|#0:cmd.AdditionalData["lambda"] = x {|CS8917:=>|} x|};
                    }
                }
            }
            """;

        await VerifyAsync(
            testCode,
            new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("GetTreeCommandParameters", "AdditionalData"));
    }

    /// <summary>
    /// Tests that a consumer's own Add extension method, which has no value parameter, is reported as a write whose
    /// value cannot be read rather than making the analyzer throw.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddExtensionMethodWithNoValueParameter_ReportsWarning()
    {
        string testCode = """
            using System.Collections.Generic;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public static class DictionaryExtensions
                {
                    public static void Add(this Dictionary<string, object?> dictionary, KeyValuePair<string, object?> pair)
                    {
                        dictionary[pair.Key] = pair.Value;
                    }
                }

                public class TestClass
                {
                    public void TestMethod(GetTreeCommandParameters cmd, KeyValuePair<string, object?> pair)
                    {
                        {|#0:cmd.AdditionalData.Add(pair)|};
                    }
                }
            }
            """;

        await VerifyAsync(
            testCode,
            new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("GetTreeCommandParameters", "AdditionalData"));
    }

    /// <summary>
    /// Tests that the message names the type of the receiver however the access is wrapped, and the declaring type
    /// only for an unqualified access, which has no receiver.
    /// </summary>
    /// <param name="write">The write, with the reported expression marked.</param>
    /// <param name="typeName">The type the message names.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("{|#0:cmd.AdditionalData[\"k\"] = uri|};", "GetTreeCommandParameters")]
    [InlineData("{|#0:cmd!.AdditionalData![\"k\"] = uri|};", "GetTreeCommandParameters")]
    [InlineData("{|#0:((cmd).AdditionalData)[\"k\"] = uri|};", "GetTreeCommandParameters")]
    [InlineData("{|#0:(cmd!.AdditionalData)!.Add(\"k\", uri)|};", "GetTreeCommandParameters")]
    [InlineData("maybe?{|#0:.AdditionalData![\"k\"] = uri|};", "GetTreeCommandParameters")]
    [InlineData("holder?.Inner?{|#0:.AdditionalData.Add(\"k\", uri)|};", "GetTreeCommandParameters")]
    [InlineData("holder?{|#0:.Inner.AdditionalData.Add(\"k\", uri)|};", "GetTreeCommandParameters")]
    public async Task WrappedReceiver_MessageNamesTheReceiverType(string write, string typeName)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi.BrowsingContext;

            namespace TestNamespace
            {
                public class Holder
                {
                    public GetTreeCommandParameters? Inner { get; set; }
                }

                public class TestClass
                {
                    public void TestMethod(GetTreeCommandParameters cmd, GetTreeCommandParameters? maybe, Holder? holder, Uri uri)
                    {
                        {{write}}
                    }
                }
            }
            """;

        await VerifyAsync(
            testCode,
            new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments(typeName, "AdditionalData"));
    }

    /// <summary>
    /// Tests that an unqualified write inside a derived parameters type, which has no receiver, names the type that
    /// declares the dictionary.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task UnqualifiedWriteInsideDerivedType_MessageNamesTheDeclaringType()
    {
        string testCode = """
            using System;
            using WebDriverBiDi;

            namespace TestNamespace
            {
                public class CustomParameters : CommandParameters<EmptyResult>
                {
                    public override string MethodName => "custom.command";

                    public void SetLink(Uri uri)
                    {
                        {|#0:AdditionalData["link"] = uri|};
                    }
                }
            }
            """;

        await VerifyAsync(
            testCode,
            new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("CommandParameters", "AdditionalData"));
    }

    /// <summary>
    /// Tests that a null value needs no registration however it is written.
    /// </summary>
    /// <param name="expression">The expression under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("null!")]
    [InlineData("(object?)null")]
    [InlineData("default")]
    [InlineData("default(object)")]
    [InlineData("(Uri?)null")]
    public async Task NullValue_NoDiagnostic(string expression)
    {
        string testCode = $$"""
            using System;
            using WebDriverBiDi.BrowsingContext;

            public class TestClass
            {
                public void TestMethod(GetTreeCommandParameters parameters)
                {
                    parameters.AdditionalData["key"] = {{expression}};
                }
            }
            """;

        await VerifyAsync(testCode);
    }

    /// <summary>
    /// Tests that the wrappers and conditional accesses an extension-data dictionary is written with do not hide a
    /// write to it.
    /// </summary>
    /// <param name="statement">The statement under test.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("parameters.AdditionalData?{|#0:.Add(\"key\", new int[0])|};")]
    [InlineData("parameters?.AdditionalData?{|#0:.TryAdd(\"key\", new int[0])|};")]
    [InlineData("(parameters.AdditionalData!)?{|#0:.Add(\"key\", new int[0])|};")]
    public async Task DictionaryReachedThroughWrappersOrConditionalAccess_ReportsWarning(string statement)
    {
        string testCode = $$"""
            using WebDriverBiDi.BrowsingContext;

            public class TestClass
            {
                public void TestMethod(GetTreeCommandParameters parameters)
                {
                    {{statement}}
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("GetTreeCommandParameters", "AdditionalData");

        await VerifyAsync(testCode, expected);
    }

    /// <summary>
    /// Tests that nothing is reported where the serializer can use reflection.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ProjectWithoutAotOrTrimming_NoDiagnostic()
    {
        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver022_AdditionalDataMutationAnalyzer>(CreateSource("parameters.AdditionalData[\"key\"] = new Uri(\"https://example.com\");"));
    }

    /// <summary>
    /// Tests that a value of a type one of the project's own contexts covers is not reported, and that one of any
    /// other type is, whichever way it is written.
    /// </summary>
    /// <param name="statement">The statement under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("parameters.AdditionalData[\"key\"] = new Payload();")]
    [InlineData("parameters.AdditionalData[\"key\"] ??= new Payload();")]
    [InlineData("parameters.AdditionalData[\"key\"] = new Part();")]
    [InlineData("parameters.AdditionalData[\"key\"] = new Payload[0];")]
    [InlineData("parameters.AdditionalData[\"key\"] = new Optional();")]
    [InlineData("{|#0:parameters.AdditionalData[\"key\"] = new Ignored()|};")]
    [InlineData("{|#0:parameters.AdditionalData[\"key\"] = new Part[0]|};")]
    [InlineData("{|#0:parameters.AdditionalData[\"key\"] ??= new Unregistered()|};")]
    [InlineData("{|#0:(parameters.AdditionalData[\"key\"]) = new Unregistered()|};")]
    [InlineData("{|#0:parameters.AdditionalData.Add(\"key\", new Unregistered())|};")]
    public async Task ValueOfProjectType_ReportedUnlessAContextCoversIt(string statement)
    {
        DiagnosticResult[] expected = statement.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("GetTreeCommandParameters", "AdditionalData")]
            : [];

        await VerifyAsync(CreateSource(statement), expected);
    }

    /// <summary>
    /// Tests that no value of a type the library's own context gives metadata for is reported, for every public type
    /// of the library, a list of each, and the framework types a caller is likely to send, and that the framework types it does not
    /// cover are.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ValueTypes_AgreeWithTheLibraryContext()
    {
        Type[] frameworkTypes =
        [
            typeof(string), typeof(bool), typeof(byte), typeof(short), typeof(int), typeof(long), typeof(uint), typeof(ulong), typeof(float), typeof(double), typeof(decimal), typeof(char),
            typeof(DateTime), typeof(DateTimeOffset), typeof(Guid), typeof(Uri), typeof(Version), typeof(JsonElement), typeof(JsonDocument),
            typeof(string[]), typeof(int[]), typeof(byte[]), typeof(object[]),
            typeof(List<string>), typeof(List<int>), typeof(List<bool>), typeof(List<double>), typeof(List<object>),
            typeof(Dictionary<string, string>), typeof(Dictionary<string, int>), typeof(Dictionary<string, bool>), typeof(Dictionary<string, object>), typeof(Dictionary<string, JsonElement>),
        ];
        List<Type> libraryTypes = typeof(BiDiDriver).Assembly.GetExportedTypes().Where(type => !type.ContainsGenericParameters && !(type.IsAbstract && type.IsSealed) && !type.IsByRefLike && type != typeof(void)).ToList();
        List<DiagnosticResult> expected = [];
        StringBuilder writes = new();
        List<string> parameters = ["WebDriverBiDi.BrowsingContext.GetTreeCommandParameters parameters"];
        foreach (Type type in libraryTypes.Concat(libraryTypes.Select(type => typeof(List<>).MakeGenericType(type))).Concat(frameworkTypes))
        {
            // The rule may know of more library types than the generator does, which only misses a report.
            bool isCovered = WebDriverBiDiJsonSerializerContext.Default.GetTypeInfo(type) is not null;
            if (!isCovered && !frameworkTypes.Contains(type))
            {
                continue;
            }

            string write = $"parameters.AdditionalData[\"key\"] = value{parameters.Count}";
            if (!isCovered)
            {
                write = $"{{|#{expected.Count}:{write}|}}";
                expected.Add(new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(expected.Count).WithArguments("GetTreeCommandParameters", "AdditionalData"));
            }

            writes.AppendLine($"{write};");
            parameters.Add($"{GetTypeName(type)} value{parameters.Count}");
        }

        string testCode = $"public class TestClass {{ public void TestMethod({string.Join(", ", parameters)}) {{\n{writes}}} }}";

        await VerifyAsync(testCode, [.. expected]);
    }

    private static string GetTypeName(Type type)
    {
        if (type.IsArray)
        {
            return $"{GetTypeName(type.GetElementType()!)}[]";
        }

        string name = $"global::{type.FullName!.Split('`')[0].Replace('+', '.')}";
        return type.IsGenericType ? $"{name}<{string.Join(", ", type.GetGenericArguments().Select(GetTypeName))}>" : name;
    }

    private static string CreateSource(string statement)
    {
        return $$"""
            using System;
            using System.Text.Json.Serialization;
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(GetTreeCommandParameters parameters)
                    {
                        {{statement}}
                    }

                    [JsonSerializable(typeof(Payload[]))]
                    private abstract partial class PayloadContext : JsonSerializerContext
                    {
                        protected PayloadContext()
                            : base(null)
                        {
                        }
                    }
                }

                public class Payload
                {
                    public Part Part { get; set; } = new();

                    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
                    public Optional? Optional { get; set; }

                    [JsonIgnore]
                    public Ignored? Ignored { get; set; }
                }

                public class Optional
                {
                }

                public class Ignored
                {
                }

                public class Part
                {
                }

                public class Unregistered
                {
                }
            }
            """;
    }

    private static async Task VerifyAsync(string testCode, params DiagnosticResult[] expected)
    {
        RealAssemblyAnalyzerTest<BiDiDriver022_AdditionalDataMutationAnalyzer> test = new() { TestCode = testCode };
        test.TestState.AnalyzerConfigFiles.Add(("/.globalconfig", "is_global = true\nbuild_property.EnableAotAnalyzer = true\n"));
        test.ExpectedDiagnostics.AddRange(expected);

        await test.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a value typed object, or by its target, is judged by what the expression shows it to hold.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="isReported">Whether the write is reported.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("flag ? 1 : \"a\"", false)]
    [InlineData("flag ? (object)1 : \"a\"", false)]
    [InlineData("(flag ? 1 : null)", false)]
    [InlineData("flag switch { true => 1, false => \"a\" }", false)]
    [InlineData("flag switch { true => (object)1, _ => throw new InvalidOperationException() }", false)]
    [InlineData("flag ? 1 : flag ? \"a\" : 2.5", false)]
    [InlineData("(object)1", false)]
    [InlineData("flag ? new Unregistered() : \"a\"", true)]
    [InlineData("flag ? \"a\" : new Unregistered()", true)]
    [InlineData("flag switch { true => 1, false => new Unregistered() }", true)]
    [InlineData("(object)new Unregistered()", true)]
    [InlineData("flag ? held : 1", true)]
    public async Task ValueWhoseExpressionShowsItsType_IsJudgedByIt(string value, bool isReported)
    {
        string write = $"parameters.AdditionalData[\"key\"] = {value}";
        string testCode = CreateSource($"bool flag = parameters.AdditionalData.Count > 0; object held = parameters; {(isReported ? "{|#0:" + write + "|}" : write)};");

        await VerifyAsync(testCode, isReported
            ? [new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("GetTreeCommandParameters", "AdditionalData")]
            : []);
    }

    /// <summary>
    /// Tests that a value of a type a registered type enumerates, or takes in its constructor, is not reported.
    /// </summary>
    /// <param name="type">The type of the value.</param>
    /// <param name="isReported">Whether the write is reported.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("Item", false)]
    [InlineData("Entry", false)]
    [InlineData("Argument", false)]
    [InlineData("Unused", true)]
    public async Task ValueOfTypeReachedThroughCollectionOrConstructor_NoDiagnostic(string type, bool isReported)
    {
        string write = $"parameters.AdditionalData[\"key\"] = new {type}()";
        string testCode = $$"""
            using System.Collections.Generic;
            using System.Text.Json.Serialization;
            using WebDriverBiDi.BrowsingContext;

            public class TestClass
            {
                public void TestMethod(GetTreeCommandParameters parameters)
                {
                    {{(isReported ? "{|#0:" + write + "|}" : write)}};
                }
            }

            [JsonSerializable(typeof(Bag))]
            [JsonSerializable(typeof(Map))]
            [JsonSerializable(typeof(Built))]
            public abstract partial class CustomContext : JsonSerializerContext
            {
                protected CustomContext()
                    : base(null)
                {
                }
            }

            public class Bag : List<Item>;

            public class Map : Dictionary<string, Entry>;

            public class Built(Argument argument)
            {
                public int Count { get; } = argument.GetHashCode();
            }

            public class Item;

            public class Entry;

            public class Argument;

            public class Unused;
            """;

        await VerifyAsync(testCode, isReported
            ? [new DiagnosticResult(BiDiDriver022_AdditionalDataMutationAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("GetTreeCommandParameters", "AdditionalData")]
            : []);
    }
}
