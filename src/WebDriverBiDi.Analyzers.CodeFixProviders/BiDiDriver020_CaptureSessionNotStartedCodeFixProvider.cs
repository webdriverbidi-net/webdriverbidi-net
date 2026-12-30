// <copyright file="BiDiDriver020_CaptureSessionNotStartedCodeFixProvider.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// Code fix provider for BIDI020 that inserts a <c>StartCapturingTasks()</c> call before the
/// offending <c>WaitForCapturedTasksCompleteAsync</c> or <c>WaitForCapturedTasksAsync</c> invocation.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BiDiDriver020_CaptureSessionNotStartedCodeFixProvider))]
[Shared]
public class BiDiDriver020_CaptureSessionNotStartedCodeFixProvider : CodeFixProvider
{
    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(BiDiDriver020_CaptureSessionNotStartedAnalyzer.DiagnosticId);

    /// <inheritdoc/>
    // A start inserted for one wait may make another's unnecessary, which only re-analysis between the fixes shows.
    public sealed override FixAllProvider GetFixAllProvider() => SequentialDocumentFixAllProvider.Create(this, new BiDiDriver020_CaptureSessionNotStartedAnalyzer(), SequentialFixOrder.DocumentOrder);

    /// <inheritdoc/>
    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        SyntaxNode? root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);

        Diagnostic diagnostic = context.Diagnostics.First();
        Microsoft.CodeAnalysis.Text.TextSpan diagnosticSpan = diagnostic.Location.SourceSpan;

        InvocationExpressionSyntax invocation = root!.FindToken(diagnosticSpan.Start)
            .Parent!.AncestorsAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .First();

        StatementSyntax targetStatement = invocation.FirstAncestorOrSelf<StatementSyntax>()!;
        if (CodeFixHelpers.FollowsConditionalDirective(targetStatement.GetFirstToken()) || CodeFixHelpers.DeclaresRootOf(targetStatement, invocation.Expression))
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Add StartCapturingTasks() before this call",
                createChangedDocument: c => AddStartCapturingAsync(context.Document, invocation, targetStatement, c),
                equivalenceKey: "AddStartCapturingTasks"),
            diagnostic);
    }

    private static async Task<Document> AddStartCapturingAsync(Document document, InvocationExpressionSyntax invocation, StatementSyntax targetStatement, CancellationToken cancellationToken)
    {
        SyntaxNode root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;

        // Build: observer.StartCapturingTasks(); with the receiver as the wait writes it, (observer) or observer!, or
        // observer?.StartCapturingTasks(); for a wait made through a conditional access.
        IdentifierNameSyntax methodName = SyntaxFactory.IdentifierName("StartCapturingTasks");
        ExpressionSyntax startCapturing = invocation.Expression is MemberAccessExpressionSyntax memberAccess
            ? SyntaxFactory.InvocationExpression(
                SyntaxFactory.MemberAccessExpression(SyntaxKind.SimpleMemberAccessExpression, memberAccess.Expression.WithoutTrivia(), methodName))
            : SyntaxFactory.ConditionalAccessExpression(
                invocation.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>()!.Expression.WithoutTrivia(),
                SyntaxFactory.InvocationExpression(SyntaxFactory.MemberBindingExpression(methodName)));

        // The new statement's leading trivia is left elastic, so the formatter indents it. Copying the wait
        // statement's leading trivia would also copy any comment above the wait, leaving it duplicated.
        ExpressionStatementSyntax startCapturingStatement =
            SyntaxFactory.ExpressionStatement(startCapturing)
                .WithLeadingTrivia(SyntaxFactory.ElasticMarker)
                .WithTrailingTrivia(SyntaxFactory.ElasticLineFeed);

        SyntaxNode newRoot = CodeFixHelpers.InsertStatementBefore(root, targetStatement, startCapturingStatement);
        return document.WithSyntaxRoot(newRoot);
    }
}
