// <copyright file="SequentialFixAllScopeTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers.Tests;

using System.Collections.Immutable;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

/// <summary>
/// Tests that the fix-all provider that applies fixes one after another changes only the documents of the scope asked for.
/// </summary>
public class SequentialFixAllScopeTests
{
    private const string Source = """
        using System.Threading.Tasks;
        using WebDriverBiDi;
        using WebDriverBiDi.Log;

        public class CLASSNAME
        {
            public async Task Run(BiDiDriver driver)
            {
                using EventObserver<EntryAddedEventArgs> observer = driver.Log.OnEntryAdded.AddObserver(e => { });
                await observer.WaitForCapturedTasksAsync(1, System.TimeSpan.FromSeconds(1));
            }
        }
        """;

    /// <summary>
    /// Tests that each scope changes its own documents and no others.
    /// </summary>
    /// <param name="scope">The scope to fix.</param>
    /// <param name="expectedFixedDocuments">The names of the documents that must change.</param>
    /// <returns>A <see cref="Task"/> representing the asynchronous unit test.</returns>
    [Theory]
    [InlineData(FixAllScope.Document, "First.cs")]
    [InlineData(FixAllScope.Project, "First.cs Second.cs")]
    [InlineData(FixAllScope.Solution, "First.cs Second.cs Other.cs")]
    public async Task FixAll_ChangesOnlyTheDocumentsOfItsScope(FixAllScope scope, string expectedFixedDocuments)
    {
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;
        ImmutableArray<MetadataReference> references = await ReferenceAssemblies.Net.Net100.ResolveAsync(LanguageNames.CSharp, cancellationToken);
        references = references.Add(MetadataReference.CreateFromFile(AnalyzerTestHelpers.GetWebDriverBiDiAssemblyPath()));

        using AdhocWorkspace workspace = new();
        Solution solution = workspace.CurrentSolution;
        ProjectId projectId = ProjectId.CreateNewId();
        ProjectId otherProjectId = ProjectId.CreateNewId();
        solution = AddProject(solution, projectId, "Project", references);
        solution = AddProject(solution, otherProjectId, "OtherProject", references);
        DocumentId firstDocumentId = DocumentId.CreateNewId(projectId);
        solution = solution.AddDocument(firstDocumentId, "First.cs", Source.Replace("CLASSNAME", "First"))
            .AddDocument(DocumentId.CreateNewId(projectId), "Second.cs", Source.Replace("CLASSNAME", "Second"))
            .AddDocument(DocumentId.CreateNewId(otherProjectId), "Other.cs", Source.Replace("CLASSNAME", "Other"));

        BiDiDriver020_CaptureSessionNotStartedCodeFixProvider codeFixProvider = new();
        FixAllContext context = new(
            solution.GetDocument(firstDocumentId)!,
            codeFixProvider,
            scope,
            null,
            codeFixProvider.FixableDiagnosticIds,
            new AnalyzerDiagnosticProvider(),
            cancellationToken);
        CodeAction? action = await codeFixProvider.GetFixAllProvider().GetFixAsync(context);
        Assert.NotNull(action);
        ImmutableArray<CodeActionOperation> operations = await action.GetOperationsAsync(cancellationToken);
        Solution fixedSolution = Assert.Single(operations.OfType<ApplyChangesOperation>()).ChangedSolution;

        List<string> fixedDocuments = [];
        foreach (Document document in fixedSolution.Projects.SelectMany(project => project.Documents))
        {
            string text = (await document.GetTextAsync(cancellationToken)).ToString();
            if (text.Contains("observer.StartCapturingTasks();"))
            {
                fixedDocuments.Add(document.Name);
            }
        }

        Assert.Equal(expectedFixedDocuments.Split(' ').Order(), fixedDocuments.Order());
    }

    private static Solution AddProject(Solution solution, ProjectId projectId, string name, ImmutableArray<MetadataReference> references)
    {
        return solution.AddProject(projectId, name, name, LanguageNames.CSharp)
            .WithProjectCompilationOptions(projectId, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .AddMetadataReferences(projectId, references);
    }

    private sealed class AnalyzerDiagnosticProvider : FixAllContext.DiagnosticProvider
    {
        public override async Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken)
        {
            Compilation compilation = (await project.GetCompilationAsync(cancellationToken))!;
            return await compilation.WithAnalyzers([new BiDiDriver020_CaptureSessionNotStartedAnalyzer()]).GetAnalyzerDiagnosticsAsync(cancellationToken);
        }

        public override async Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken)
        {
            SyntaxTree? syntaxTree = await document.GetSyntaxTreeAsync(cancellationToken);
            return (await this.GetAllDiagnosticsAsync(document.Project, cancellationToken)).Where(diagnostic => diagnostic.Location.SourceTree == syntaxTree);
        }

        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken)
        {
            return Task.FromResult<IEnumerable<Diagnostic>>([]);
        }
    }
}
