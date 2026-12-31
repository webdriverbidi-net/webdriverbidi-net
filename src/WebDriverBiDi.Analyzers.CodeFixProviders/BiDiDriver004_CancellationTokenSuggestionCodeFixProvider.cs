// <copyright file="BiDiDriver004_CancellationTokenSuggestionCodeFixProvider.cs" company="WebDriverBiDi.NET Committers">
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
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// Code fix provider that adds CancellationToken arguments to method calls, for BIDI004 and BIDI013.
/// </summary>
/// <remarks>
/// BIDI013 reports the same shape as BIDI004 — a call to a method with a cancellation-token overload
/// that passes no token — differing only in severity and in which operations it covers. Both are fixed
/// the same way, so one provider serves both rather than the warning-level rule having no fix at all.
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BiDiDriver004_CancellationTokenSuggestionCodeFixProvider))]
[Shared]
public class BiDiDriver004_CancellationTokenSuggestionCodeFixProvider : CodeFixProvider
{
    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(
        BiDiDriver004_CancellationTokenSuggestionAnalyzer.DiagnosticId,
        BiDiDriver013_LongRunningOperationWithoutCancellationTokenAnalyzer.DiagnosticId);

    /// <inheritdoc/>
    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc/>
    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        SyntaxNode root = (await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false))!;

        Diagnostic diagnostic = context.Diagnostics.First();
        TextSpan diagnosticSpan = diagnostic.Location.SourceSpan;

        // The diagnostic covers the reported call exactly; the first call above its first token may be an inner one
        // (driver.GetModule<M>("m").DoAsync(), GetDriver(token).Session.StatusAsync()).
        InvocationExpressionSyntax invocation = root.FindNode(diagnosticSpan, getInnermostNodeForTie: true).FirstAncestorOrSelf<InvocationExpressionSyntax>()!;

        SemanticModel semanticModel = (await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false))!;
        INamedTypeSymbol? tokenType = semanticModel.Compilation.GetTypeByMetadataName("System.Threading.CancellationToken");

        // Write CancellationToken.None only when the type name resolves at the call site; otherwise
        // qualify it. Emitting the short name unconditionally produces code that does not compile in a
        // file without a using for System.Threading — which is the common case, since the diagnostic
        // fires precisely on calls that pass no token and so had no reason to import it.
        ExpressionSyntax noneExpression = SyntaxFactory.MemberAccessExpression(
            SyntaxKind.SimpleMemberAccessExpression,
            IsCancellationTokenNameInScope(semanticModel, tokenType, invocation.SpanStart)
                ? SyntaxFactory.IdentifierName("CancellationToken")
                : SyntaxFactory.ParseExpression("System.Threading.CancellationToken"),
            SyntaxFactory.IdentifierName("None"));

        // Offer to pass an existing token only when there is one in scope to pass. Inserting a bare
        // cancellationToken identifier where no such symbol exists produces code that does not compile,
        // and the name used is the one actually in scope rather than an assumed "cancellationToken".
        string? tokenName = FindCancellationTokenInScope(semanticModel, tokenType, invocation.SpanStart);

        // Each action is offered only when the call it produces compiles. On a user-written Module subclass the token
        // may belong to an overload the existing arguments do not fit, so each overload's token parameter is tried
        // in turn, and a token that lookup finds may still not be nameable at the call, as an instance field is not
        // in a field initializer.
        foreach (string tokenParameterName in FindTokenParameterNames(semanticModel, invocation, context.CancellationToken))
        {
            Document? withNone = await TryAddTokenArgumentAsync(context.Document, root, semanticModel, invocation, noneExpression, tokenParameterName, context.CancellationToken).ConfigureAwait(false);
            if (withNone is null)
            {
                continue;
            }

            context.RegisterCodeFix(
                CodeAction.Create(
                    title: "Add CancellationToken.None parameter",
                    createChangedDocument: _ => Task.FromResult(withNone),
                    equivalenceKey: "AddCancellationTokenNone"),
                diagnostic);

            if (tokenName is not null
                && await TryAddTokenArgumentAsync(context.Document, root, semanticModel, invocation, SyntaxFactory.ParseExpression(EscapeKeyword(tokenName)), tokenParameterName, context.CancellationToken).ConfigureAwait(false) is { } withToken)
            {
                context.RegisterCodeFix(
                    CodeAction.Create(
                        title: $"Add {tokenName} parameter",
                        createChangedDocument: _ => Task.FromResult(withToken),
                        equivalenceKey: "AddCancellationTokenParameter"),
                    diagnostic);
            }

            return;
        }
    }

    /// <summary>
    /// Determines whether the simple name <c>CancellationToken</c> resolves to the token type at the
    /// given position, so that it can be written without qualification.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="tokenType">The <see cref="CancellationToken"/> type symbol, if the compilation has one.</param>
    /// <param name="position">The position of the call being fixed.</param>
    /// <returns><see langword="true"/> if the short name resolves; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// The comparison is against the resolved type symbol, so a user's own type that merely shares the
    /// name does not count as the short name being available. A <see langword="null"/> token type
    /// compares equal to nothing, so an exotic compilation without one degrades to qualifying the name.
    /// </remarks>
    private static bool IsCancellationTokenNameInScope(SemanticModel semanticModel, INamedTypeSymbol? tokenType, int position)
    {
        return semanticModel.LookupNamespacesAndTypes(position, name: "CancellationToken")
            .Any(symbol => SymbolEqualityComparer.Default.Equals(symbol, tokenType));
    }

    /// <summary>
    /// Finds the name of a <see cref="CancellationToken"/>-typed symbol in scope at the given position.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="tokenType">The <see cref="CancellationToken"/> type symbol, if the compilation has one.</param>
    /// <param name="position">The position of the call being fixed.</param>
    /// <returns>The symbol's name, or <see langword="null"/> when no token is in scope.</returns>
    /// <remarks>
    /// A symbol literally named <c>cancellationToken</c> wins when there is one, so the offered fix
    /// matches the convention the surrounding code most likely uses; otherwise the first token-typed
    /// parameter, local, field or property in scope is taken.
    /// </remarks>
    private static string? FindCancellationTokenInScope(SemanticModel semanticModel, INamedTypeSymbol? tokenType, int position)
    {
        string? firstMatch = null;
        foreach (ISymbol symbol in semanticModel.LookupSymbols(position))
        {
            ITypeSymbol? symbolType = symbol switch
            {
                IParameterSymbol parameter => parameter.Type,
                ILocalSymbol local => local.Type,
                IFieldSymbol field => field.Type,
                IPropertySymbol property => property.Type,
                _ => null,
            };

            if (!SymbolEqualityComparer.Default.Equals(symbolType, tokenType) || !IsUsableAt(semanticModel, symbol, position))
            {
                continue;
            }

            if (symbol.Name == "cancellationToken")
            {
                return symbol.Name;
            }

            firstMatch ??= symbol.Name;
        }

        return firstMatch;
    }

    /// <summary>
    /// Determines whether a symbol that lookup returns at a position can be named there.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="symbol">The symbol.</param>
    /// <param name="position">The position.</param>
    /// <returns><see langword="true"/> if naming the symbol at the position compiles; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// Lookup returns a local of the enclosing block even before its declaration (CS0841), an instance member
    /// even in a static context (CS0120), and a local or parameter of the code around a static lambda or local function
    /// (CS8820, CS8421).
    /// </remarks>
    private static bool IsUsableAt(SemanticModel semanticModel, ISymbol symbol, int position)
    {
        if (symbol is ILocalSymbol or IParameterSymbol)
        {
            return !IsCapturedAcrossStaticFunction(semanticModel, symbol, position)
                && (symbol is IParameterSymbol || symbol.Locations[0].SourceSpan.Start < position);
        }

        return symbol.IsStatic || !IsInStaticContext(semanticModel, position);
    }

    private static bool IsCapturedAcrossStaticFunction(SemanticModel semanticModel, ISymbol symbol, int position)
    {
        for (ISymbol current = semanticModel.GetEnclosingSymbol(position)!;
            current is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction } function;
            current = function.ContainingSymbol)
        {
            if (SymbolEqualityComparer.Default.Equals(symbol.ContainingSymbol, function))
            {
                return false;
            }

            if (function.IsStatic)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInStaticContext(SemanticModel semanticModel, int position)
    {
        // A lambda or local function not itself declared static can reach whatever the member enclosing it can.
        // Every position in a call being fixed lies within some member, so there is always an enclosing symbol.
        ISymbol enclosingSymbol = semanticModel.GetEnclosingSymbol(position)!;
        while (enclosingSymbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction or MethodKind.LocalFunction, IsStatic: false })
        {
            enclosingSymbol = enclosingSymbol.ContainingSymbol;
        }

        return enclosingSymbol.IsStatic;
    }

    /// <summary>
    /// Finds the names the inserted argument may have to carry: the cancellation-token parameter of the method the
    /// call binds to, or failing that of each of its overloads.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="invocation">The call being fixed.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>The parameter names, in the order to try them.</returns>
    /// <remarks>
    /// Both analyzers that this fix serves report calls on a <c>Module</c> subclass as well as on the
    /// driver, and a user-written module declares its own methods, whose token parameter can be called
    /// anything. Naming the argument <c>cancellationToken</c> regardless produces CS1739 on such a
    /// method.
    /// </remarks>
    private static IEnumerable<string> FindTokenParameterNames(
        SemanticModel semanticModel,
        InvocationExpressionSyntax invocation,
        CancellationToken cancellationToken)
    {
        // The analyzer resolved this call, so the method symbol is there to be found.
        IMethodSymbol method = (IMethodSymbol)semanticModel.GetSymbolInfo(invocation, cancellationToken).Symbol!;
        if (FindTokenParameter(method) is { } ownParameter)
        {
            return [ownParameter.Name];
        }

        return method.ContainingType.GetMembers(method.Name)
            .OfType<IMethodSymbol>()
            .Select(FindTokenParameter)
            .OfType<IParameterSymbol>()
            .Select(parameter => parameter.Name)
            .Distinct();
    }

    /// <summary>
    /// Finds a method's cancellation-token parameter, if it has one.
    /// </summary>
    /// <param name="method">The method to inspect.</param>
    /// <returns>The parameter, or <see langword="null"/>.</returns>
    private static IParameterSymbol? FindTokenParameter(IMethodSymbol method)
    {
        return method.Parameters.FirstOrDefault(parameter => parameter.Type.Name == "CancellationToken");
    }

    /// <summary>
    /// Writes a name so that it parses as an identifier: <c>@params</c> for a symbol named <c>params</c>.
    /// </summary>
    /// <param name="name">The symbol's name.</param>
    /// <returns>The name, escaped when it is a keyword anywhere, as <c>await</c> is in an async method.</returns>
    private static string EscapeKeyword(string name)
    {
        return SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(name) == SyntaxKind.None ? name : "@" + name;
    }

    /// <summary>
    /// Adds the token argument to the call, and compiles the result.
    /// </summary>
    /// <param name="document">The document being fixed.</param>
    /// <param name="root">The document's syntax root.</param>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="invocation">The call being fixed.</param>
    /// <param name="tokenExpression">The token to pass.</param>
    /// <param name="tokenParameterName">The name of the parameter the token is passed to.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>The changed document, or <see langword="null"/> when the rewritten call does not compile.</returns>
    private static async Task<Document?> TryAddTokenArgumentAsync(
        Document document,
        SyntaxNode root,
        SemanticModel semanticModel,
        InvocationExpressionSyntax invocation,
        ExpressionSyntax tokenExpression,
        string tokenParameterName,
        CancellationToken cancellationToken)
    {
        // Add the token as a named argument. The target methods declare an optional parameter (for
        // example a TimeSpan? timeout) before the trailing cancellationToken, so a positional append
        // would bind to that parameter and fail to compile; naming the argument targets the token
        // parameter regardless of the intervening optional parameters.
        ArgumentSyntax tokenArgument = SyntaxFactory.Argument(tokenExpression)
            .WithNameColon(SyntaxFactory.NameColon((IdentifierNameSyntax)SyntaxFactory.ParseExpression(EscapeKeyword(tokenParameterName))));

        InvocationExpressionSyntax newInvocation = invocation.WithArgumentList(invocation.ArgumentList.AddArguments(tokenArgument));
        Document changedDocument = document.WithSyntaxRoot(root.ReplaceNode(invocation, newInvocation));

        // A call that does not compile as it stands does not compile with a token added either.
        return semanticModel.GetDiagnostics(invocation.Span, cancellationToken).Any(compilerDiagnostic => compilerDiagnostic.Severity == DiagnosticSeverity.Error)
            || await CodeFixHelpers.IntroducesCompileErrorsAsync(semanticModel, changedDocument, cancellationToken).ConfigureAwait(false)
            ? null
            : changedDocument;
    }
}
