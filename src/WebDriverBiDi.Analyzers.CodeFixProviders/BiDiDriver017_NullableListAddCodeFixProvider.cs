// <copyright file="BiDiDriver017_NullableListAddCodeFixProvider.cs" company="WebDriverBiDi.NET Committers">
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
using Microsoft.CodeAnalysis.Simplification;

/// <summary>
/// Code fix provider for BIDI017 that wraps the receiver in a null-coalescing assignment (??=)
/// when adding to a nullable list property.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BiDiDriver017_NullableListAddCodeFixProvider))]
[Shared]
public class BiDiDriver017_NullableListAddCodeFixProvider : CodeFixProvider
{
    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(BiDiDriver017_NullableListAddAnalyzer.DiagnosticId);

    /// <inheritdoc/>
    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc/>
    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        SyntaxNode? root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);

        Diagnostic diagnostic = context.Diagnostics.First();
        Microsoft.CodeAnalysis.Text.TextSpan diagnosticSpan = diagnostic.Location.SourceSpan;

        // The diagnostic covers the receiver exactly; the first call above its first token may be one inside it
        // (GetParameters().Headers.Add(header)). A receiver reached through a conditional access, p?.Headers or
        // holder?.Parameters.Headers, cannot be assigned; it begins with the binding to that access.
        // Every token of a tree has a parent.
        ExpressionSyntax receiver = (ExpressionSyntax)root!.FindNode(diagnosticSpan, getInnermostNodeForTie: true);
        if (receiver.GetFirstToken().Parent!.FirstAncestorOrSelf<ExpressionSyntax>() is MemberBindingExpressionSyntax or ElementBindingExpressionSyntax)
        {
            return;
        }

        // The analyzer reports the receiver of an Add-like call, so its parent is that call's member access.
        MemberAccessExpressionSyntax memberAccess = (MemberAccessExpressionSyntax)receiver.Parent!;
        InvocationExpressionSyntax invocation = (InvocationExpressionSyntax)memberAccess.Parent!;

        string elementTypeName = diagnostic.Properties[BiDiDriver017_NullableListAddAnalyzer.ElementTypeFullNamePropertyName]!;

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Use ??= to initialize list before adding",
                createChangedDocument: c => ApplyFixAsync(context.Document, invocation, memberAccess, elementTypeName, c),
                equivalenceKey: "UseNullCoalescingAssignment"),
            diagnostic);
    }

    private static async Task<Document> ApplyFixAsync(
        Document document,
        InvocationExpressionSyntax invocation,
        MemberAccessExpressionSyntax memberAccess,
        string elementTypeName,
        CancellationToken cancellationToken)
    {
        SyntaxNode root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;

        // Create: (receiver ??= new List<ElementType>()).Add(...). The receiver's leading trivia, a comment or a
        // preprocessor directive above the statement among it, stays ahead of the opening parenthesis. A null-forgiving
        // operator is dropped, since it may not be assigned through (CS8598), with the parentheses around it.
        ExpressionSyntax receiver = memberAccess.Expression;
        while (receiver is ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax)
        {
            receiver = receiver is ParenthesizedExpressionSyntax wrapped ? wrapped.Expression : ((PostfixUnaryExpressionSyntax)receiver).Operand;
        }

        receiver = receiver.WithoutLeadingTrivia();

        // Create new List<ElementType>(). The element type arrives fully qualified
        // (global::WebDriverBiDi.Network.Header), which resolves whether or not the file imports the
        // type's namespace; the simplifier annotation lets the host reduce it to the shortest name
        // that resolves at the insertion point. List itself is qualified for the same reason: adding to
        // one of these properties needs no using for System.Collections.Generic, so a file that
        // legitimately lacks one would otherwise be handed a fix that does not compile.
        TypeSyntax elementTypeSyntax = SyntaxFactory.ParseTypeName(elementTypeName).WithAdditionalAnnotations(Simplifier.Annotation);
        TypeSyntax listTypeSyntax = SyntaxFactory.QualifiedName(
            SyntaxFactory.ParseName("global::System.Collections.Generic"),
            SyntaxFactory.GenericName(
                SyntaxFactory.Identifier("List"),
                SyntaxFactory.TypeArgumentList(SyntaxFactory.SingletonSeparatedList(elementTypeSyntax))))
            .WithAdditionalAnnotations(Simplifier.Annotation);
        ObjectCreationExpressionSyntax listCreation = SyntaxFactory.ObjectCreationExpression(
            listTypeSyntax,
            SyntaxFactory.ArgumentList(),
            null);

        // Create receiver ??= new List<ElementType>(). No fallback is needed for a language version
        // without ??=, which arrived in C# 8: the diagnostic this fixes is reported only for a property
        // whose type is an annotated nullable reference type, and those annotations arrived in C# 8 as
        // well. Below it the analyzer sees no annotation, reports nothing, and this fix is never asked
        // for. BIDI017CodeFixProviderTests pins that.
        AssignmentExpressionSyntax coalescingAssignment = SyntaxFactory.AssignmentExpression(
            SyntaxKind.CoalesceAssignmentExpression,
            receiver,
            listCreation);

        // Wrap in parentheses: (receiver ??= new List<ElementType>())
        ParenthesizedExpressionSyntax parenthesized = SyntaxFactory.ParenthesizedExpression(coalescingAssignment)
            .WithLeadingTrivia(memberAccess.Expression.GetLeadingTrivia());

        // Create new member access: (receiver ??= new List<ElementType>()).Add
        MemberAccessExpressionSyntax newMemberAccess = SyntaxFactory.MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression,
            parenthesized,
            memberAccess.Name);

        // Create new invocation: (receiver ??= new List<ElementType>()).Add(...)
        InvocationExpressionSyntax newInvocation = invocation.WithExpression(newMemberAccess);

        SyntaxNode newRoot = root.ReplaceNode(invocation, newInvocation);

        return document.WithSyntaxRoot(newRoot);
    }
}
