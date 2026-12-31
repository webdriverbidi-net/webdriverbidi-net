// <copyright file="BiDiDriver006_ObserverDisposalCodeFixProvider.cs" company="WebDriverBiDi.NET Committers">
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
/// Code fix provider for BIDI006 that adds using statement for EventObserver disposal.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BiDiDriver006_ObserverDisposalCodeFixProvider))]
[Shared]
public class BiDiDriver006_ObserverDisposalCodeFixProvider : CodeFixProvider
{
    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(BiDiDriver006_ObserverDisposalAnalyzer.DiagnosticId);

    /// <inheritdoc/>
    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc/>
    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        // The fix converts the declaration into a using declaration, which is C# 8. Unlike the other
        // version-sensitive fixes in this package, there is no equivalent one-line spelling to fall back
        // to: a classic using statement would have to take ownership of the rest of the enclosing block
        // and re-indent it, which is a different and far more invasive edit than the one offered here.
        // A project on an older language version keeps the diagnostic, which still says what is wrong,
        // and is left to dispose the observer in whichever way suits its code.
        if (CodeFixHelpers.GetLanguageVersion(context.Document) < LanguageVersion.CSharp8)
        {
            return;
        }

        SyntaxNode root = (await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false))!;

        Diagnostic diagnostic = context.Diagnostics.First();
        Microsoft.CodeAnalysis.Text.TextSpan diagnosticSpan = diagnostic.Location.SourceSpan;

        LocalDeclarationStatementSyntax declaration = root.FindToken(diagnosticSpan.Start)
            .Parent!.AncestorsAndSelf()
            .OfType<LocalDeclarationStatementSyntax>()
            .First();

        SemanticModel semanticModel = (await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false))!;
        if (!CanBecomeUsingDeclaration(declaration, semanticModel, context.CancellationToken))
        {
            return;
        }

        // The keyword applies to every variable of the declaration, and one that is not reported, because the code returns
        // or stores its handle say, has to stay undisposed.
        SeparatedSyntaxList<VariableDeclaratorSyntax> variables = declaration.Declaration.Variables;
        if (variables.Count > 1)
        {
            ImmutableArray<Diagnostic> reported = await CodeFixHelpers.GetAnalyzerDiagnosticsAsync(context.Document, new BiDiDriver006_ObserverDisposalAnalyzer(), context.CancellationToken).ConfigureAwait(false);
            if (!variables.All(variable => reported.Any(other => other.Location.SourceSpan == variable.Identifier.Span)))
            {
                return;
            }
        }

        // A goto may not jump across a using declaration in its block, in either direction (CS8648, CS8649), which
        // only binding the rewritten document shows.
        Document fixedDocument = AddUsingDeclaration(context.Document, root, declaration);
        if (await CodeFixHelpers.IntroducesCompileErrorsAsync(semanticModel, fixedDocument, context.CancellationToken).ConfigureAwait(false))
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Add 'using' declaration",
                createChangedDocument: _ => Task.FromResult(fixedDocument),
                equivalenceKey: "AddUsingDeclaration"),
            diagnostic);
    }

    /// <summary>
    /// Determines whether the declaration can become a <c>using</c> declaration and still compile.
    /// </summary>
    /// <param name="declaration">The declaration the diagnostic is on.</param>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns><see langword="true"/> if the rewrite compiles; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// A <c>using</c> declaration cannot sit directly in a switch section (CS8647), because the scope
    /// it would be disposed at is not delimited there, and its variable is read-only, so a later
    /// assignment to it does not compile (CS1656). A variable whose declared type is not <see cref="IDisposable"/> cannot
    /// be disposed by a plain using either. None of these shapes can be rewritten by adding the
    /// keyword alone, so no fix is offered; the diagnostic still says what is wrong. Passing the
    /// observer by reference, which would assign to it in the same way, needs no test here: the
    /// analyzer treats every argument as an escape and reports nothing to fix.
    /// </remarks>
    private static bool CanBecomeUsingDeclaration(
        LocalDeclarationStatementSyntax declaration,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        if (declaration.Parent is SwitchSectionSyntax)
        {
            return false;
        }

        // A declarator in a document that compiles always has a symbol.
        List<ISymbol> declaredVariables = [];
        foreach (VariableDeclaratorSyntax variable in declaration.Declaration.Variables)
        {
            declaredVariables.Add(semanticModel.GetDeclaredSymbol(variable, cancellationToken)!);
        }

        // A plain using needs a declared type that is IDisposable: not object (CS1674), and not IAsyncDisposable
        // alone, which would need await using (CS8418).
        INamedTypeSymbol? disposable = semanticModel.Compilation.GetSpecialType(SpecialType.System_IDisposable);
        if (declaredVariables.Cast<ILocalSymbol>().Any(local => !SymbolEqualityComparer.Default.Equals(local.Type, disposable)
            && !local.Type.AllInterfaces.Contains(disposable, SymbolEqualityComparer.Default)))
        {
            return false;
        }

        // The whole file is searched rather than the statements after the declaration, because an
        // assignment inside a nested function can be written above the declaration and still run
        // after it.
        SyntaxNode scope = declaration.SyntaxTree.GetRoot(cancellationToken);
        foreach (AssignmentExpressionSyntax assignment in scope.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            ISymbol? target = semanticModel.GetSymbolInfo(assignment.Left, cancellationToken).Symbol;
            if (declaredVariables.Any(variable => SymbolEqualityComparer.Default.Equals(target, variable)))
            {
                return false;
            }
        }

        return !declaredVariables.Any(variable => IsUsedAfterItsScope(variable, scope, semanticModel, cancellationToken));
    }

    /// <summary>
    /// Determines whether something that outlives a variable's scope may still use the object it holds, which a
    /// <c>using</c> declaration would have disposed by then: a nested function, or an unfinished task or a view of the
    /// object that is returned, stored or handed on.
    /// </summary>
    /// <param name="variable">The variable.</param>
    /// <param name="scope">The code to search.</param>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns><see langword="true"/> if the object may be used after the scope ends; otherwise, <see langword="false"/>.</returns>
    private static bool IsUsedAfterItsScope(ISymbol variable, SyntaxNode scope, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        SyntaxNode? GetFunction(SyntaxNode node) => node.Ancestors().FirstOrDefault(ancestor => ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);

        SyntaxNode? declaringFunction = GetFunction(variable.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken));
        return scope.DescendantNodes()
            .OfType<IdentifierNameSyntax>()
            .Where(name => name.Identifier.ValueText == variable.Name && SymbolEqualityComparer.Default.Equals(semanticModel.GetSymbolInfo(name, cancellationToken).Symbol, variable))
            .Any(name => GetFunction(name) != declaringFunction || Outlives(name));

        bool Outlives(IdentifierNameSyntax name)
        {
            // What the code obtains from the object: observer.WaitForCapturedTasksAsync(1, timeout).ConfigureAwait(false).
            ExpressionSyntax value = name;
            while (value.Parent is MemberAccessExpressionSyntax or InvocationExpressionSyntax or ConditionalAccessExpressionSyntax or ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax)
            {
                value = (ExpressionSyntax)value.Parent;
            }

            // A value of its own does not depend on the object, and neither does what awaiting it gave.
            if (semanticModel.GetTypeInfo(value, cancellationToken).Type is not { SpecialType: SpecialType.None, IsReferenceType: true } type)
            {
                return false;
            }

            StatementSyntax statement = value.FirstAncestorOrSelf<StatementSyntax>()!;
            foreach (SyntaxNode ancestor in value.Ancestors().TakeWhile(ancestor => ancestor != statement))
            {
                switch (ancestor)
                {
                    case AwaitExpressionSyntax:
                        return false;
                    case ArgumentSyntax or CollectionElementSyntax or InitializerExpressionSyntax when type.Name == "Task":
                        return !ancestor.Ancestors().TakeWhile(outer => outer != statement).Any(outer => outer is AwaitExpressionSyntax);
                    case AssignmentExpressionSyntax assignment:
                        return semanticModel.GetSymbolInfo(assignment.Left, cancellationToken).Symbol is IFieldSymbol or IPropertySymbol;
                    case VariableDeclaratorSyntax local:
                        return IsUsedAfterItsScope(semanticModel.GetDeclaredSymbol(local, cancellationToken)!, scope, semanticModel, cancellationToken);
                }
            }

            return statement is ReturnStatementSyntax;
        }
    }

    private static Document AddUsingDeclaration(Document document, SyntaxNode root, LocalDeclarationStatementSyntax declaration)
    {
        // A using declaration (C# 8.0 style: using var observer = ...). The keyword takes over the statement's leading
        // trivia, its indentation and any comment above it, and is followed by a single space.
        SyntaxToken usingKeyword = SyntaxFactory.Token(
            declaration.GetLeadingTrivia(),
            SyntaxKind.UsingKeyword,
            SyntaxFactory.TriviaList(SyntaxFactory.Space));

        LocalDeclarationStatementSyntax usingDeclaration = declaration.WithoutLeadingTrivia().WithUsingKeyword(usingKeyword);
        return document.WithSyntaxRoot(root.ReplaceNode(declaration, usingDeclaration));
    }
}
