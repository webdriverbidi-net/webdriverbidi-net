// <copyright file="SequentialDocumentFixAllProvider.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// A "Fix all" provider that applies one fix at a time, each to the document the previous fix produced.
/// </summary>
/// <remarks>
/// <see cref="WellKnownFixAllProviders.BatchFixer"/> computes every fix against the original document and
/// merges the results, dropping changes whose spans intersect. Fixes that rewrite one shared node -- the
/// events argument every BIDI005 diagnostic in a member extends, or the statement BIDI001, BIDI002,
/// BIDI003 and BIDI009 each insert next to -- all touch the same span, so batching keeps one and silently
/// discards the rest. Applying the fixes in turn composes them, but each fix moves the code after it, so
/// the diagnostics are computed again, by running the provider's analyzer over the document the last fix
/// produced, before the next fix is chosen; a span reported against an earlier version of the document
/// locates the wrong node.
/// </remarks>
internal sealed class SequentialDocumentFixAllProvider : FixAllProvider
{
    private readonly CodeFixProvider codeFixProvider;
    private readonly DiagnosticAnalyzer analyzer;
    private readonly SequentialFixOrder fixOrder;

    private SequentialDocumentFixAllProvider(CodeFixProvider codeFixProvider, DiagnosticAnalyzer analyzer, SequentialFixOrder fixOrder)
    {
        this.codeFixProvider = codeFixProvider;
        this.analyzer = analyzer;
        this.fixOrder = fixOrder;
    }

    /// <summary>
    /// Creates a provider that applies the given code fix's actions one after another.
    /// </summary>
    /// <param name="codeFixProvider">The code fix whose actions to apply.</param>
    /// <param name="analyzer">The analyzer reporting the diagnostics the code fix fixes, run again after each fix.</param>
    /// <param name="fixOrder">The order in which a document's diagnostics are fixed.</param>
    /// <returns>The fix-all provider.</returns>
    public static FixAllProvider Create(CodeFixProvider codeFixProvider, DiagnosticAnalyzer analyzer, SequentialFixOrder fixOrder)
    {
        return new SequentialDocumentFixAllProvider(codeFixProvider, analyzer, fixOrder);
    }

    /// <inheritdoc/>
    public override Task<CodeAction?> GetFixAsync(FixAllContext fixAllContext)
    {
        // Document scope carries the document; the wider scopes enumerate the projects they cover. The
        // host never asks for a scope this provider did not declare support for.
        List<Document> documents = fixAllContext.Scope == FixAllScope.Document
            ? new List<Document> { fixAllContext.Document! }
            : fixAllContext.Solution.Projects
                .Where(project => fixAllContext.Scope == FixAllScope.Solution || project.Id == fixAllContext.Project.Id)
                .SelectMany(project => project.Documents)
                .ToList();

        CodeAction fixAll = CodeAction.Create(
            "Fix all occurrences",
            cancellationToken => this.FixDocumentsAsync(fixAllContext, documents, cancellationToken));
        return Task.FromResult<CodeAction?>(fixAll);
    }

    private async Task<Solution> FixDocumentsAsync(FixAllContext fixAllContext, List<Document> documents, CancellationToken cancellationToken)
    {
        Solution solution = fixAllContext.Solution;
        foreach (Document document in documents)
        {
            Document current = solution.GetDocument(document.Id)!;
            ImmutableArray<Diagnostic> diagnostics = await fixAllContext.GetDocumentDiagnosticsAsync(document).ConfigureAwait(false);

            // Each fix clears the diagnostic it was offered for, so a document never needs more fixes than it
            // started with; the bound keeps a fix that failed to do so from being applied without end.
            for (int remainingFixes = diagnostics.Length; remainingFixes > 0; remainingFixes--)
            {
                Document? fixedDocument = await this.ApplyFirstFixAsync(current, diagnostics, cancellationToken).ConfigureAwait(false);
                if (fixedDocument is null)
                {
                    break;
                }

                current = fixedDocument;
                solution = current.Project.Solution;
                diagnostics = await this.GetDiagnosticsAsync(current, fixAllContext.DiagnosticIds, cancellationToken).ConfigureAwait(false);
            }
        }

        return solution;
    }

    private async Task<Document?> ApplyFirstFixAsync(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        IEnumerable<Diagnostic> ordered = this.fixOrder == SequentialFixOrder.DocumentOrder
            ? diagnostics.OrderBy(diagnostic => diagnostic.Location.SourceSpan.Start)
            : diagnostics.OrderByDescending(diagnostic => diagnostic.Location.SourceSpan.Start);
        foreach (Diagnostic diagnostic in ordered)
        {
            // Each of the providers this serves registers one action per diagnostic, and none for a
            // diagnostic it declines to fix, which is passed over for the next.
            List<CodeAction> actions = new();
            CodeFixContext context = new(document, diagnostic, (action, _) => actions.Add(action), cancellationToken);
            await this.codeFixProvider.RegisterCodeFixesAsync(context).ConfigureAwait(false);
            if (actions.Count == 0)
            {
                continue;
            }

            ImmutableArray<CodeActionOperation> operations = await actions[0].GetOperationsAsync(cancellationToken).ConfigureAwait(false);
            return operations.OfType<ApplyChangesOperation>().First().ChangedSolution.GetDocument(document.Id);
        }

        return null;
    }

    private async Task<ImmutableArray<Diagnostic>> GetDiagnosticsAsync(Document document, ImmutableHashSet<string> diagnosticIds, CancellationToken cancellationToken)
    {
        // Every analyzer this provider serves reports from syntax node actions, whose diagnostics are the
        // semantic diagnostics of the document they are reported in. Running the analyzer through the
        // project's options honors the same #pragma and severity configuration the host applied.
        Compilation compilation = (await document.Project.GetCompilationAsync(cancellationToken).ConfigureAwait(false))!;
        SyntaxTree syntaxTree = (await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false))!;
        SemanticModel semanticModel = compilation.GetSemanticModel(syntaxTree);
        CompilationWithAnalyzers compilationWithAnalyzers = compilation.WithAnalyzers(ImmutableArray.Create(this.analyzer), document.Project.AnalyzerOptions);
        ImmutableArray<Diagnostic> diagnostics = await compilationWithAnalyzers.GetAnalyzerSemanticDiagnosticsAsync(semanticModel, null, cancellationToken).ConfigureAwait(false);
        return diagnostics.Where(diagnostic => diagnosticIds.Contains(diagnostic.Id)).ToImmutableArray();
    }
}
