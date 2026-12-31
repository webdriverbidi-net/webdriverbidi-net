// <copyright file="AnalyzerConventionTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;

/// <summary>
/// Conventions the analyzer and code fix sources must follow, checked against the sources themselves
/// rather than against behaviour, because a violation costs a silently missing diagnostic that no
/// individual analyzer test would think to look for.
/// </summary>
public class AnalyzerConventionTests
{
    /// <summary>
    /// Sources every analyzer is run over. Two kinds are represented deliberately.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The first kind is code that does not compile. An analyzer spends most of its life running over
    /// exactly that — a file mid-keystroke — where a symbol may be missing, a type may not bind, and a
    /// constant may be of a type the property could never hold. An analyzer that throws there is
    /// reported as AD0001 and is silently switched off for the whole file, which is worse than any
    /// wrong diagnostic it might have produced.
    /// </para>
    /// <para>
    /// The second kind compiles but is written in a shape the analyzers historically mishandled:
    /// rebinding a tracked driver inside a branch, a blocking call spelled as a conditional access, a
    /// handler passed as a delegate's Invoke, a this-qualified receiver. Each of these once produced an
    /// AD0001, so each stays in the corpus to keep that from recurring.
    /// </para>
    /// </remarks>
    private static readonly CorpusEntry[] AnalyzerCorpus =
    [
        new("unresolved types and members", """
            using WebDriverBiDi;

            class C
            {
                void M(BiDiDriver driver)
                {
                    NotAType thing = driver.NoSuchMember;
                    driver.Log.OnEntryAdded.AddObserver(e => thing.AlsoMissing());
                }
            }
            """),
        new("half-written member access", """
            using WebDriverBiDi;

            class C
            {
                void M(BiDiDriver driver)
                {
                    driver.
                }
            }
            """),
        new("constant of a type the property cannot hold", """
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Script;

            class C
            {
                void M()
                {
                    ImageFormat format = new ImageFormat("image/png") { Quality = "high" };
                    ImageFormat other = new ImageFormat("image/png") { Quality = true };
                    SerializationOptions options = new SerializationOptions { MaxDomDepth = "deep" };
                }
            }
            """),
        new("driver rebound from a factory inside a branch", """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            class C
            {
                static BiDiDriver Create() => new BiDiDriver();

                static async Task M(bool flag, int which, string url)
                {
                    BiDiDriver driver = new BiDiDriver();
                    if (flag)
                    {
                        driver = Create();
                    }

                    try
                    {
                        driver = Create();
                    }
                    catch (Exception)
                    {
                        await driver.Session.StatusAsync();
                    }

                    switch (which)
                    {
                        case 1:
                            driver = Create();
                            break;
                        default:
                            break;
                    }

                    await driver.StartAsync(url);
                    await driver.Session.StatusAsync();
                }
            }
            """),
        new("blocking calls in handlers, in several spellings", """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using static System.Threading.Thread;

            delegate void LogHandler(EntryAddedEventArgs args);

            class C
            {
                void M(BiDiDriver driver, Task pending, LogHandler handler)
                {
                    driver.Log.OnEntryAdded.AddObserver(e => { pending?.Wait(); });
                    driver.Log.OnEntryAdded.AddObserver(e => Sleep(100));
                    driver.Log.OnEntryAdded.AddObserver(handler.Invoke);
                    driver.Log.OnEntryAdded.AddObserver(e => Task.Run(() => Sleep(10)));
                }
            }
            """),
        new("receivers that do not root in a plain name", """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            class C
            {
                private readonly BiDiDriver driver = new BiDiDriver();

                static BiDiDriver Create() => new BiDiDriver();

                async Task M()
                {
                    await this.driver.Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                    await Create().Session.SubscribeAsync(new SubscribeCommandParameters(new[] { "log.entryAdded" }));
                }
            }
            """),
        new("generic type parameter standing in for the driver", """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            class C<TDriver>
                where TDriver : IBiDiModuleHost
            {
                async Task M(TDriver driver)
                {
                    await driver.ExecuteCommandAsync(new StatusCommandParameters());
                }
            }
            """),
        new("top-level statements", """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Session;

            BiDiDriver driver = new BiDiDriver(TimeSpan.FromSeconds(30));
            driver.Log.OnEntryAdded.AddObserver(async (e) => { });
            await driver.StartAsync("ws://localhost:9222");
            await driver.Session.SubscribeAsync(new SubscribeCommandParameters("log.entryAdded"));
            await driver.DisposeAsync();
            """),
        new("malformed SpecRange attribute applications", """
            using WebDriverBiDi;

            class Target
            {
                [SpecRange]
                public double NoArguments { get; set; }

                [SpecRange("low", "high")]
                public double WrongArgumentTypes { get; set; }

                [SpecRange(System.Math.Min(0, 1), 1)]
                public double NonConstantMinimum { get; set; }

                [SpecRange(0, System.Math.Max(0, 1))]
                public double NonConstantMaximum { get; set; }

                [SpecRange(0, 1, MinimumExclusive = 1, MaximumExclusive = 1, HasSentinel = 1, SentinelValue = "reset")]
                public double WrongNamedArgumentTypes { get; set; }
            }

            class C
            {
                void M(Target target)
                {
                    target.NoArguments = 5;
                    target.WrongArgumentTypes = 5;
                    target.NonConstantMinimum = 5;
                    target.NonConstantMaximum = 5;
                    target.WrongNamedArgumentTypes = 5;
                }
            }
            """),
        new("nullable list add without an initializer", """
            #nullable enable
            using WebDriverBiDi.Network;

            class C
            {
                void M(ContinueRequestCommandParameters parameters)
                {
                    parameters.Headers.Add(new Header("name", BytesValue.FromString("value")));
                }
            }
            """),
        new("non-generic RegisterEvent overload on a derived driver", """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            class ScriptedDriver : BiDiDriver
            {
                public void RegisterEvent(string eventName) => this.RegisterEvent<string>(eventName, info => Task.CompletedTask);
            }

            class C
            {
                void M() => new ScriptedDriver().RegisterEvent("custom.ping");
            }
            """),
        new("JsonSerializable attribute with its argument not yet typed", """
            using System;
            using System.Text.Json;
            using System.Text.Json.Serialization;
            using System.Text.Json.Serialization.Metadata;
            using WebDriverBiDi;

            record EditResult : CommandResult;

            [JsonSerializable]
            partial class EditContext : JsonSerializerContext
            {
                public EditContext() : base(null) { }
                protected override JsonSerializerOptions? GeneratedSerializerOptions => null;
                public override JsonTypeInfo? GetTypeInfo(Type type) => null;
            }
            """),
        new("as operator with its type not yet typed", """
            using WebDriverBiDi.Script;

            class C
            {
                void M(EvaluateResult result)
                {
                    object success = result as ;
                }
            }
            """),
        new("using keyword typed just before a closing brace", """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;

            class C
            {
                async Task M(BiDiDriver driver)
                {
                    EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                    observer.StartCapturingTasks();
                    await driver.DisposeAsync();
                    { using }
                }
            }
            """),
        new("unresolved and missing types of a command's result and an event's payload", """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            class UnresolvedResultParameters : CommandParameters<NotAType>
            {
                public override string MethodName => "custom.unresolved";
            }

            class MissingResultParameters : CommandParameters<>
            {
                public override string MethodName => "custom.missing";
            }

            class C
            {
                void M(BiDiDriver driver)
                {
                    driver.RegisterEvent<NotAPayload>("custom.unresolved", info => Task.CompletedTask);
                    driver.RegisterEvent<>("custom.missing", info => Task.CompletedTask);
                }
            }
            """),
        new("library names written with a namespace that does not hold them", """
            using System.Text.Json.Serialization;
            using System.Threading.Tasks;

            [JsonSerializable(typeof(WebDriverBiDi.NotAType))]
            partial class TestContext : JsonSerializerContext
            {
            }

            class C
            {
                async Task M(string url)
                {
                    WebDriverBiDi.Transport transport = new WebDriverBiDi.Transport();
                    await transport.DisposeAsync();
                    WebDriverBiDi.BiDiDriver driver = new WebDriverBiDi.BiDiDrive();
                    WebDriverBiDi.EventObserver observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                    observer.StartCapturingTasks();
                    await driver.StartAsync(url);
                    driver.RegisterEvent<string>("custom.event", e => Task.CompletedTask);
                    driver.RegisterModule(new WebDriverBiDi.CustomModule(driver));
                    await driver.DisposeAsync();
                }
            }

            // With the namespace in a second assembly, as with an extension package, the unresolved names are in none.
            namespace WebDriverBiDi.Custom
            {
                class Declared
                {
                }
            }
            """),
        new("await using declaration typed above a statement", """
            using System;
            using System.Threading.Tasks;
            using WebDriverBiDi;

            class C
            {
                async Task M(string url)
                {
                    await using BiDiDriver
                    Console.WriteLine(url);
                }
            }
            """),
        new("await using declaration typed above an awaited statement", """
            using System.Threading.Tasks;
            using WebDriverBiDi;

            class C
            {
                async Task M(string url)
                {
                    await using BiDiDriver
                    await Task.Yield();
                }
            }
            """),
        new("type argument on a parenthesized method", """
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.BrowsingContext;
            using WebDriverBiDi.Session;

            class C : BiDiDriver
            {
                async Task M()
                {
                    await (this.ExecuteCommandAsync<GetTreeCommandResult>)(new StatusCommandParameters());
                }
            }
            """),
    ];

