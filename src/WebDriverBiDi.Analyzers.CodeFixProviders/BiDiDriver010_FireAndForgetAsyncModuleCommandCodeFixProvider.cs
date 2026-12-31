// <copyright file="BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider.cs" company="WebDriverBiDi.NET Committers">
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
/// Code fix provider for BIDI010 that awaits a fire-and-forget module command.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider))]
[Shared]
public class BiDiDriver010_FireAndForgetAsyncModuleCommandCodeFixProvider : CodeFixProvider
{
    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(BiDiDriver010_FireAndForgetAsyncModuleCommandAnalyzer.DiagnosticId);

    /// <inheritdoc/>
    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc/>
    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        SyntaxNode root = (await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false))!;

        Diagnostic diagnostic = context.Diagnostics.First();

        // The diagnostic covers the reported call exactly; the first call above its first token may be an inner one
        // (GetDriver().Session.StatusAsync(), holder?.GetDriver().Session.StatusAsync()).
        InvocationExpressionSyntax invocation = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<InvocationExpressionSyntax>()!;

        // Only offer the fix where `await` is legal. Adding it inside a synchronous method would
        // replace one compile error's worth of trouble with another (CS4033), so a caller that has to
        // become async first is left to make that decision.
        if (!CodeFixHelpers.IsInAsyncContext(invocation))
        {
            return;
        }

        // A call made through `?.` is reported at the inner invocation, which starts at the member
        // binding's dot. Awaiting that node alone would splice the `await` into the middle of the
        // conditional access, so climb out of every conditional access the call is the right-hand
        // side of: the whole access is the expression to await.
        ExpressionSyntax target = invocation;
        while (target.Parent is ConditionalAccessExpressionSyntax conditionalAccess && conditionalAccess.WhenNotNull == target)
        {
            target = conditionalAccess;
        }

        // A call further inside a conditional access's chain, driver?.StopAsync().ConfigureAwait(false), cannot be
        // awaited on its own.
        if (target.Ancestors().OfType<ConditionalAccessExpressionSyntax>().Any(conditionalAccess => conditionalAccess.WhenNotNull.Span.Contains(target.Span)))
        {
            return;
        }

        // A call that a longer chain continues from, driver.Session.StatusAsync().ConfigureAwait(false), is awaited
        // through the end of the chain, which is what `await` written in front of it means. The chain may continue
        // from parentheses or a null-forgiving operator around the call.
        ExpressionSyntax wrapped = target;
        while (wrapped.Parent is MemberAccessExpressionSyntax or InvocationExpressionSyntax or ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax)
        {
            wrapped = (ExpressionSyntax)wrapped.Parent;
            if (wrapped is InvocationExpressionSyntax)
            {
                target = wrapped;
            }
        }

        // A conditional access over a value-type awaitable yields that type's nullable form, which only
        // `default` stands in for; the reference-typed awaitables take Task.CompletedTask. The analyzer
        // reports an invocation only once it has bound the called method, so the symbol is present and
        // is a method: the null-forgiving operator and the cast express an invariant this library owns.
        SemanticModel semanticModel = (await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false))!;
        IMethodSymbol method = (IMethodSymbol)semanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol!;
        bool isValueTypeAwaitable = method.ReturnType.IsValueType;

        // A chain that continues in a way the climb above does not follow, (driver.StopAsync())?.ConfigureAwait(false),
        // cannot use the awaited result.
        Document fixedDocument = AddAwait(context.Document, root, target, isValueTypeAwaitable);
        if (await CodeFixHelpers.IntroducesCompileErrorsAsync(semanticModel, fixedDocument, context.CancellationToken).ConfigureAwait(false))
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Await the command",
                createChangedDocument: _ => Task.FromResult(fixedDocument),
                equivalenceKey: "AwaitModuleCommand"),
            diagnostic);
    }

    private static Document AddAwait(
        Document document,
        SyntaxNode root,
        ExpressionSyntax target,
        bool isValueTypeAwaitable)
    {
        ExpressionSyntax operand = target.WithoutLeadingTrivia();
        if (target is ConditionalAccessExpressionSyntax)
        {
            // `driver?.CommandAsync()` is null when the receiver is, and awaiting null throws, so the
            // access is coalesced to an already-completed awaitable. That keeps what `?.` asked for --
            // do nothing when the receiver is null -- instead of introducing a NullReferenceException
            // the discarded call never had. `Task.CompletedTask` is fully qualified so the fix compiles
            // without a using, and is reduced again where one exists. The coalesced type of a
            // `Task<T>` is `Task`, which is all the rewritten statement needs: BIDI010 fires only where
            // the result was discarded.
            ExpressionSyntax completedAwaitable = isValueTypeAwaitable
                ? SyntaxFactory.LiteralExpression(SyntaxKind.DefaultLiteralExpression)
                : SyntaxFactory.ParseExpression("System.Threading.Tasks.Task.CompletedTask").WithAdditionalAnnotations(Simplifier.Annotation);

            SyntaxToken coalesceOperator = SyntaxFactory.Token(
                SyntaxFactory.TriviaList(SyntaxFactory.Space),
                SyntaxKind.QuestionQuestionToken,
                SyntaxFactory.TriviaList(SyntaxFactory.Space));

            // `await` binds tighter than `??`, so the coalesce has to be parenthesized.
            operand = SyntaxFactory.ParenthesizedExpression(
                SyntaxFactory.BinaryExpression(SyntaxKind.CoalesceExpression, operand, coalesceOperator, completedAwaitable));
        }

        else if (target.Parent is ForStatementSyntax forStatement && forStatement.Initializers.Contains(target))
        {
            // `for (await driver.StopAsync(); ...)` would parse as the declaration of a variable named driver.
            operand = SyntaxFactory.ParenthesizedExpression(operand);
        }

        // The diagnostic fires only where the call stands alone as a statement's expression, so the
        // awaited node carries the statement's leading trivia; move it to the await so the indentation
        // and any preceding comment stay put.
        AwaitExpressionSyntax awaitExpression = SyntaxFactory.AwaitExpression(operand)
            .WithLeadingTrivia(target.GetLeadingTrivia());

        return document.WithSyntaxRoot(root.ReplaceNode(target, awaitExpression));
    }
}
