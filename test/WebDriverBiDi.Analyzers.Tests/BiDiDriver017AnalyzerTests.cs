// <copyright file="BiDiDriver017AnalyzerTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Tests for the BiDiDriver017 analyzer that suggests ??= when adding to nullable list properties.
/// </summary>
public class BiDiDriver017AnalyzerTests
{
    /// <summary>
    /// Tests that Add on nullable list property reports a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToNullableListProperty_ReportsDiagnostic()
    {
        string test = """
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

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("BrandVersion", "Brands");

        RealAssemblyAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on nullable list property with ??= does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToNullableListProperty_WithNullCoalescing_NoDiagnostic()
    {
        string test = """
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

        RealAssemblyAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on non-nullable list property does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToNonNullableListProperty_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;
            using System.Text.Json.Serialization;

            namespace TestApp
            {
                public class CustomParameters
                {
                    public List<string> Items { get; } = new();
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        CustomParameters parameters = new();
                        parameters.Items.Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on local variable (not property) does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToLocalVariable_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        List<string>? list = null;
                        list.Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddRange on nullable list property reports a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddRangeToNullableListProperty_ReportsDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public class TestClass
                {
                    public List<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        {|#0:Items|}.AddRange(new[] { "a", "b" });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("string", "Items");

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Insert on nullable list property reports a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InsertToNullableListProperty_ReportsDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public class TestClass
                {
                    public List<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        {|#0:Items|}.Insert(0, "item");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("string", "Items");

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that InsertRange on nullable list property reports a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InsertRangeToNullableListProperty_ReportsDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public class TestClass
                {
                    public List<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        {|#0:Items|}.InsertRange(0, new[] { "a", "b" });
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("string", "Items");

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on nullable IList property reports a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToNullableIListProperty_ReportsDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public class TestClass
                {
                    public IList<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        {|#0:Items|}.Add("item");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("string", "Items");

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on nullable ICollection property reports a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToNullableICollectionProperty_ReportsDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public class TestClass
                {
                    public ICollection<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        {|#0:Items|}.Add("item");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("string", "Items");

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on non-nullable list property with initializer does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToNonNullableListPropertyWithInitializer_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public List<string> Items { get; set; } = new();

                    public void TestMethod()
                    {
                        Items.Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddRange with null-conditional does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddRangeWithNullConditional_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public List<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        Items?.AddRange(new[] { "a", "b" });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Insert with null-coalescing assignment does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InsertWithNullCoalescingAssignment_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public List<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        (Items ??= new List<string>()).Insert(0, "item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that non-list method call does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonListMethodCall_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;

            namespace TestApp
            {
                public class TestClass
                {
                    public string? Value { get; set; }

                    public void TestMethod()
                    {
                        var result = Value?.ToString();
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that methods not in the add list (e.g., Remove) do not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task RemoveFromNullableListProperty_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public List<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        Items?.Remove("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add with null-conditional operator does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddWithNullConditional_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public List<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        Items?.Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that AddRange with null-coalescing inside a larger expression does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddRangeNestedInCoalescingAssignment_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public List<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        (Items ??= new List<string>()).AddRange(new[] { "a", "b" });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that InsertRange with null-coalescing inside a larger expression does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task InsertRangeNestedInCoalescingAssignment_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public List<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        (Items ??= new List<string>()).InsertRange(0, new[] { "a", "b" });
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that invocation on expression with unresolved type does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddOnUnresolvedType_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        dynamic items = new List<string>();
                        items.Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on non-generic list does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToNonGenericCollectionProperty_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections;

            namespace TestApp
            {
                public class TestClass
                {
                    public ArrayList? Items { get; set; }

                    public void TestMethod()
                    {
                        Items?.Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on nullable value type property does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddOnNullableValueTypeProperty_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;

            namespace TestApp
            {
                public class TestClass
                {
                    public int? Value { get; set; }

                    public void TestMethod()
                    {
                        // This is nonsensical but should not crash the analyzer
                        var result = Value?.ToString();
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on non-collection type does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddOnNonCollectionProperty_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;

            namespace TestApp
            {
                public class CustomType
                {
                    public void Add(string item) { }
                }

                public class TestClass
                {
                    public CustomType? Items { get; set; }

                    public void TestMethod()
                    {
                        Items?.Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that invocations without member access syntax are handled gracefully.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task LocalFunctionAdd_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        void Add(string item) { }
                        Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on field (not property) does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToField_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    private List<string>? items;

                    public void TestMethod()
                    {
                        items?.Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on IEnumerable property (not IList or ICollection) does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToIEnumerableProperty_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public IEnumerable<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        // This won't compile but analyzer should handle gracefully
                        // Items?.Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Clear method on nullable list property does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task ClearNullableListProperty_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public List<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        Items.Clear();
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that nested Add call (e.g., within another method) with null coalescing is detected correctly.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NestedCoalescingWithAdd_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public List<string>? Items { get; set; }

                    public void TestMethod()
                    {
                        var count = (Items ??= new List<string>()).Count;
                        (Items ??= new List<string>()).Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on nested conditional access property does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddOnNestedConditionalAccessProperty_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class Container
                {
                    public TestClass? Data { get; set; }
                }

                public class TestClass
                {
                    public List<string> Items { get; set; } = new();
                }

                public class Program
                {
                    public void TestMethod()
                    {
                        Container? container = new();
                        container?.Data.Items.Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on property with unresolved type does not crash.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddOnPropertyWithUnresolvedType_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System;
            using System.Collections.Generic;

            namespace TestApp
            {
                public class TestClass
                {
                    public dynamic Items { get; set; }

                    public void TestMethod()
                    {
                        Items.Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that using the null-conditional operator (?.Add) suppresses the diagnostic —
    /// exercises the ConditionalAccessExpressionSyntax guard (line 84).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NullableListAdd_WithNullConditionalOperator_DoesNotReportDiagnostic()
    {
        string test = """
            #nullable enable
            using WebDriverBiDi.UserAgentClientHints;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        ClientHintsMetadata p = new ClientHintsMetadata();
                        // null-conditional ?.Add — should be suppressed (line 84)
                        p.Brands?.Add(new BrandVersion("brand", "1"));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that using a ??= coalesce-assignment suppresses the diagnostic —
    /// exercises IsInsideNullCoalescingAssignment returning true (line 147) and the
    /// corresponding early return (line 90).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NullableListAdd_InsideNullCoalescingAssignment_DoesNotReportDiagnostic()
    {
        string test = """
            #nullable enable
            using System.Collections.Generic;
            using WebDriverBiDi.UserAgentClientHints;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        ClientHintsMetadata p = new ClientHintsMetadata();
                        // (p.Brands ??= new List<BrandVersion>()).Add(...) — suppressed (line 90)
                        (p.Brands ??= new List<BrandVersion>()).Add(new BrandVersion("brand", "1"));
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add called on a value whose type cannot be resolved does not crash —
    /// exercises the receiverType == null guard (line 97).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Add_OnUnresolvableReceiver_DoesNotReportDiagnostic()
    {
        string test = """
            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        // Unresolvable expression — receiverType will be null
                        {|CS0103:unknownVar|}.Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that Add on a nullable value-type property does not report a diagnostic —
    /// exercises GetNullableListElementType returning (false, null) for value-type nullables
    /// (line 163) and IsNullableType returning true for Nullable{T} (line 204).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task Add_OnNullableValueTypeProperty_DoesNotReportDiagnostic()
    {
        // int? is a Nullable<int> — GetNullableListElementType returns (false, null)
        // because Nullable<T>.OriginalDefinition.SpecialType == System_Nullable_T.
        string test = """
            namespace TestApp
            {
                public class TestClass
                {
                    public int? Value { get; set; }

                    public void TestMethod()
                    {
                        // This is actually a compile error, but exercises the value-type nullable path
                        Value.{|CS1061:Add|}(1);
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that adding to a nullable IList{T} property reports a warning —
    /// exercises the IList/ICollection branch of GetNullableListElementType (line 141).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NullableICollectionAdd_WithoutInitialization_ReportsWarning()
    {
        // Kept synthetic: no public WebDriverBiDi type exposes a nullable ICollection<T>? property,
        // so the metadata-backed shape this branch needs cannot be reproduced against the real
        // assembly. The interface-typed nullable collection path is also covered against ordinary
        // user code in AddToNullableICollectionProperty_ReportsDiagnostic.
        string test = """
            #nullable enable
            using System.Collections.Generic;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public abstract class CommandParameters { }

                public class TestCommandParameters : CommandParameters
                {
                    public ICollection<string>? Items { get; set; }
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod()
                    {
                        TestCommandParameters p = new TestCommandParameters();
                        {|#0:p.Items|}.Add("item");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver017_NullableListAddAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("string", "Items");

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that adding to a non-nullable List property does not report a warning —
    /// exercises the IsNullableType false branch (line 156).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NonNullableListAdd_DoesNotReportWarning()
    {
        // The real SetTimeZoneOverrideCommandParameters.BrowsingContextIds is a non-nullable List<string>,
        // so IsNullableType returns false and BIDI017 does not report.
        string test = """
            #nullable enable
            using WebDriverBiDi.Emulation;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        SetTimeZoneOverrideCommandParameters p = new SetTimeZoneOverrideCommandParameters();
                        p.BrowsingContextIds.Add("item");
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that adding to a nullable IList{T} property reports a warning —
    /// exercises the IList/ICollection branch of GetNullableListElementType (line 141).
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NullableIListAdd_WithoutInitialization_ReportsWarning()
    {
        // Kept synthetic: the library's nullable IList<T>? properties (BrowsingContextInfo.Children and
        // the other read-only list views on received types) are all get-only, and this rule does not
        // report a property the calling code cannot assign, so the settable interface-typed shape this
        // branch needs exists only in user code. The same path is also covered against ordinary user
        // code in AddToNullableIListProperty_ReportsDiagnostic.
        string test = """
            #nullable enable
            using System.Collections.Generic;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public abstract class CommandParameters { }

                public class TestCommandParameters : CommandParameters
                {
                    public IList<string>? Items { get; set; }
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod()
                    {
                        TestCommandParameters p = new TestCommandParameters();
                        {|#0:p.Items|}.Add("item");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(
            BiDiDriver017_NullableListAddAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("string", "Items");

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that nullable <c>ICollection&lt;T&gt;</c> and <c>IList&lt;T&gt;</c> properties are
    /// flagged alongside nullable <c>List&lt;T&gt;</c> properties.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToNullableInterfaceCollectionProperties_ReportsDiagnostics()
    {
        string test = """
            #nullable enable
            using System.Collections.Generic;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public class Parameters
                {
                    public ICollection<string>? BrowsingContextIds { get; set; }

                    public IList<string>? Names { get; set; }
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        Parameters parameters = new Parameters();
                        {|#0:parameters.BrowsingContextIds|}.Add("context1");
                        {|#1:parameters.Names|}.Add("name1");
                    }
                }
            }
            """;

        DiagnosticResult contexts = new DiagnosticResult(
            BiDiDriver017_NullableListAddAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("string", "BrowsingContextIds");
        DiagnosticResult names = new DiagnosticResult(
            BiDiDriver017_NullableListAddAnalyzer.DiagnosticId,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(1)
            .WithArguments("string", "Names");

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };
        testState.ExpectedDiagnostics.Add(contexts);
        testState.ExpectedDiagnostics.Add(names);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a nullable list property on a type outside the WebDriverBiDi namespace is NOT
    /// flagged: the BiDi-branded warning must not appear on unrelated user code.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToNullableListProperty_OnNonWebDriverBiDiType_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System.Collections.Generic;

            namespace TestApp
            {
                public class MyOptions
                {
                    public List<int>? Numbers { get; set; }
                }

                public class TestClass
                {
                    public void TestMethod()
                    {
                        MyOptions options = new MyOptions();
                        options.Numbers.Add(1);
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that a real WebDriverBiDi nullable-settable list property
    /// (<c>ContinueRequestCommandParameters.Headers</c>) is still flagged when <c>.Add(...)</c> is
    /// called without a null-guard.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToNullableListProperty_OnRealWebDriverBiDiType_ReportsDiagnostic()
    {
        string test = """
            #nullable enable
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        ContinueRequestCommandParameters parameters = new ContinueRequestCommandParameters("requestId");
                        {|#0:parameters.Headers|}.Add(new Header("name", "value"));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Header", "Headers");

        RealAssemblyAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer> testState = new()
        {
            TestCode = test,
        };
        testState.ExpectedDiagnostics.Add(expected);

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that adding to a get-only nullable list property is not reported. The read-only list views on received
    /// types, such as BrowsingContextInfo.Children, have no setter, so the suggested ??= could not assign them.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToGetOnlyNullableListPropertyOfReceivedType_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using WebDriverBiDi.BrowsingContext;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(BrowsingContextInfo info, BrowsingContextInfo child)
                    {
                        info.Children.Add(child);
                    }
                }
            }
            """;

        RealAssemblyAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer> testState = new()
        {
            TestCode = test,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that only a nullable list property with a setter the calling code can use is reported: an init-only
    /// setter or an inaccessible one cannot take the suggested ??= assignment.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToNullableListPropertyWithInitOnlyOrInaccessibleSetter_ReportsOnlyAssignableProperty()
    {
        string test = """
            #nullable enable
            using System.Collections.Generic;

            namespace WebDriverBiDi
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public class ListOwner
                {
                    public List<string>? InitOnlyItems { get; init; }

                    public List<string>? PrivatelySetItems { get; private set; }

                    public List<string>? PubliclySetItems { get; set; }
                }
            }

            namespace TestApp
            {
                using WebDriverBiDi;

                public class TestClass
                {
                    public void TestMethod(ListOwner owner)
                    {
                        owner.InitOnlyItems.Add("init");
                        owner.PrivatelySetItems.Add("private");
                        {|#0:owner.PubliclySetItems|}.Add("public");
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("string", "PubliclySetItems");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(test, expected);
    }
    /// <summary>
    /// Tests that the rule fires in a nullable-oblivious project, where the compiler itself warns about
    /// none of this: the annotation is read from the library's metadata rather than from the calling
    /// code's nullable context.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NullableDisabledContext_AddOnNullableListProperty_ReportsWarning()
    {
        string testCode = """
            #nullable disable
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod()
                    {
                        ContinueRequestCommandParameters parameters = new ContinueRequestCommandParameters("requestId");
                        {|#0:parameters.Headers|}.Add(new Header("name", "value"));
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Header", "Headers");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that Add on a nullable property of the non-generic System.Collections.IList type, whose
    /// name matches a flagged collection type but which has no type argument, does not report a diagnostic.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task AddToNonGenericIListProperty_NoDiagnostic()
    {
        string test = """
            #nullable enable
            using System.Collections;

            namespace WebDriverBiDi.TestApp
            {
                // Declaring the driver makes this compilation stand in for the library.
                public class BiDiDriver { }

                public class TestClass
                {
                    public IList? Items { get; set; }

                    public void TestMethod()
                    {
                        Items.Add("item");
                    }
                }
            }
            """;

        CSharpAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer, DefaultVerifier> testState = new()
        {
            TestCode = test,
            ReferenceAssemblies = ReferenceAssemblies.Net.Net100,
        };

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task NullableEnabledContext_AddAfterCoalescingAssignment_NoDiagnostic()
    {
        // The compiler proves the list exists, as the common-pitfalls sample relies on.
        string testCode = """
            #nullable enable
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(ContinueRequestCommandParameters parameters, Header header, List<Header> other, bool flag)
                    {
                        parameters.Headers ??= new List<Header>();
                        parameters.Headers.Add(header);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode);
    }

    [Fact]
    public async Task NullableEnabledContext_AddInsideNullCheck_NoDiagnostic()
    {
        string testCode = """
            #nullable enable
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(ContinueRequestCommandParameters parameters, Header header, List<Header> other, bool flag)
                    {
                        if (parameters.Headers is not null)
                        {
                            parameters.Headers.Add(header);
                        }
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode);
    }

    [Fact]
    public async Task NullableDisabledContext_AddAfterCoalescingAssignment_NoDiagnostic()
    {
        // With nullable analysis off there is no flow state, so the earlier assignment is read from the block.
        string testCode = """
            #nullable disable
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(ContinueRequestCommandParameters parameters, Header header, List<Header> other, bool flag)
                    {
                        parameters.Headers ??= new List<Header>();
                        parameters.Headers.Add(header);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode);
    }

    [Fact]
    public async Task NullableDisabledContext_AddAfterAssignmentOfNewList_NoDiagnostic()
    {
        string testCode = """
            #nullable disable
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(ContinueRequestCommandParameters parameters, Header header, List<Header> other, bool flag)
                    {
                        parameters.Headers = new List<Header>();
                        parameters.Headers.Add(header);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode);
    }

    [Fact]
    public async Task NullableDisabledContext_AddAfterAssignmentOfCollectionExpression_NoDiagnostic()
    {
        string testCode = """
            #nullable disable
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(ContinueRequestCommandParameters parameters, Header header, List<Header> other, bool flag)
                    {
                        parameters.Headers = [];
                        parameters.Headers.Add(header);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode);
    }

    [Fact]
    public async Task NullableDisabledContext_AddAfterAssignmentOfOtherValue_ReportsWarning()
    {
        // An assigned value other than a new list may still be null.
        string testCode = """
            #nullable disable
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(ContinueRequestCommandParameters parameters, Header header, List<Header> other, bool flag)
                    {
                        parameters.Headers = other;
                        {|#0:parameters.Headers|}.Add(header);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Header", "Headers");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task NullableDisabledContext_AddAfterAssignmentOfOtherProperty_ReportsWarning()
    {
        string testCode = """
            #nullable disable
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(ContinueRequestCommandParameters parameters, Header header, List<Header> other, bool flag)
                    {
                        parameters.Cookies ??= new List<CookieHeader>();
                        {|#0:parameters.Headers|}.Add(header);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Header", "Headers");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task NullableDisabledContext_AddAsEmbeddedStatement_ReportsWarning()
    {
        string testCode = """
            #nullable disable
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(ContinueRequestCommandParameters parameters, Header header, List<Header> other, bool flag)
                    {
                        if (flag)
                            {|#0:parameters.Headers|}.Add(header);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Header", "Headers");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task NullableDisabledContext_AddInExpressionBodiedMethod_ReportsWarning()
    {
        string testCode = """
            #nullable disable
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    public void TestMethod(ContinueRequestCommandParameters parameters, Header header) => {|#0:parameters.Headers|}.Add(header);
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Header", "Headers");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode, expected);
    }

    [Fact]
    public async Task ConsumerTypeInNamespaceUnderLibraryName_ReportsNothing()
    {
        // A consumer's own assembly may use a namespace under WebDriverBiDi; its types are not the library's.
        string test = """
            #nullable enable
            using System.Collections.Generic;

            namespace WebDriverBiDi.Contrib
            {
                public class Batch
                {
                    public List<string>? Items { get; set; }

                    public void Fill()
                    {
            #nullable disable
                        Items.Add("item");
            #nullable restore
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(test);
    }

    [Fact]
    public async Task NullableDisabledContext_GuardedOrInitializedList_ReportedOnlyWhenNeither()
    {
        // With no flow state, a null test guarding the call, or a declaration whose object initializer assigns the list,
        // shows the list exists.
        string testCode = """
            #nullable disable
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            namespace TestApp
            {
                public class TestClass
                {
                    private const List<Header> NoHeaders = null;

                    private ContinueRequestCommandParameters field = new ContinueRequestCommandParameters("requestId");

                    public void TestMethod(ContinueRequestCommandParameters given, Header header, bool flag, List<Header> others)
                    {
                        if (given.Headers != null && flag)
                        {
                            given.Headers.Add(header);
                        }

                        if (given.Headers != others)
                        {
                            {|#2:given.Headers|}.Add(header);
                        }

                        if (others != given.Headers)
                        {
                            {|#3:given.Headers|}.Add(header);
                        }

                        if (others is not null)
                        {
                            {|#4:given.Headers|}.Add(header);
                        }

                        if (given.Headers is { })
                        {
                            given.Headers.Add(header);
                        }

                        if (given.Headers is not NoHeaders)
                        {
                            {|#5:given.Headers|}.Add(header);
                        }

                        ContinueRequestCommandParameters unrelated = new ContinueRequestCommandParameters("requestId");
                        {|#6:this.field.Headers|}.Add(header);

                        if (given.Headers != null)
                        {
                            given.Headers.Add(header);
                        }

                        if (flag && given.Headers is not null)
                        {
                            given.Headers.Add(header);
                        }

                        if ((null != given.Headers))
                        {
                            given.Headers.Add(header);
                        }

                        ContinueRequestCommandParameters initialized = new ContinueRequestCommandParameters("requestId") { Headers = new List<Header>() };
                        initialized.Headers.Add(header);

                        ContinueRequestCommandParameters other = new ContinueRequestCommandParameters("requestId") { Cookies = new List<CookieHeader>() };
                        {|#0:other.Headers|}.Add(header);

                        if (given.Headers == null)
                        {
                            {|#1:given.Headers|}.Add(header);
                        }
                    }
                }

                public class DerivedParameters : ContinueRequestCommandParameters
                {
                    public DerivedParameters()
                        : base("requestId")
                    {
                    }

                    public void Fill(Header header)
                    {
                        ContinueRequestCommandParameters unrelated = new ContinueRequestCommandParameters("requestId");
                        {|#7:Headers|}.Add(header);
                    }
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(
            testCode,
            new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Header", "Headers"),
            new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(1).WithArguments("Header", "Headers"),
            new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(2).WithArguments("Header", "Headers"),
            new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(3).WithArguments("Header", "Headers"),
            new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(4).WithArguments("Header", "Headers"),
            new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(5).WithArguments("Header", "Headers"),
            new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(6).WithArguments("Header", "Headers"),
            new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning).WithLocation(7).WithArguments("Header", "Headers"));
    }

    /// <summary>
    /// Tests that where nullable analysis is off, a list assigned earlier in the same switch section is known to
    /// exist.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NullableDisabledContext_AddInSwitchSection_ReportedOnlyWhereNotAssigned()
    {
        string testCode = """
            #nullable disable

            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            public class TestClass
            {
                public void TestMethod(ContinueRequestCommandParameters parameters, Header header, int which)
                {
                    switch (which)
                    {
                        case 1:
                            parameters.Headers = new List<Header>();
                            parameters.Headers.Add(header);
                            break;
                        default:
                            {|#0:parameters.Headers|}.Add(header);
                            break;
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Header", "Headers");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that where nullable analysis is off, a list assigned earlier in a top-level program is known to exist.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NullableDisabledContext_AddInTopLevelProgram_ReportedOnlyWhereNotAssigned()
    {
        string testCode = """
            #nullable disable
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            ContinueRequestCommandParameters parameters = new ContinueRequestCommandParameters("requestId");
            {|#0:parameters.Headers|}.Add(new Header("name", "value"));
            parameters.Headers = new List<Header>();
            parameters.Headers.Add(new Header("name", "value"));
            """;

        RealAssemblyAnalyzerTest<BiDiDriver017_NullableListAddAnalyzer> testState = new()
        {
            TestCode = testCode,
            TestState = { OutputKind = Microsoft.CodeAnalysis.OutputKind.ConsoleApplication },
        };
        testState.ExpectedDiagnostics.Add(new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, Microsoft.CodeAnalysis.DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Header", "Headers"));

        await testState.RunAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Tests that where nullable analysis is on, a null-forgiving operator is taken as the author's word that the list
    /// exists.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NullableEnabledContext_AddThroughNullForgivingOperator_NoDiagnostic()
    {
        string testCode = """
            #nullable enable
            using WebDriverBiDi.Network;

            public class TestClass
            {
                public void TestMethod(ContinueRequestCommandParameters parameters, Header header)
                {
                    parameters.Headers!.Add(header);
                }
            }
            """;

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode);
    }

    /// <summary>
    /// Tests that a null-forgiving operator on the list neither hides nor causes a report
    /// where nullable analysis is off.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NullableDisabledContext_AddThroughNullForgivingOperator_ReportedOnlyWhereNotAssigned()
    {
        string testCode = """
            #nullable disable
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            public class TestClass
            {
                public void TestMethod(Header header)
                {
                    ContinueRequestCommandParameters parameters = new ContinueRequestCommandParameters("requestId");
                    {|#0:parameters.Headers!|}.Add(header);

                    ContinueRequestCommandParameters other = new ContinueRequestCommandParameters("requestId");
                    other.Headers = new List<Header>();
                    (other.Headers!).Add(header);

                    ContinueRequestCommandParameters tested = new ContinueRequestCommandParameters("requestId");
                    if (tested.Headers != null)
                    {
                        tested.Headers!.Add(header);
                    }
                }
            }
            """;

        DiagnosticResult expected = new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, DiagnosticSeverity.Warning)
            .WithLocation(0)
            .WithArguments("Header", "Headers");

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests which tests and assignments show that the list exists where nullable analysis is off.
    /// </summary>
    /// <param name="statement">The statement under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("parameters.Headers ??= Create(); parameters.Headers.Add(header);")]
    [InlineData("if (parameters.Headers == null) { parameters.Headers = new List<Header>(); } parameters.Headers.Add(header);")]
    [InlineData("if (parameters.Headers is null) return; parameters.Headers.Add(header);")]
    [InlineData("if (null == parameters.Headers) { throw new InvalidOperationException(); } parameters.Headers.Add(header);")]
    [InlineData("if ((other == null || parameters.Headers == null)) { return; } parameters.Headers.Add(header);")]
    [InlineData("if (parameters.Headers != null) { Console.WriteLine(1); } else { parameters.Headers = Create(); } parameters.Headers.Add(header);")]
    [InlineData("if (other == null) { parameters.Headers = Create(); } else { { parameters.Headers = Create(); } } parameters.Headers.Add(header);")]
    [InlineData("parameters.Headers = Create(); parameters.Headers.Add(header);")]
    [InlineData("parameters.Headers = other.Headers; Console.WriteLine(1); {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("if (parameters.Headers == null || other == null) { return; } parameters.Headers.Add(header);")]
    [InlineData("if (parameters.Headers == null) { return; } else { parameters.Headers.Add(header); }")]
    [InlineData("if (parameters.Headers is { }) { parameters.Headers.Add(header); }")]
    [InlineData("if (parameters.Headers is not null) { parameters.Headers.Add(header); }")]
    [InlineData("parameters.Headers = Create(); foreach (int i in new[] { 1 }) { parameters.Headers.Add(header); }")]
    [InlineData("foreach (int i in new[] { 1 }) { if (parameters.Headers == null) { continue; } parameters.Headers.Add(header); }")]
    [InlineData("foreach (int i in new[] { 1 }) { if (parameters.Headers == null) { break; } if (i > 0) { parameters.Headers.Add(header); } }")]
    [InlineData("if (other.Headers == null) { return; } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("if (parameters.Headers == null) { Console.WriteLine(1); } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("if (other == null) { parameters.Headers = Create(); } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("if (other == null) { parameters.Headers = Create(); } else { Console.WriteLine(1); } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("parameters.Headers = Create(); parameters.Headers = default; {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("parameters.Headers = default(List<Header>); {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("if (parameters.Headers is not { Count: 1 }) { Console.WriteLine(1); } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("if (parameters.Headers is List<Header>) { Console.WriteLine(1); } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("if (parameters.Headers == other.Headers) { return; } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("if (other.Headers is null) { return; } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("if (parameters.Headers is List<Header>) { return; } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("parameters.Headers = Create(); if (parameters.Headers == null) { parameters.Headers.Add(header); }")]
    [InlineData("if (parameters.Headers == null) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (null != parameters.Headers) { parameters.Headers.Add(header); }")]
    [InlineData("parameters.Headers = null; {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("if (parameters.Headers != null) { } else { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (other.Headers != null) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (null != other.Headers) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (parameters.Headers != null) { Action later = () => { {|#0:parameters.Headers|}.Add(header); }; }")]
    [InlineData("if (!(parameters.Headers is null)) { parameters.Headers.Add(header); }")]
    [InlineData("if (!(parameters.Headers == null)) { parameters.Headers.Add(header); }")]
    [InlineData("if (parameters?.Headers != null) { parameters.Headers.Add(header); }")]
    [InlineData("if (parameters.Headers is List<Header>) { parameters.Headers.Add(header); }")]
    [InlineData("if (parameters.Headers is List<Header> held) { parameters.Headers.Add(header); }")]
    [InlineData("if (parameters.Headers?.Count > 0) { parameters.Headers.Add(header); }")]
    [InlineData("if (0 < parameters.Headers?.Count) { parameters.Headers.Add(header); }")]
    [InlineData("if (parameters.Headers?.Count >= 1) { parameters.Headers.Add(header); }")]
    [InlineData("if (2 >= parameters.Headers?.Count) { parameters.Headers.Add(header); }")]
    [InlineData("if (parameters.Headers?.Count == 1) { parameters.Headers.Add(header); }")]
    [InlineData("if (1 == parameters.Headers?.Count) { parameters.Headers.Add(header); }")]
    [InlineData("if (parameters.Headers?.Count is > 0) { parameters.Headers.Add(header); }")]
    [InlineData("if (parameters.Headers.Count < 5) { parameters.Headers.Add(header); }")]
    [InlineData("if (!(parameters.Headers != null)) { return; } parameters.Headers.Add(header);")]
    [InlineData("if (parameters.Headers is not List<Header>) { return; } parameters.Headers.Add(header);")]
    [InlineData("if (parameters?.Headers is null) { return; } parameters.Headers.Add(header);")]
    [InlineData("if (!(parameters.Headers?.Count > 0)) { return; } parameters.Headers.Add(header);")]
    [InlineData("parameters = new ContinueRequestCommandParameters(\"id\") { Headers = new List<Header>() }; parameters.Headers.Add(header);")]
    [InlineData("this.field = new ContinueRequestCommandParameters(\"id\") { Headers = Create() }; this.field.Headers.Add(header);")]
    [InlineData("if (parameters.Headers?.Count != 1) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (parameters.Headers?.Count == count) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (count == parameters.Headers?.Count) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (parameters.Headers?.Count == null) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (default == parameters.Headers?.Count) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (other.Headers?.Count > 0) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (count > 0) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if ((parameters.Headers ?? Create()) is List<Header>) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (!(parameters.Headers != null)) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (parameters.Headers is var held) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (parameters.HasHeaders()) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (-count > 0) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (parameters.Headers is not null) { return; } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("if (~count == 0) { return; } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("parameters = new ContinueRequestCommandParameters(\"id\") { Headers = null }; {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("other = new ContinueRequestCommandParameters(\"id\") { Headers = Create() }; {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("parameters = new ContinueRequestCommandParameters(\"id\"); {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("using (new System.IO.MemoryStream()) { parameters.Headers = Create(); } parameters.Headers.Add(header);")]
    [InlineData("lock (other) { parameters.Headers = Create(); } parameters.Headers.Add(header);")]
    [InlineData("try { parameters.Headers = Create(); } catch (Exception) { throw; } parameters.Headers.Add(header);")]
    [InlineData("try { } finally { parameters.Headers = Create(); } parameters.Headers.Add(header);")]
    [InlineData("try { parameters.Headers = Create(); } finally { } parameters.Headers.Add(header);")]
    [InlineData("switch (count) { case 0: parameters.Headers = Create(); break; default: return; } parameters.Headers.Add(header);")]
    [InlineData("while (parameters.Headers != null) { parameters.Headers.Add(header); }")]
    [InlineData("for (; parameters.Headers != null;) { parameters.Headers.Add(header); }")]
    [InlineData("foreach (Header each in parameters.Headers) { parameters.Headers.Add(header); }")]
    [InlineData("if (parameters.Headers != null && count > 1 || parameters.Headers is { Count: 1 }) { parameters.Headers.Add(header); }")]
    [InlineData("if (parameters.Headers == null && count > 1 || parameters.Headers == null) { return; } parameters.Headers.Add(header);")]
    [InlineData("if (!(parameters.Headers == null && parameters?.Headers is null)) { parameters.Headers.Add(header); }")]
    [InlineData("parameters.Headers.Clear(); parameters.Headers.Add(header);")]
    [InlineData("ArgumentNullException.ThrowIfNull(parameters.Headers); parameters.Headers.Add(header);")]
    [InlineData("(parameters.Headers) = new List<Header>(); parameters.Headers.Add(header);")]
    [InlineData("(parameters) = new ContinueRequestCommandParameters(\"id\") { Headers = new List<Header>() }; parameters.Headers.Add(header);")]
    [InlineData("try { parameters.Headers = Create(); } catch (Exception) { } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("using (new System.IO.MemoryStream()) { parameters.Headers = null; } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("switch (count) { case 0: parameters.Headers = Create(); break; } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("switch (count) { case 0: parameters.Headers = Create(); break; default: break; } {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("while (other.Headers != null) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("for (; other.Headers != null;) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("for (; ;) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("foreach (Header each in other.Headers) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("while (count > 0 && parameters.Headers.Equals(null)) { } parameters.Headers = null; {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("if (parameters.Headers != null || count > 1) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("if (!(parameters.Headers == null && count > 1)) { {|#0:parameters.Headers|}.Add(header); }")]
    [InlineData("other.Headers.Clear(); {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("ArgumentNullException.ThrowIfNull(other.Headers); {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("ArgumentNullException.ThrowIfNull(header); GC.Collect(); Create(); {|#0:parameters.Headers|}.Add(header);")]
    [InlineData("for (; parameters.Headers != null; parameters.Headers.Add(header)) { }")]
    [InlineData("for ({|#0:parameters.Headers|}.Add(header); parameters.Headers != null;) { }")]
    public async Task NullableDisabledContext_AddAfterATestOrAssignment_ReportedUnlessTheListExists(string statement)
    {
        string testCode = $$"""
            #nullable disable
            using System;
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            public class TestClass
            {
                private ContinueRequestCommandParameters field = new ContinueRequestCommandParameters("id");

                public void TestMethod(ContinueRequestCommandParameters parameters, ContinueRequestCommandParameters other, Header header, int? count = null)
                {
                    {{statement}}
                }

                private static List<Header> Create() => new List<Header>();
            }

            public static class Extensions
            {
                public static bool HasHeaders(this ContinueRequestCommandParameters parameters) => parameters.Headers != null;
            }
            """;

        DiagnosticResult[] expected = statement.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Header", "Headers")]
            : [];

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode, expected);
    }

    /// <summary>
    /// Tests that a list assigned to parameters that are then replaced does not count for the replacement.
    /// </summary>
    /// <param name="statement">The statement under test, with what is reported marked, if anything is.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("parameters.Headers = new List<Header>(); parameters = other; {|#0:parameters.Headers|}.Add(header);")]
    public async Task NullableEnabledContext_AddAfterTheParametersAreReplaced_ReportsWarning(string statement)
    {
        string testCode = $$"""
            #nullable enable
            using System.Collections.Generic;
            using WebDriverBiDi.Network;

            public class TestClass
            {
                public void TestMethod(ContinueRequestCommandParameters parameters, ContinueRequestCommandParameters other, Header header)
                {
                    {{statement}}
                }
            }
            """;

        DiagnosticResult[] expected = statement.Contains("{|#0:")
            ? [new DiagnosticResult(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId, DiagnosticSeverity.Warning).WithLocation(0).WithArguments("Header", "Headers")]
            : [];

        await AnalyzerTestHelpers.VerifyAnalyzerAsync<BiDiDriver017_NullableListAddAnalyzer>(testCode, expected);
    }
}