    /// <summary>
    /// A correlation of a syntax token's text with a name: a comparison in either operand order
    /// (against a literal or against another value), the same comparison expressed as a membership
    /// test over a set of names, and the use of the text as a collection key.
    /// </summary>
    /// <remarks>
    /// The comparison alternatives deliberately do not require a string literal on the other side.
    /// The mismatches this rule exists to catch have been between a token's text and a name held in a
    /// variable — one analyzer stored a dictionary key with <c>Text</c> and looked it up with
    /// <c>ValueText</c>, another recorded a variable name with <c>Text</c> and compared it with
    /// <c>ValueText</c> — and a literal-only pattern sees neither.
    /// </remarks>
    private static readonly Regex NameComparisonUsingText = new(
        """Identifier\.Text\s*(==|!=)|(==|!=)\s*[A-Za-z_.]*Identifier\.Text|\.Contains\([^)]*Identifier\.Text\)|\[[^\]]*Identifier\.Text\]""",
        RegexOptions.Compiled);

    /// <summary>
    /// Asserts that no analyzer or code fix source compares an identifier's <c>Text</c> against a
    /// member name.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>SyntaxToken.Text</c> is the identifier exactly as written, so for the verbatim identifier
    /// <c>@AddObserver</c> — legal C# meaning precisely <c>AddObserver</c> — it is <c>"@AddObserver"</c>
    /// and no name comparison matches. Every such comparison gates an analyzer's real work, so a
    /// mismatch is a silently lost diagnostic. <c>ValueText</c> strips the escape and is the value to
    /// compare.
    /// </para>
    /// <para>
    /// This deliberately does not ban <c>Identifier.Text</c> outright. Where an identifier is emitted
    /// into generated code, <c>Text</c> is the correct choice and <c>ValueText</c> would be a defect:
    /// dropping the <c>@</c> from a variable named <c>@event</c> produces source that does not compile.
    /// Only the comparisons are constrained.
    /// </para>
    /// </remarks>
    [Fact]
    public void NameComparisonsUseValueTextNotText()
    {
        List<string> violations = [];
        foreach (string file in EnumerateAnalyzerSources())
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                if (NameComparisonUsingText.IsMatch(lines[i]))
                {
                    violations.Add($"{Path.GetFileName(file)}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        Assert.Empty(violations);
    }

    /// <summary>
    /// Confirms the convention check is actually reading the analyzer sources, so that a broken path
    /// cannot make <see cref="NameComparisonsUseValueTextNotText"/> pass by finding nothing to check.
    /// </summary>
    [Fact]
    public void AnalyzerSourcesAreFound()
    {
        List<string> sources = EnumerateAnalyzerSources().ToList();
        Assert.Contains(sources, file => Path.GetFileName(file) == "AnalyzerSymbolHelpers.cs");
        Assert.True(sources.Count > 25, $"Expected the analyzer and code fix sources, found {sources.Count}.");
    }

    /// <summary>
    /// Runs every analyzer in the package over the corpus and asserts that none of them throws.
    /// </summary>
    /// <remarks>
    /// A thrown analyzer surfaces as AD0001 and suppresses that rule for the whole file it was
    /// analyzing, so the cost of the bug is every diagnostic the rule would otherwise have produced —
    /// a loss no test for an individual rule would notice, because each of those feeds its analyzer
    /// well-formed code. Analyzers are discovered by reflection so a newly added one is covered the
    /// day it is written. Exceptions are collected from both routes they can take: the callback the
    /// host is given, and the AD0001 diagnostic a build would see.
    /// <para>
    /// The corpus is run twice: without analyzer options, and with the build property the SDK sets for
    /// a native AOT or trimmed project. A rule that does its work only in such a project returns at once
    /// without the property, so a corpus run without it would never reach that rule's code at all.
    /// </para>
    /// </remarks>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NoAnalyzerThrowsOnErroneousOrUnusualCode()
    {
        ImmutableArray<DiagnosticAnalyzer> analyzers = CreateAllAnalyzers();
        ImmutableArray<MetadataReference> references = await GetCorpusReferencesAsync();

        List<string> failures = [];
        int totalDiagnostics = 0;
        AnalyzerOptions aotOptions = new([], new GlobalAnalyzerConfigOptionsProvider(new Dictionary<string, string>() { ["build_property.EnableAotAnalyzer"] = "true" }));
        CorpusOptions[] optionSets = [new("no options", null), new("AOT enabled", aotOptions)];
        foreach (CorpusOptions optionSet in optionSets)
        {
            foreach ((string name, string source) in AnalyzerCorpus)
            {
                List<string> thrown = [];
                CSharpCompilation compilation = CSharpCompilation.Create(
                    "AnalyzerCorpus",
                    [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest), cancellationToken: TestContext.Current.CancellationToken)],
                    references,
                    new CSharpCompilationOptions(OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable));

                // Analysis runs single-threaded so that the collected list needs no synchronization and a
                // failure names the same analyzer every time.
                CompilationWithAnalyzers withAnalyzers = compilation.WithAnalyzers(
                    analyzers,
                    new CompilationWithAnalyzersOptions(
                        options: optionSet.Options!,
                        onAnalyzerException: (exception, analyzer, _) => thrown.Add($"{analyzer.GetType().Name} threw {exception.GetType().Name}: {exception.Message}"),
                        concurrentAnalysis: false,
                        logAnalyzerExecutionTime: false));

                ImmutableArray<Diagnostic> diagnostics = await withAnalyzers.GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
                thrown.AddRange(diagnostics.Where(diagnostic => diagnostic.Id == "AD0001").Select(diagnostic => diagnostic.GetMessage()));
                totalDiagnostics += diagnostics.Count(diagnostic => diagnostic.Id != "AD0001");

                if (thrown.Count > 0)
                {
                    failures.Add($"[{name}, {optionSet.Name}] {string.Join("; ", thrown)}");
                }
            }
        }

        Assert.True(failures.Count == 0, $"An analyzer threw while analyzing the corpus, which suppresses that rule for the whole file:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");

        // A corpus that failed to reference the library would bind none of the types the analyzers key
        // on, report nothing, and pass this test having exercised nothing at all.
        Assert.True(totalDiagnostics > 0, "The corpus produced no analyzer diagnostics at all, so it is not exercising the analyzers.");
    }

