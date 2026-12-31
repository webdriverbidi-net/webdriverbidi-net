// <copyright file="BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System.Collections.Generic;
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
/// Code fix provider for BIDI009 that moves command execution after StartAsync.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider))]
[Shared]
public class BiDiDriver009_CommandExecutionBeforeStartCodeFixProvider : CodeFixProvider
{
    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(BiDiDriver009_CommandExecutionBeforeStartAnalyzer.DiagnosticId);

    /// <inheritdoc/>
    // Every diagnostic in a member moves its call to the same place, so the batch fixer would keep
    // one edit and drop the rest; the fixes are applied one after another instead.
    public sealed override FixAllProvider GetFixAllProvider() => SequentialDocumentFixAllProvider.Create(this, new BiDiDriver009_CommandExecutionBeforeStartAnalyzer(), SequentialFixOrder.ReverseDocumentOrder);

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

        // The fix relocates the command after an existing StartAsync call on the same driver
        // in the same block-bodied method. The analyzer also fires in constructors and
        // top-level programs, where there is no such method; no fix is possible there, so none
        // is offered.
        MethodDeclarationSyntax? method = invocation.FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (method?.Body is null)
        {
            return;
        }

        SemanticModel semanticModel = (await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false))!;

        // The analyzer fires on far more shapes than the fix can rewrite safely. Unless a StartAsync
        // call exists that the command can be moved after without changing whether or how often it
        // runs, and without stranding a local it declares, no fix is offered.
        if (FindMoveTargetStatement(semanticModel, method, invocation) is null)
        {
            return;
        }

        Document fixedDocument = await MoveCommandAfterStartAsync(context.Document, invocation, context.CancellationToken).ConfigureAwait(false);
        if (await CodeFixHelpers.IntroducesCompileErrorsAsync(semanticModel, fixedDocument, context.CancellationToken).ConfigureAwait(false))
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Move command execution after StartAsync",
                createChangedDocument: _ => Task.FromResult(fixedDocument),
                equivalenceKey: "MoveCommandAfterStartAsync"),
            diagnostic);
    }

    private static async Task<Document> MoveCommandAfterStartAsync(
        Document document,
        InvocationExpressionSyntax invocation,
        CancellationToken cancellationToken)
    {
        SyntaxNode root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
        SemanticModel semanticModel = (await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;
        StatementSyntax commandStatement = invocation.FirstAncestorOrSelf<StatementSyntax>()!;
        MethodDeclarationSyntax method = invocation.FirstAncestorOrSelf<MethodDeclarationSyntax>()!;

        // Registration has already established that a StartAsync statement exists that the command can be
        // moved after safely, so the search cannot come back empty here.
        StatementSyntax startAsyncStatement = FindMoveTargetStatement(semanticModel, method, invocation)!;
        List<StatementSyntax> commandStatements = await GetCommandStatementsToMoveAsync(document, root, semanticModel, method, commandStatement, startAsyncStatement, cancellationToken).ConfigureAwait(false);

        // Track every statement involved through the removal so the insertion point survives it.
        MethodDeclarationSyntax trackedMethod = method.TrackNodes(commandStatements.Append(startAsyncStatement));
        List<StatementSyntax> trackedCommandStatements = commandStatements.Select(statement => trackedMethod.GetCurrentNode(statement)!).ToList();
        MethodDeclarationSyntax methodWithoutCommands = trackedMethod.RemoveNodes(trackedCommandStatements, SyntaxRemoveOptions.KeepNoTrivia)!;
        StatementSyntax updatedStartAsyncStatement = methodWithoutCommands.GetCurrentNode(startAsyncStatement)!;

        // Insert the commands into StartAsync's own enclosing block so that, when StartAsync is nested
        // (for example inside a try block), they land immediately after it rather than after the whole
        // nested statement.
        BlockSyntax block = (BlockSyntax)updatedStartAsyncStatement.Parent!;
        int startAsyncIndex = block.Statements.IndexOf(updatedStartAsyncStatement);

        // Each moved command keeps its own comments. Its leading trivia is re-indented to match the
        // StartAsync statement it now follows, which matters when StartAsync is nested more deeply than
        // the command's original position (for example inside a try block); copying StartAsync's
        // leading trivia instead would duplicate any comment above StartAsync. A comment on the same
        // line as the command moves with it as well.
        string indentation = CodeFixHelpers.GetIndentation(updatedStartAsyncStatement);
        List<StatementSyntax> commandStatementCopies = trackedCommandStatements
            .Select(statement => statement
                .WithLeadingTrivia(statement.GetLeadingTrivia().Select(trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia) ? SyntaxFactory.Whitespace(indentation) : trivia))
                .WithTrailingTrivia(CodeFixHelpers.GetTrailingTriviaForMove(statement)))
            .ToList();
        MethodDeclarationSyntax newMethod;

        if (startAsyncIndex < block.Statements.Count - 1)
        {
            // Insert the commands after StartAsync (before the next statement)
            StatementSyntax nextStatement = block.Statements[startAsyncIndex + 1];
            newMethod = methodWithoutCommands.InsertNodesBefore(nextStatement, commandStatementCopies);
        }
        else
        {
            // StartAsync is the last statement; add the commands at the end
            BlockSyntax newBlock = block.AddStatements(commandStatementCopies.ToArray());
            newMethod = methodWithoutCommands.ReplaceNode(block, newBlock);
        }

        SyntaxNode newRoot = root.ReplaceNode(method, newMethod);
        return document.WithSyntaxRoot(newRoot);
    }

    /// <summary>
    /// Gets the statements to move after StartAsync: the command's own, followed by those of every later command
    /// on its block, before StartAsync, that the analyzer reports and that would be moved after the same StartAsync.
    /// </summary>
    /// <param name="document">The document being fixed.</param>
    /// <param name="root">The document's syntax root.</param>
    /// <param name="semanticModel">The semantic model.</param>
    /// <param name="method">The block-bodied method containing the command.</param>
    /// <param name="commandStatement">The statement of the command the fix was offered for.</param>
    /// <param name="startAsyncStatement">The StartAsync statement the command is moved after.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The statements to move, in the order they are written.</returns>
    /// <remarks>
    /// Moving one command past later commands that stay ahead of StartAsync would run it after them. Each moved
    /// command lands directly after StartAsync, so those later commands, moved afterwards, would land ahead of it
    /// as well. Moving the later commands with it keeps every one of them in the order it was written. Only the
    /// commands the analyzer reports are taken; any other statement between them stays ahead of StartAsync.
    /// </remarks>
    private static async Task<List<StatementSyntax>> GetCommandStatementsToMoveAsync(
        Document document,
        SyntaxNode root,
        SemanticModel semanticModel,
        MethodDeclarationSyntax method,
        StatementSyntax commandStatement,
        StatementSyntax startAsyncStatement,
        CancellationToken cancellationToken)
    {
        List<StatementSyntax> commandStatements = new() { commandStatement };
        ImmutableArray<Diagnostic> diagnostics = await CodeFixHelpers.GetAnalyzerDiagnosticsAsync(document, new BiDiDriver009_CommandExecutionBeforeStartAnalyzer(), cancellationToken).ConfigureAwait(false);
        foreach (Diagnostic diagnostic in diagnostics.OrderBy(diagnostic => diagnostic.Location.SourceSpan.Start))
        {
            InvocationExpressionSyntax laterCommand = root.FindToken(diagnostic.Location.SourceSpan.Start)
                .Parent!.AncestorsAndSelf()
                .OfType<InvocationExpressionSyntax>()
                .First();
            StatementSyntax laterStatement = laterCommand.FirstAncestorOrSelf<StatementSyntax>()!;
            if (laterStatement.Parent == commandStatement.Parent
                && laterStatement.SpanStart > commandStatement.SpanStart
                && laterStatement.SpanStart < startAsyncStatement.SpanStart
                && !commandStatements.Contains(laterStatement)
                && FindMoveTargetStatement(semanticModel, method, laterCommand) == startAsyncStatement)
            {
                commandStatements.Add(laterStatement);
            }
        }

        return commandStatements;
    }

    /// <summary>
    /// Finds the statement holding the StartAsync call that the command should be moved after, or
    /// <see langword="null"/> when there is no such statement or the move would not be safe.
    /// </summary>
    /// <param name="semanticModel">The semantic model.</param>
    /// <param name="method">The block-bodied method containing the command.</param>
    /// <param name="invocation">The invocation the diagnostic was reported on.</param>
    /// <returns>The StartAsync statement to move the command after, or <see langword="null"/>.</returns>
    private static StatementSyntax? FindMoveTargetStatement(SemanticModel semanticModel, MethodDeclarationSyntax method, InvocationExpressionSyntax invocation)
    {
        StatementSyntax commandStatement = invocation.FirstAncestorOrSelf<StatementSyntax>()!;
        string? driverVariableName = CodeFixHelpers.GetRootIdentifierName(invocation.Expression);
        // Only a later StartAsync can be moved after; one before the command means the command follows a StopAsync,
        // and moving it up would reorder it ahead of the session's other work.
        StatementSyntax? startAsyncStatement = method.Body!.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(inv => inv.SpanStart > invocation.SpanStart && CodeFixHelpers.IsStartAsyncOn(inv, driverVariableName))
            .Select(inv => inv.FirstAncestorOrSelf<StatementSyntax>()!)
            .FirstOrDefault();

        // The driver may never be started after the command, which is the very thing the diagnostic reports.
        // There is then nothing to move the command after. Nor is there when the start is written inside the command's own
        // statement, as a later argument of the same Task.WhenAll or in the body of a using statement say, in the header
        // of a statement whose body would run ahead of the moved command, or in a declaration that is awaited later.
        if (startAsyncStatement is not ExpressionStatementSyntax || commandStatement.Contains(startAsyncStatement))
        {
            return null;
        }

        // The command becomes a statement of the block that holds StartAsync, so that block has to
        // exist. An unbraced embedded statement, as in "if (start) await driver.StartAsync(url);",
        // has a statement rather than a block for its parent.
        if (startAsyncStatement.Parent is not BlockSyntax destinationBlock)
        {
            return null;
        }

        if (!IsUnconditionalDescendantOf(destinationBlock, commandStatement.Parent))
        {
            return null;
        }

        // A statement moved across a preprocessor directive would change which configuration compiles it.
        if (commandStatement.Parent!.ContainsDirectives || destinationBlock.ContainsDirectives)
        {
            return null;
        }

        return DeclaredLocalsRemainUsable(method, commandStatement, startAsyncStatement, destinationBlock)
            && !SharesVariableWrittenBeforeStart(semanticModel, commandStatement, startAsyncStatement, driverVariableName)
            && !new StatementMoveGuard(semanticModel, method, driverVariableName).ChangesProgram([commandStatement], GetPassedOverStatements(commandStatement, startAsyncStatement))
            ? startAsyncStatement
            : null;
    }

    /// <summary>
    /// Gets a value indicating whether a destination block is reached from the block holding the
    /// command exactly once, and without any condition.
    /// </summary>
    /// <param name="destinationBlock">The block the command would be moved into.</param>
    /// <param name="commandBlock">The block that currently holds the command.</param>
    /// <returns><see langword="true"/> if the move is a pure reordering; otherwise, <see langword="false"/>.</returns>
    private static bool IsUnconditionalDescendantOf(BlockSyntax destinationBlock, SyntaxNode? commandBlock)
    {
        // Reordering within one block always preserves execution; so does moving into a nested block
        // that is entered unconditionally and exactly once, such as the body of a try or a using.
        // Descending through an if, a loop, a switch section, or a catch or finally clause would
        // change whether or how often the command runs. Moving the command outward, or sideways into a
        // lambda or a local function, is no safer, and it is rejected here as well: the walk stops
        // when it leaves the ancestors of the command's own block without having found it, and
        // running off the top of the tree ends it too, since null matches none of the shapes below.
        SyntaxNode? current = destinationBlock;
        while (!ReferenceEquals(current, commandBlock))
        {
            if (current is not (BlockSyntax or TryStatementSyntax or UsingStatementSyntax))
            {
                return false;
            }

            current = current.Parent;
        }

        return true;
    }

    /// <summary>
    /// Gets the statements the command would be moved past.
    /// </summary>
    /// <param name="commandStatement">The statement that would be moved.</param>
    /// <param name="startAsyncStatement">The statement the command would be moved after, in the command's block or one nested in it.</param>
    /// <returns>The statements, and what stands before them in the headers of the statements that hold the start.</returns>
    private static List<SyntaxNode> GetPassedOverStatements(StatementSyntax commandStatement, StatementSyntax startAsyncStatement)
    {
        List<SyntaxNode> passedOver = new() { startAsyncStatement };
        SyntaxNode current = startAsyncStatement;
        while (current.Parent != commandStatement.Parent)
        {
            passedOver.AddRange(current.Parent!.ChildNodes().TakeWhile(sibling => sibling != current));
            current = current.Parent;
        }

        passedOver.AddRange(current.Parent!.ChildNodes().Where(sibling => sibling.SpanStart > commandStatement.SpanStart && sibling.SpanStart < current.SpanStart));
        return passedOver;
    }

    /// <summary>
    /// Gets a value indicating whether the command statement and the code it would move past share a variable that
    /// either of them writes, or an object the code may change: <c>status = await driver.Session.StatusAsync(); Use(status);</c> ahead of the start would
    /// read it unassigned, and <c>await driver.Session.StatusAsync(parameters); parameters = other;</c> would send
    /// something else, as it would after <c>parameters.Url = other;</c>.
    /// </summary>
    /// <param name="semanticModel">The semantic model.</param>
    /// <param name="commandStatement">The statement that would be moved.</param>
    /// <param name="startAsyncStatement">The statement the command would be moved after.</param>
    /// <param name="driverVariableName">The name of the driver variable.</param>
    /// <returns><see langword="true"/> if moving the statement changes what a read finds; otherwise, <see langword="false"/>.</returns>
    private static bool SharesVariableWrittenBeforeStart(SemanticModel semanticModel, StatementSyntax commandStatement, StatementSyntax startAsyncStatement, string? driverVariableName)
    {
        // The command is a statement of the block that holds the start, or of one around that block.
        SyntaxNode commandBlock = commandStatement.Parent!;
        HashSet<string> writtenNames = new(CodeFixHelpers.GetWrittenNames(commandStatement).Select(name => name.ValueText));
        HashSet<string> referencedNames = new(CodeFixHelpers.GetReferencedNames(commandStatement).Select(name => name.ValueText));
        return CodeFixHelpers.GetReferencedNames(commandBlock).Any(name => IsPassedOver(name) && writtenNames.Contains(name.ValueText))
            || CodeFixHelpers.GetWrittenNames(commandBlock).Any(name => IsPassedOver(name) && referencedNames.Contains(name.ValueText))
            || commandBlock.DescendantNodes().OfType<IdentifierNameSyntax>().Any(name => IsPassedOver(name.Identifier)
                && referencedNames.Contains(name.Identifier.ValueText)
                && CodeFixHelpers.MayChangeObject(semanticModel, name, driverVariableName));

        bool IsPassedOver(SyntaxToken name)
        {
            return name.SpanStart >= commandStatement.Span.End && name.SpanStart < startAsyncStatement.Span.End;
        }
    }

    /// <summary>
    /// Gets a value indicating whether every local the command statement declares is still usable
    /// after the statement has moved.
    /// </summary>
    /// <param name="method">The block-bodied method containing the command.</param>
    /// <param name="commandStatement">The statement that would be moved.</param>
    /// <param name="startAsyncStatement">The statement the command would be moved after.</param>
    /// <param name="destinationBlock">The block the command would be moved into.</param>
    /// <returns><see langword="true"/> if no use of a declared local is broken; otherwise, <see langword="false"/>.</returns>
    private static bool DeclaredLocalsRemainUsable(
        MethodDeclarationSyntax method,
        StatementSyntax commandStatement,
        StatementSyntax startAsyncStatement,
        BlockSyntax destinationBlock)
    {
        // Moving a statement that declares locals moves the declarations, and with them the scope of
        // the names they introduce. A use that would end up ahead of the new declaration, or outside
        // the block the declaration lands in, no longer compiles, so no fix is offered for it.
        // An out variable, a pattern variable and a deconstruction declare locals as a declaration statement does.
        HashSet<string> declaredNames = new(commandStatement.DescendantNodes()
            .OfType<SingleVariableDesignationSyntax>()
            .Select(designation => designation.Identifier.ValueText));
        if (commandStatement is LocalDeclarationStatementSyntax declaration)
        {
            declaredNames.UnionWith(declaration.Declaration.Variables.Select(declarator => declarator.Identifier.ValueText));
        }

        return method.Body!.DescendantNodes()
            .OfType<IdentifierNameSyntax>()
            .Where(reference => declaredNames.Contains(reference.Identifier.ValueText) && !commandStatement.Span.Contains(reference.Span))
            .All(reference => reference.SpanStart >= startAsyncStatement.Span.End && destinationBlock.Span.Contains(reference.Span));
    }
}
