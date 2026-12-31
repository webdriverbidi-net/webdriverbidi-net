// <copyright file="BiDiDriver012_StopAsyncBeforeDisposeAsyncCodeFixProvider.cs" company="WebDriverBiDi.NET Committers">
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
/// Code fix provider for BIDI012 and BIDI043 that inserts StopAsync before DisposeAsync.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BiDiDriver012_StopAsyncBeforeDisposeAsyncCodeFixProvider))]
[Shared]
public class BiDiDriver012_StopAsyncBeforeDisposeAsyncCodeFixProvider : CodeFixProvider
{
    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(BiDiDriver012_StopAsyncBeforeDisposeAsyncAnalyzer.DiagnosticId, BiDiDriver012_StopAsyncBeforeDisposeAsyncAnalyzer.CollectModeDiagnosticId);

    /// <inheritdoc/>
    // Fixes for drivers disposed at the end of the same scope insert at the same position, where the batch fixer
    // would keep one edit and drop the rest; the fixes are applied one after another instead.
    public sealed override FixAllProvider GetFixAllProvider() => SequentialDocumentFixAllProvider.Create(this, new BiDiDriver012_StopAsyncBeforeDisposeAsyncAnalyzer(), SequentialFixOrder.DocumentOrder);

    /// <inheritdoc/>
    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        SyntaxNode root = (await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false))!;

        Diagnostic diagnostic = context.Diagnostics.First();
        Microsoft.CodeAnalysis.Text.TextSpan diagnosticSpan = diagnostic.Location.SourceSpan;

        if (diagnostic.Properties.TryGetValue(BiDiDriver012_StopAsyncBeforeDisposeAsyncAnalyzer.FormPropertyName, out string? form)
            && form == BiDiDriver012_StopAsyncBeforeDisposeAsyncAnalyzer.AwaitUsingFormValue)
        {
            // The diagnostic is on the declarator of an `await using` declaration, or on the receiver
            // expression of an `await using (driver)` statement. Both sit inside an `await using`, so
            // the inserted `await` is always legal.
            // A declaration still being typed has no name yet, and its empty span finds whatever follows it.
            if (diagnosticSpan.IsEmpty)
            {
                return;
            }

            SyntaxNode reportedNode = root.FindNode(diagnosticSpan);
            ExpressionSyntax receiver = reportedNode is VariableDeclaratorSyntax declarator
                ? SyntaxFactory.IdentifierName(declarator.Identifier.WithoutTrivia())
                : (ExpressionSyntax)reportedNode;

            SemanticModel scopeSemanticModel = (await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false))!;
            if (!CanInsertStopAsyncIntoScope(scopeSemanticModel, reportedNode, receiver))
            {
                return;
            }

            Document scopeFixedDocument = await InsertStopAsyncBeforeImplicitDisposeAsync(context.Document, reportedNode, receiver, context.CancellationToken).ConfigureAwait(false);
            if (await CodeFixHelpers.IntroducesCompileErrorsAsync(scopeSemanticModel, scopeFixedDocument, context.CancellationToken).ConfigureAwait(false))
            {
                return;
            }

            context.RegisterCodeFix(
                CodeAction.Create(
                    title: "Insert StopAsync before the end of the await using scope",
                    createChangedDocument: _ => Task.FromResult(scopeFixedDocument),
                    equivalenceKey: "InsertStopAsyncBeforeImplicitDisposeAsync"),
                diagnostic);
            return;
        }

        InvocationExpressionSyntax invocation = root.FindToken(diagnosticSpan.Start)
            .Parent!.AncestorsAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .First();

        // The inserted statement awaits StopAsync, so it is offered only where `await` is legal. The
        // analyzer also reports a blocking DisposeAsync().AsTask().GetAwaiter().GetResult() inside a
        // synchronous Dispose(), where an inserted await would not compile (CS4033).
        if (!CodeFixHelpers.IsInAsyncContext(invocation))
        {
            return;
        }

        // An expression-bodied member, local function or lambda has no statement to insert before; the nearest
        // enclosing statement, if there is one, belongs to the code that declares the function.
        // A statement that declares the driver itself has nothing before it that could name the driver.
        if (GetDisposeStatement(invocation) is not { } disposeStatement
            || CodeFixHelpers.FollowsConditionalDirective(disposeStatement.GetFirstToken()))
        {
            return;
        }

        // The analyzer reports only a receiver that is a simple identifier or a `this.` member, so
        // the receiver expression is reused as written: `this.driver` stays `this.driver`. A driver disposed
        // through ?. may be null, so it is stopped only when it is not.
        ConditionalAccessExpressionSyntax? conditionalAccess = invocation.Expression is MemberBindingExpressionSyntax
            ? invocation.FirstAncestorOrSelf<ConditionalAccessExpressionSyntax>()
            : null;
        ExpressionSyntax disposedReceiver = conditionalAccess?.Expression ?? ((MemberAccessExpressionSyntax)invocation.Expression).Expression;
        if (CodeFixHelpers.DeclaresRootOf(disposeStatement, disposedReceiver))
        {
            return;
        }

        StatementSyntax stopAsyncStatement = CreateStopAsyncStatement(disposedReceiver);
        if (conditionalAccess is not null)
        {
            stopAsyncStatement = SyntaxFactory.IfStatement(
                SyntaxFactory.BinaryExpression(SyntaxKind.NotEqualsExpression, disposedReceiver.WithoutTrivia(), SyntaxFactory.LiteralExpression(SyntaxKind.NullLiteralExpression)),
                SyntaxFactory.Block(stopAsyncStatement));
        }

        SemanticModel semanticModel = (await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false))!;
        Document fixedDocument = await InsertStopAsyncBeforeDisposeAsync(context.Document, disposeStatement, stopAsyncStatement, context.CancellationToken).ConfigureAwait(false);
        if (await CodeFixHelpers.IntroducesCompileErrorsAsync(semanticModel, fixedDocument, context.CancellationToken).ConfigureAwait(false))
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Insert StopAsync before DisposeAsync",
                createChangedDocument: _ => Task.FromResult(fixedDocument),
                equivalenceKey: "InsertStopAsyncBeforeDisposeAsync"),
            diagnostic);
    }

    /// <summary>
    /// Gets the statement that holds a DisposeAsync call, in the function that makes the call.
    /// </summary>
    /// <param name="disposeAsyncInvocation">The DisposeAsync invocation.</param>
    /// <returns>The statement, or <see langword="null"/> when the call is the expression body of its function.</returns>
    private static StatementSyntax? GetDisposeStatement(InvocationExpressionSyntax disposeAsyncInvocation)
    {
        return disposeAsyncInvocation.Ancestors()
            .FirstOrDefault(ancestor => ancestor is StatementSyntax or ArrowExpressionClauseSyntax or AnonymousFunctionExpressionSyntax) as StatementSyntax;
    }

    private static async Task<Document> InsertStopAsyncBeforeDisposeAsync(
        Document document,
        StatementSyntax disposeStatement,
        StatementSyntax stopAsyncStatement,
        CancellationToken cancellationToken)
    {
        SyntaxNode root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;

        // A DisposeAsync in a top-level statement has a global statement, not a block, as the
        // statement's parent; the new statement must be wrapped the same way to sit beside it.
        SyntaxNode newRoot = disposeStatement.Parent is GlobalStatementSyntax globalStatement
            ? root.InsertNodesBefore(globalStatement, new[] { CreateGlobalStatement(root, stopAsyncStatement) })
            : CodeFixHelpers.InsertStatementBefore(root, disposeStatement, stopAsyncStatement);
        return document.WithSyntaxRoot(newRoot);
    }

    private static async Task<Document> InsertStopAsyncBeforeImplicitDisposeAsync(
        Document document,
        SyntaxNode reportedNode,
        ExpressionSyntax receiver,
        CancellationToken cancellationToken)
    {
        SyntaxNode root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
        StatementSyntax stopAsyncStatement = CreateStopAsyncStatement(receiver);

        // An `await using (...) statement` form, spelled with either a declaration or an expression:
        // the disposal happens when the embedded statement finishes, so StopAsync goes at the end of
        // that statement (wrapping it in a block if needed).
        StatementSyntax disposingStatement = GetDisposingStatement(reportedNode);
        if (disposingStatement is UsingStatementSyntax usingStatement)
        {
            // The disposal happens when the embedded statement finishes, so StopAsync goes at its end
            // (wrapping it in a block if needed) — but before a closing return or throw, which would
            // otherwise leave the inserted statement unreachable and never run it.
            StatementSyntax newBody;
            if (usingStatement.Statement is BlockSyntax body)
            {
                int exitIndex = body.Statements.Count - 1;
                SyntaxList<StatementSyntax> newStatements = exitIndex >= 0 && ExitsScope(body.Statements[exitIndex])
                    ? body.Statements.Insert(exitIndex, stopAsyncStatement)
                    : body.Statements.Add(stopAsyncStatement);
                newBody = body.WithStatements(newStatements);
            }
            else
            {
                newBody = ExitsScope(usingStatement.Statement)
                    ? SyntaxFactory.Block(stopAsyncStatement, usingStatement.Statement)
                    : SyntaxFactory.Block(usingStatement.Statement, stopAsyncStatement);
            }

            return document.WithSyntaxRoot(root.ReplaceNode(usingStatement.Statement, newBody));
        }

        // An `await using var driver = ...;` declaration: the disposal happens at the end of the
        // enclosing block, or of the top-level program. Append StopAsync as its last statement, or
        // just before a final return/throw so that the inserted statement is reachable.
        LocalDeclarationStatementSyntax declaration = (LocalDeclarationStatementSyntax)disposingStatement;
        if (declaration.Parent is BlockSyntax enclosingBlock)
        {
            StatementSyntax lastStatement = enclosingBlock.Statements.Last();
            SyntaxNode newBlockRoot = ExitsScope(lastStatement)
                ? root.InsertNodesBefore(lastStatement, new[] { stopAsyncStatement })
                : root.ReplaceNode(enclosingBlock, enclosingBlock.WithStatements(enclosingBlock.Statements.Add(stopAsyncStatement)));
            return document.WithSyntaxRoot(newBlockRoot);
        }

        // The analyzer reports a declaration only when its parent is a block or a global statement.
        // Appending after the last global statement, which may end the file without a line break,
        // gives that statement the line break and the new one whatever the old one had.
        CompilationUnitSyntax compilationUnit = (CompilationUnitSyntax)declaration.Parent!.Parent!;
        GlobalStatementSyntax lastGlobalStatement = compilationUnit.Members.OfType<GlobalStatementSyntax>().Last();
        GlobalStatementSyntax newGlobalStatement = CreateGlobalStatement(root, stopAsyncStatement);
        SyntaxNode newRoot = ExitsScope(lastGlobalStatement.Statement)
            ? root.InsertNodesBefore(lastGlobalStatement, new[] { newGlobalStatement })
            : root.ReplaceNode(
                lastGlobalStatement,
                new[]
                {
                    lastGlobalStatement.WithTrailingTrivia(CodeFixHelpers.GetEndOfLine(root)),
                    newGlobalStatement.WithTrailingTrivia(lastGlobalStatement.GetTrailingTrivia()),
                });
        return document.WithSyntaxRoot(newRoot);
    }

    private static GlobalStatementSyntax CreateGlobalStatement(SyntaxNode root, StatementSyntax statement)
    {
        // Global statements are members of the compilation unit, and the formatter separates members
        // that carry elastic trivia with a blank line; stripping the factory's elastic markers and
        // using an explicit line ending keeps the inserted statement on the line after its neighbour.
        return SyntaxFactory.GlobalStatement(statement.WithoutLeadingTrivia().WithTrailingTrivia(CodeFixHelpers.GetEndOfLine(root)));
    }

    private static bool ExitsScope(StatementSyntax statement)
    {
        return statement is ReturnStatementSyntax or ThrowStatementSyntax;
    }

    /// <summary>
    /// Determines whether StopAsync can be inserted into an <c>await using</c> scope without changing
    /// what the code does.
    /// </summary>
    /// <param name="reportedNode">The declarator or receiver expression the diagnostic is on.</param>
    /// <param name="receiver">The expression naming the driver.</param>
    /// <returns><see langword="true"/> if a fix can be offered; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// StopAsync has to go before the return or throw that ends the scope, because after one it would
    /// never run. The expression of that statement is evaluated while the driver is still running, so
    /// moving the stop in front of it changes what the expression sees: <c>return driver.IsStarted;</c>
    /// would answer <see langword="false"/> instead of <see langword="true"/>, and
    /// <c>return await driver.Session.StatusAsync();</c> would fail outright. There is no position that
    /// both runs and preserves the result, so no fix is offered and the diagnostic is left for the
    /// author to resolve. The driver may also be reached without being named, through a module or a
    /// wrapper held in another variable (<c>return await page.GetTitleAsync();</c>), so an expression
    /// that calls or awaits anything, or runs a property, an indexer or a constructor of the project, is treated the
    /// same way.
    /// </remarks>
    private static bool CanInsertStopAsyncIntoScope(SemanticModel semanticModel, SyntaxNode reportedNode, ExpressionSyntax receiver)
    {
        StatementSyntax? exitingStatement = FindClosingScopeExit(reportedNode);

        // With no closing return or throw the fix appends StopAsync as the scope's last statement,
        // which only runs if control can reach the end of the scope. Where every path has already
        // returned or thrown -- an if/else that returns from both arms, say -- the appended statement
        // is unreachable (CS0162) and never runs, while the analyzer's textual ContainsStopAsync check
        // would see it and stop reporting. That trades a diagnostic for nothing, so offer no fix.
        if (exitingStatement is null && !ScopeEndPointIsReachable(semanticModel, reportedNode))
        {
            return false;
        }

        // The stop goes in front of the exit, or in front of whatever follows the scope's last statement.
        SyntaxToken followingToken = exitingStatement?.GetFirstToken()
            ?? FindLastScopeStatement(reportedNode)?.GetLastToken().GetNextToken(includeZeroWidth: true)
            ?? default;
        if (CodeFixHelpers.FollowsConditionalDirective(followingToken))
        {
            return false;
        }

        ExpressionSyntax? exitExpression = exitingStatement switch
        {
            ReturnStatementSyntax returnStatement => returnStatement.Expression,
            ThrowStatementSyntax throwStatement => throwStatement.Expression,
            _ => null,
        };

        // The driver is compared by name, since the scope and the exit may spell it differently: (driver), this.driver.
        string driverName = receiver.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Last().Identifier.ValueText;
        return exitExpression is null
            || !exitExpression.DescendantNodesAndSelf().Any(node => node is InvocationExpressionSyntax or AwaitExpressionSyntax
                || (node is IdentifierNameSyntax identifier && identifier.Identifier.ValueText == driverName)
                || RunsCodeOfTheProject(semanticModel, node));
    }

    // A property, an indexer or a constructor the project declares may use the driver: return page.Title;
    private static bool RunsCodeOfTheProject(SemanticModel semanticModel, SyntaxNode node)
    {
        return node is IdentifierNameSyntax or ElementAccessExpressionSyntax or BaseObjectCreationExpressionSyntax
            && semanticModel.GetSymbolInfo(node).Symbol is { DeclaringSyntaxReferences.IsEmpty: false } symbol
            && (symbol is IMethodSymbol
                || (symbol is IPropertySymbol property && !property.ContainingType.GetMembers().OfType<IFieldSymbol>().Any(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property))));
    }

    /// <summary>
    /// Determines whether control can reach the end of the scope the fix would append to.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="reportedNode">The declarator or receiver expression the diagnostic is on.</param>
    /// <returns><see langword="true"/> if the end of the scope is reachable; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The scope's last statement is analyzed rather than the scope itself, because the top-level
    /// program's statements are members of the compilation unit rather than of a block, and a single
    /// statement answers the same question: if control cannot flow past it, nothing appended after it
    /// runs.
    /// </remarks>
    private static bool ScopeEndPointIsReachable(SemanticModel semanticModel, SyntaxNode reportedNode)
    {
        StatementSyntax? lastStatement = FindLastScopeStatement(reportedNode);
        if (lastStatement is null)
        {
            return true;
        }

        // AnalyzeControlFlow returns null only for a node outside the model's own tree; this statement
        // came from the document the model was taken from, so the null-forgiving operator is appropriate.
        ControlFlowAnalysis analysis = semanticModel.AnalyzeControlFlow(lastStatement)!;
        return analysis.EndPointIsReachable;
    }

    /// <summary>
    /// Finds the return or throw that ends the scope the fix would insert into, if the scope ends with
    /// one.
    /// </summary>
    /// <param name="reportedNode">The declarator or receiver expression the diagnostic is on.</param>
    /// <returns>The closing statement, or <see langword="null"/> if the scope does not end with one.</returns>
    private static StatementSyntax? FindClosingScopeExit(SyntaxNode reportedNode)
    {
        StatementSyntax? lastStatement = FindLastScopeStatement(reportedNode);
        return lastStatement is not null && ExitsScope(lastStatement) ? lastStatement : null;
    }

    /// <summary>
    /// Finds the last statement of the scope the fix would insert into.
    /// </summary>
    /// <param name="reportedNode">The declarator or receiver expression the diagnostic is on.</param>
    /// <returns>The last statement, or <see langword="null"/> if the scope has none.</returns>
    private static StatementSyntax? FindLastScopeStatement(SyntaxNode reportedNode)
    {
        StatementSyntax disposingStatement = GetDisposingStatement(reportedNode);
        StatementSyntax? lastStatement;
        if (disposingStatement is UsingStatementSyntax usingStatement)
        {
            lastStatement = usingStatement.Statement is BlockSyntax body
                ? body.Statements.LastOrDefault()
                : usingStatement.Statement;
        }
        else
        {
            // An `await using var driver = ...;` declaration: the scope is the enclosing block, or the
            // top-level program's global statements.
            LocalDeclarationStatementSyntax declaration = (LocalDeclarationStatementSyntax)disposingStatement;
            lastStatement = declaration.Parent is BlockSyntax enclosingBlock
                ? enclosingBlock.Statements.Last()
                : ((CompilationUnitSyntax)declaration.Parent!.Parent!).Members.OfType<GlobalStatementSyntax>().Last().Statement;
        }

        return lastStatement;
    }

    /// <summary>
    /// Gets the <c>await using</c> declaration or statement a driver is reported in.
    /// </summary>
    /// <param name="reportedNode">The declarator or receiver expression the diagnostic is on.</param>
    /// <returns>The nearest enclosing statement: both forms are statements, and the reported node is in the header.</returns>
    private static StatementSyntax GetDisposingStatement(SyntaxNode reportedNode)
    {
        return reportedNode.Ancestors().OfType<StatementSyntax>().First();
    }

    private static StatementSyntax CreateStopAsyncStatement(ExpressionSyntax receiver)
    {
        InvocationExpressionSyntax stopAsyncInvocation = SyntaxFactory.InvocationExpression(
            SyntaxFactory.MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                receiver.WithoutTrivia(),
                SyntaxFactory.IdentifierName("StopAsync")));

        ExpressionStatementSyntax statement = SyntaxFactory.ExpressionStatement(
            SyntaxFactory.AwaitExpression(stopAsyncInvocation));

        return statement.WithTrailingTrivia(SyntaxFactory.ElasticLineFeed);
    }
}