    /// <summary>
    /// Runs every analyzer over code longer or more deeply nested than the stack could hold as nested calls, which
    /// would end the compiler rather than fail one rule.
    /// </summary>
    /// <param name="start">What the code starts with.</param>
    /// <param name="opening">What each level opens with.</param>
    /// <param name="innermost">What the innermost level holds.</param>
    /// <param name="closing">What each level closes with.</param>
    /// <param name="end">What the code ends with.</param>
    /// <param name="levels">The number of levels.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData("text = ", "text ?? ", "text", "", ";", 400)]
    [InlineData("count = ", "flag ? 1 : ", "0", "", ";", 400)]
    [InlineData("count = ", "flag ? ", "1", " : 0", ";", 400)]
    [InlineData("count = ", "count = ", "0", "", ";", 400)]
    [InlineData("text = ", "text ??= ", "text", "", ";", 400)]
    [InlineData("_ = node", "?.Next", "", "", ";", 400)]
    [InlineData("_ = node", ".Follow()", "", "", ";", 400)]
    [InlineData("count = ", "count switch { _ => ", "0", " }", ";", 250)]
    [InlineData("", "if (flag) ", "Use(count);", "", "", 400)]
    [InlineData("", "while (flag) ", "Use(count);", "", "", 400)]
    [InlineData("", "do ", "Use(count);", " while (flag);", "", 400)]
    [InlineData("", "for (; flag;) ", "Use(count);", "", "", 400)]
    [InlineData("", "foreach (char c in text) ", "Use(count);", "", "", 150)]
    [InlineData("", "using (Open()) ", "Use(count);", "", "", 400)]
    [InlineData("", "lock (text) ", "Use(count);", "", "", 400)]
    [InlineData("", "try { ", "Use(count);", " } finally { }", "", 400)]
    [InlineData("", "switch (count) { case 0: ", "Use(count);", " break; }", "", 400)]
    [InlineData("", "{ ", "Use(count);", " }", "", 400)]
    [InlineData("if (", "flag && ", "flag", "", ") { Use(count); }", 9000)]
    [InlineData("if (", "flag || ", "flag", "", ") { return; }", 9000)]
    [InlineData("if (result is ", "EvaluateResultException or ", "EvaluateResultException", "", ") { return; }", 9000)]
    [InlineData("", "if (count == 1) { } else ", "{ }", "", "", 2000)]
    [InlineData("if (", "!", "flag", "", ") { return; }", 400)]
    [InlineData("if (", "(", "flag", ")", ") { return; }", 400)]
    [InlineData("Use(", "count + ", "0", "", ");", 3000)]
    public async Task NoAnalyzerOverflowsTheStackOnLongOrDeepCode(string start, string opening, string innermost, string closing, string end, int levels)
    {
        string repeated = start + string.Concat(Enumerable.Repeat(opening, levels)) + innermost + string.Concat(Enumerable.Repeat(closing, levels)) + end;
        string conditions = string.Join(" && ", Enumerable.Repeat("flag", levels));
        string source = $$"""
            #nullable enable
            using System;
            using System.IO;
            using System.Threading.Tasks;
            using WebDriverBiDi;
            using WebDriverBiDi.Log;
            using WebDriverBiDi.Network;
            using WebDriverBiDi.Script;

            class Node
            {
                public Node? Next { get; set; }

                public Node Follow() => this;
            }

            class C
            {
                static void Use(int count) { }

                static IDisposable Open() => new MemoryStream();

                async Task M(string url, bool flag, int count, string text, Node node, EvaluateResult result, ContinueRequestCommandParameters parameters)
                {
                    BiDiDriver driver = new BiDiDriver();
                    EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e =>
                    {
                        Task handled = Task.Delay(1);
                        if ({{conditions}} && handled.IsCompleted)
                        {
                            handled.Wait();
                        }
                    });
                    await driver.StartAsync(url);
                    {{repeated}}
                    observer.StartCapturingTasks();
                    EvaluateResultSuccess success = (EvaluateResultSuccess)result;
                    {{repeated}}
                    parameters.Headers.Add(new Header("name", "value"));
                    await driver.StopAsync();
                    await driver.DisposeAsync();
                }
            }
            """;
        List<string> thrown = [];
        CSharpCompilation compilation = CSharpCompilation.Create(
            "AnalyzerCorpus",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest), cancellationToken: TestContext.Current.CancellationToken)],
            await GetCorpusReferencesAsync(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        CompilationWithAnalyzers withAnalyzers = compilation.WithAnalyzers(
            CreateAllAnalyzers(),
            new CompilationWithAnalyzersOptions(
                options: null!,
                onAnalyzerException: (exception, analyzer, _) => thrown.Add($"{analyzer.GetType().Name} threw {exception.GetType().Name}: {exception.Message}"),
                concurrentAnalysis: false,
                logAnalyzerExecutionTime: false));

        await withAnalyzers.GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        Assert.Empty(thrown);
    }

    /// <summary>
    /// Runs every code fix over what the analyzers report on the corpus, and asserts that none of them throws, either
    /// when the editor asks for its fixes or when one of them is applied.
    /// </summary>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Fact]
    public async Task NoCodeFixThrowsOnErroneousOrUnusualCode()
    {
        ImmutableArray<DiagnosticAnalyzer> analyzers = CreateAllAnalyzers();
        ImmutableArray<MetadataReference> references = await GetCorpusReferencesAsync();
        List<CodeFixProvider> providers = [.. typeof(BiDiDriver001_ModuleRegistrationAfterStartCodeFixProvider).Assembly
            .GetTypes()
            .Where(type => !type.IsAbstract && typeof(CodeFixProvider).IsAssignableFrom(type))
            .Select(type => (CodeFixProvider)Activator.CreateInstance(type)!)];

        List<string> failures = [];
        int appliedActions = 0;
        foreach ((string name, string source) in AnalyzerCorpus)
        {
            using AdhocWorkspace workspace = new();
            Document document = workspace.AddProject("AnalyzerCorpus", LanguageNames.CSharp)
                .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable))
                .WithParseOptions(new CSharpParseOptions(LanguageVersion.Latest))
                .AddMetadataReferences(references)
                .AddDocument("Test0.cs", source);
            Compilation compilation = (await document.Project.GetCompilationAsync(TestContext.Current.CancellationToken))!;
            ImmutableArray<Diagnostic> diagnostics = await compilation.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
            foreach (Diagnostic diagnostic in diagnostics)
            {
                foreach (CodeFixProvider provider in providers.Where(provider => provider.FixableDiagnosticIds.Contains(diagnostic.Id)))
                {
                    try
                    {
                        List<CodeAction> actions = [];
                        await provider.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), TestContext.Current.CancellationToken));
                        foreach (CodeAction action in actions)
                        {
                            await action.GetOperationsAsync(TestContext.Current.CancellationToken);
                            appliedActions++;
                        }
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        failures.Add($"[{name}] {provider.GetType().Name} threw {exception.GetType().Name}: {exception.Message}");
                    }
                }
            }
        }

        Assert.True(failures.Count == 0, $"A code fix threw:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
        Assert.True(appliedActions > 0, "The corpus produced no code fix at all, so it is not exercising the fixes.");
    }

    /// <summary>
    /// Confirms the reflection discovery finds the whole analyzer package, so that a discovery that
    /// silently returned nothing could not make <see cref="NoAnalyzerThrowsOnErroneousOrUnusualCode"/>
    /// pass with no analyzer having run.
    /// </summary>
    [Fact]
    public void EveryAnalyzerIsDiscovered()
    {
        ImmutableArray<DiagnosticAnalyzer> analyzers = CreateAllAnalyzers();
        Assert.True(analyzers.Length >= 40, $"Expected the full analyzer package, found {analyzers.Length}.");

        IEnumerable<string> ids = analyzers.SelectMany(analyzer => analyzer.SupportedDiagnostics).Select(descriptor => descriptor.Id).Distinct();
        Assert.Contains("BIDI001", ids);
        Assert.Contains("BIDI031", ids);
    }

    private static ImmutableArray<DiagnosticAnalyzer> CreateAllAnalyzers()
    {
        return
        [
            .. typeof(BiDiDriver001_ModuleRegistrationAfterStartAnalyzer).Assembly
                .GetTypes()
                .Where(type => !type.IsAbstract && typeof(DiagnosticAnalyzer).IsAssignableFrom(type))
                .Select(type => (DiagnosticAnalyzer)Activator.CreateInstance(type)!)
                .OrderBy(analyzer => analyzer.GetType().Name, StringComparer.Ordinal),
        ];
    }

    private static async Task<ImmutableArray<MetadataReference>> GetCorpusReferencesAsync()
    {
        ImmutableArray<MetadataReference> references = await ReferenceAssemblies.Net.Net100.ResolveAsync(LanguageNames.CSharp, TestContext.Current.CancellationToken);
        return references.Add(MetadataReference.CreateFromFile(AnalyzerTestHelpers.GetWebDriverBiDiAssemblyPath()));
    }

    private static IEnumerable<string> EnumerateAnalyzerSources()
    {
        string repositoryRoot = AnalyzerTestHelpers.FindRepositoryRoot();
        foreach (string projectDirectory in new[] { "WebDriverBiDi.Analyzers", "WebDriverBiDi.Analyzers.CodeFixProviders" })
        {
            string directory = Path.Combine(repositoryRoot, "src", projectDirectory);
            foreach (string file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
            {
                // Skip build intermediates, which contain generated copies of these sources.
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                    file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                {
                    continue;
                }

                yield return file;
            }
        }
    }

    /// <summary>
    /// Tests that the syntactic name filter BIDI022 and BIDI033 share names every extension-data property the
    /// library declares.
    /// </summary>
    /// <remarks>
    /// Both rules decide what to report from the <c>[JsonExtensionData]</c> attribute, but reject a receiver
    /// by written name first so that most are dismissed without a bind. A dictionary added to the library
    /// under a name the filter does not list would be skipped before the attribute was ever consulted, and
    /// the cost would be a silently missing warning rather than a failing test anywhere else.
    /// </remarks>
    [Fact]
    public void ExtensionDataPropertyNamesCoverTheLibrary()
    {
        System.Reflection.Assembly library = typeof(BiDiDriver).Assembly;
        List<string> declaredNames = library.GetTypes()
            .SelectMany(type => type.GetProperties(System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.DeclaredOnly))
            .Where(property => property.GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonExtensionDataAttribute), inherit: false).Length > 0)
            .Select(property => property.Name)
            .Distinct()
            .OrderBy(name => name, System.StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(declaredNames);

        // Read the filter from the analyzer source, as the other conventions here do, rather than widening
        // the analyzer's surface to expose it to this test.
        string analyzerSource = File.ReadAllText(Path.Combine(
            AnalyzerTestHelpers.FindRepositoryRoot(),
            "src",
            "WebDriverBiDi.Analyzers",
            "AnalyzerSymbolHelpers.cs"));
        Match filter = Regex.Match(analyzerSource, @"ExtensionDataPropertyNames = new\(StringComparer\.Ordinal\)\s*\{(?<names>[^}]*)\}");
        Assert.True(filter.Success, "Could not find the ExtensionDataPropertyNames initializer in AnalyzerSymbolHelpers.");

        HashSet<string> filteredNames = Regex.Matches(filter.Groups["names"].Value, "\"(?<name>[^\"]+)\"")
            .Select(match => match.Groups["name"].Value)
            .ToHashSet(System.StringComparer.Ordinal);

        List<string> unlisted = declaredNames
            .Where(name => !filteredNames.Contains(name))
            .ToList();

        Assert.True(
            unlisted.Count == 0,
            $"BIDI022 and BIDI033 would skip these [JsonExtensionData] properties before binding them: {string.Join(", ", unlisted)}. Add them to AnalyzerSymbolHelpers.ExtensionDataPropertyNames.");
    }

    private sealed record CorpusEntry(string Name, string Source);

    private sealed record CorpusOptions(string Name, AnalyzerOptions? Options);

    /// <summary>
    /// Supplies the given global analyzer options, as a project's build properties are supplied, and no options for
    /// any individual file.
    /// </summary>
    private sealed class GlobalAnalyzerConfigOptionsProvider(Dictionary<string, string> globalOptions) : AnalyzerConfigOptionsProvider
    {
        private static readonly DictionaryAnalyzerConfigOptions NoOptions = new([]);

        public override AnalyzerConfigOptions GlobalOptions { get; } = new DictionaryAnalyzerConfigOptions(globalOptions);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => NoOptions;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => NoOptions;
    }

    private sealed class DictionaryAnalyzerConfigOptions(Dictionary<string, string> options) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value) => options.TryGetValue(key, out value);
    }
}
