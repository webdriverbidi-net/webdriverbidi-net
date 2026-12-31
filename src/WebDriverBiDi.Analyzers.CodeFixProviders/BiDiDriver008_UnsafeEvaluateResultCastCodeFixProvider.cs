// <copyright file="BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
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
using Microsoft.CodeAnalysis.Formatting;

/// <summary>
/// Code fix provider for BIDI008 that converts unsafe casts to pattern matching.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider))]
[Shared]
public class BiDiDriver008_UnsafeEvaluateResultCastCodeFixProvider : CodeFixProvider
{
    private static readonly SyntaxKind[] ShortCircuitKinds = [SyntaxKind.LogicalAndExpression, SyntaxKind.LogicalOrExpression, SyntaxKind.CoalesceExpression];

    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create(BiDiDriver008_UnsafeEvaluateResultCastAnalyzer.DiagnosticId);

    /// <inheritdoc/>
    // Each fix picks a pattern variable name free at the time; computed together, two fixes in one block would pick
    // the same one, so the fixes are applied one after another instead.
    public sealed override FixAllProvider GetFixAllProvider() => SequentialDocumentFixAllProvider.Create(this, new BiDiDriver008_UnsafeEvaluateResultCastAnalyzer(), SequentialFixOrder.DocumentOrder);

    /// <inheritdoc/>
    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        SyntaxNode root = (await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false))!;

        Diagnostic diagnostic = context.Diagnostics.First();
        ExpressionSyntax conversion = (ExpressionSyntax)root.FindToken(diagnostic.Location.SourceSpan.Start)
            .Parent!.AncestorsAndSelf()
            .First(n => n is CastExpressionSyntax || n.IsKind(SyntaxKind.AsExpression));

        // Offer the action only for shapes the conversion can actually rewrite; an action that
        // returns the document unchanged would put an item on the light-bulb menu that does nothing.
        if (!CanConvert(conversion))
        {
            return;
        }

        SemanticModel semanticModel = (await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false))!;
        if (!IsRewriteFaithful(conversion, semanticModel, context.CancellationToken))
        {
            return;
        }

        // Moving statements into the if block can leave behind a use of something they declare (a local function, a
        // label), or a read of a variable only they assign. The rewritten document is bound, and the fix is offered
        // only when that produces no error the original does not have, and no comment is lost.
        Document fixedDocument = await ConvertToPatternMatchingAsync(context.Document, conversion, context.CancellationToken).ConfigureAwait(false);
        SyntaxNode fixedRoot = (await fixedDocument.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false))!;
        if (CodeFixHelpers.CountCommentsAndDirectives(fixedRoot) < CodeFixHelpers.CountCommentsAndDirectives(root)
            || await CodeFixHelpers.IntroducesCompileErrorsAsync(semanticModel, fixedDocument, context.CancellationToken).ConfigureAwait(false))
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Use pattern matching with 'is' expression",
                createChangedDocument: _ => Task.FromResult(fixedDocument),
                equivalenceKey: "ConvertToPatternMatching"),
            diagnostic);
    }

    /// <summary>
    /// Gets the local declaration statement whose single variable the conversion directly initializes:
    /// <c>var success = (EvaluateResultSuccess)result;</c> or <c>var success = result as EvaluateResultSuccess;</c>.
    /// </summary>
    /// <param name="conversion">The cast or <c>as</c> expression.</param>
    /// <returns>The declaration, or <see langword="null"/> when the conversion is not the direct initializer of a single local.</returns>
    private static LocalDeclarationStatementSyntax? GetDirectlyInitializedDeclaration(ExpressionSyntax conversion)
    {
        // A declarator's parent is always a variable declaration, so only the declaration's own parent
        // needs testing: the same shape appears in a field declaration and in a for-loop initializer,
        // neither of which this conversion rewrites. A declaration of several variables is rewritten
        // by the nested-conversion path instead, which keeps every declarator.
        if (conversion.Parent is not EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator })
        {
            return null;
        }

        VariableDeclarationSyntax declaration = (VariableDeclarationSyntax)declarator.Parent!;
        return declaration.Variables.Count == 1 && declaration.Parent is LocalDeclarationStatementSyntax statement
            ? statement
            : null;
    }

    private static bool CanConvert(ExpressionSyntax conversion)
    {
        // A declaration is rewritten together with the statements that use its variables, which needs
        // the enclosing statement list: a block. (A declaration elsewhere — directly in a switch
        // section, say — has no such list.) An expression statement is wrapped on its own. An `as`
        // expression is rewritten only as a local's direct initializer, where its null-on-failure
        // result is what the pattern variable replaces.
        StatementSyntax? statement = conversion.FirstAncestorOrSelf<StatementSyntax>();
        if (conversion is not CastExpressionSyntax)
        {
            return GetDirectlyInitializedDeclaration(conversion) is { Parent: BlockSyntax };
        }

        return statement is ExpressionStatementSyntax
            || statement is LocalDeclarationStatementSyntax { Parent: BlockSyntax };
    }

    /// <summary>
    /// Finds the index of the last statement that moves into the generated <c>if</c> block along with
    /// the declaration, or -1 when no statement follows it into the block.
    /// </summary>
    /// <param name="declaration">The declaration the conversion belongs to.</param>
    /// <param name="containingBlock">The block holding the declaration.</param>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns>The index of the last statement to move, or -1.</returns>
    /// <remarks>
    /// A declaration's variables are visible to the rest of the block, so every statement through the
    /// last one that uses any of them has to move — including intervening statements that use none of
    /// them. Stopping at the first non-referencing statement would leave a later use outside the
    /// pattern variable's scope (CS0103/CS0165). The locals those moved statements declare move with
    /// them, so a later use of one of <em>those</em> pulls its statement in as well.
    /// </remarks>
    private static int FindLastMovedStatementIndex(
        LocalDeclarationStatementSyntax declaration,
        BlockSyntax containingBlock,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        HashSet<ISymbol> movedSymbols = new(GetDeclaredLocals(declaration, semanticModel, cancellationToken), SymbolEqualityComparer.Default);
        int declarationIndex = containingBlock.Statements.IndexOf(declaration);
        int lastReferencingIndex = -1;
        int firstUnmovedIndex = declarationIndex + 1;
        for (int i = declarationIndex + 1; i < containingBlock.Statements.Count; i++)
        {
            if (StatementReferencesAny(containingBlock.Statements[i], movedSymbols, semanticModel, cancellationToken))
            {
                for (int moved = firstUnmovedIndex; moved <= i; moved++)
                {
                    movedSymbols.UnionWith(GetDeclaredLocals(containingBlock.Statements[moved], semanticModel, cancellationToken));
                }

                firstUnmovedIndex = i + 1;
                lastReferencingIndex = i;
            }
        }

        return lastReferencingIndex;
    }

    /// <summary>
    /// Determines whether wrapping the statements this fix would move in an <c>if</c> leaves code that
    /// still compiles and still does what the original did for the case the conversion fails.
    /// </summary>
    /// <param name="conversion">The cast or <c>as</c> expression.</param>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns><see langword="true"/> if the rewrite is faithful; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// <para>
    /// Statements that always leave the member cease to do so once they sit inside an <c>if</c>: the
    /// code after it becomes reachable, and a method that returns a value no longer returns on every
    /// path (CS0161). <c>var success = (EvaluateResultSuccess)result; return success.Result;</c> is the
    /// short form of that. Control-flow analysis answers it exactly, so only the shapes that would stop
    /// compiling are declined.
    /// </para>
    /// <para>
    /// An <c>as</c> conversion yields <see langword="null"/> when the test fails, and a null guard is
    /// how the author handles that. The pattern variable is never null inside the block, so a guard
    /// that leaves the member — <c>if (success is null) { return; }</c> — becomes dead code and stops
    /// covering the failing case, which would then fall out of the <c>if</c> and carry on. A guard that
    /// merely wraps the work changes nothing and still converts.
    /// </para>
    /// </remarks>
    private static bool IsRewriteFaithful(
        ExpressionSyntax conversion,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        StatementSyntax statement = conversion.FirstAncestorOrSelf<StatementSyntax>()!;

        // The pattern is hoisted to the statement, so its operand must be in scope there. An operand
        // that names something declared inside the statement — a lambda parameter, a query range
        // variable, a local of a local function — is not: `results.Select(r => ((T)r).Result)` would
        // become `if (r is T t)` with no `r` to test.
        if (OperandDependsOnScopeInside(conversion, statement, semanticModel, cancellationToken))
        {
            return false;
        }

        // The pattern is tested whenever the statement runs. A conversion the statement evaluates only on some paths,
        // or only when a delegate it creates is invoked, fails only then; guarding the whole statement would skip it
        // in cases where it used to run to completion.
        if (IsEvaluatedConditionally(conversion, statement) || ChangesEvaluationOrder(conversion, statement, semanticModel))
        {
            return false;
        }

        if (statement is not LocalDeclarationStatementSyntax declaration || statement.Parent is not BlockSyntax containingBlock)
        {
            // An expression statement is wrapped on its own, and its end point is always reachable. A local it assigns
            // that is declared outside it would no longer be definitely assigned after it (CS0165).
            return !semanticModel.AnalyzeDataFlow(statement)!.WrittenInside.Any(written => written is ILocalSymbol && !statement.Span.Contains(written.Locations[0].SourceSpan));
        }

        int declarationIndex = containingBlock.Statements.IndexOf(declaration);
        int lastReferencingIndex = FindLastMovedStatementIndex(declaration, containingBlock, semanticModel, cancellationToken);
        int lastReplacedIndex = lastReferencingIndex >= 0 ? lastReferencingIndex : declarationIndex;
        if (!EndPointIsReachable(semanticModel, containingBlock.Statements[declarationIndex], containingBlock.Statements[lastReplacedIndex]))
        {
            return false;
        }

        // A using declaration moved into the if block would dispose its resource at the end of that block, ahead of
        // the statements left after it.
        if (containingBlock.Statements.Skip(declarationIndex).Take(lastReplacedIndex - declarationIndex + 1).Any(moved => moved is LocalDeclarationStatementSyntax local && local.UsingKeyword.IsKind(SyntaxKind.UsingKeyword)))
        {
            return false;
        }

        if (conversion is CastExpressionSyntax)
        {
            return true;
        }

        // A declarator in a document that compiles always has a symbol.
        ISymbol declaredVariable = semanticModel.GetDeclaredSymbol(declaration.Declaration.Variables[0], cancellationToken)!;
        return !HandlesNull(containingBlock, declarationIndex, lastReplacedIndex, declaredVariable, semanticModel, cancellationToken);
    }

    /// <summary>
    /// Determines whether the statement that holds the conversion may run without evaluating it: the conversion is in
    /// an arm of a conditional or <c>switch</c> expression, the right operand of a short-circuiting operator, the
    /// non-null branch of a conditional access, a query, or a lambda.
    /// </summary>
    /// <param name="conversion">The cast or <c>as</c> expression.</param>
    /// <param name="statement">The statement holding the conversion.</param>
    /// <returns><see langword="true"/> if the conversion is evaluated only conditionally; otherwise, <see langword="false"/>.</returns>
    private static bool IsEvaluatedConditionally(ExpressionSyntax conversion, StatementSyntax statement)
    {
        for (SyntaxNode current = conversion; current != statement; current = current.Parent!)
        {
            bool isConditional = current.Parent switch
            {
                AnonymousFunctionExpressionSyntax or SwitchExpressionArmSyntax or QueryExpressionSyntax => true,
                ConditionalExpressionSyntax conditional => conditional.Condition != current,
                ConditionalAccessExpressionSyntax conditionalAccess => conditionalAccess.WhenNotNull == current,
                BinaryExpressionSyntax binary => binary.Right == current && ShortCircuitKinds.Contains(binary.Kind()),
                AssignmentExpressionSyntax assignment => assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression),
                _ => false,
            };

            if (isConditional)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether testing the operand ahead of the statement that holds the conversion may give another result
    /// than reading it where it is written, after the parts of the statement that come before it.
    /// </summary>
    /// <param name="conversion">The cast or <c>as</c> expression.</param>
    /// <param name="statement">The statement holding the conversion.</param>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <returns><see langword="true"/> if the order matters, or may; otherwise, <see langword="false"/>.</returns>
    private static bool ChangesEvaluationOrder(ExpressionSyntax conversion, StatementSyntax statement, SemanticModel semanticModel)
    {
        ExpressionSyntax operand = GetOperand(conversion);
        List<SyntaxNode> earlier = [];
        for (SyntaxNode current = conversion; current != statement; current = current.Parent!)
        {
            // Naming what an assignment writes to reads nothing.
            earlier.AddRange(current.Parent is AssignmentExpressionSyntax { Left: IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax or IdentifierNameSyntax } }
                ? []
                : current.Parent!.ChildNodes().TakeWhile(sibling => sibling != current));
        }

        SyntaxNode member = statement.Ancestors().First(ancestor => ancestor is (MemberDeclarationSyntax and not GlobalStatementSyntax) or CompilationUnitSyntax);
        bool isName = operand is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax };
        return (!isName && earlier.Any(Acts))
            || WritesNameIn(earlier, [operand])
            || WritesNameIn([operand], earlier)
            || new StatementMoveGuard(semanticModel, member, null).ChangesProgram([operand], earlier);
    }

    private static bool Acts(SyntaxNode node)
    {
        return node.DescendantNodesAndSelf().Any(part => part is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax or AwaitExpressionSyntax or AssignmentExpressionSyntax
            || part.Kind() is SyntaxKind.PreIncrementExpression or SyntaxKind.PreDecrementExpression or SyntaxKind.PostIncrementExpression or SyntaxKind.PostDecrementExpression);
    }

    private static bool WritesNameIn(IEnumerable<SyntaxNode> writers, IEnumerable<SyntaxNode> readers)
    {
        HashSet<string> names = new(readers.SelectMany(reader => reader.DescendantNodesAndSelf()).OfType<IdentifierNameSyntax>().Select(name => name.Identifier.ValueText));
        return writers.SelectMany(CodeFixHelpers.GetWrittenNames).Any(name => names.Contains(name.ValueText));
    }

    private static ExpressionSyntax GetOperand(ExpressionSyntax conversion)
    {
        return conversion is CastExpressionSyntax cast ? cast.Expression : ((BinaryExpressionSyntax)conversion).Left;
    }

    /// <summary>
    /// Determines whether the operand of the conversion refers to a symbol declared inside the
    /// statement that holds the conversion, which the hoisted pattern could not see.
    /// </summary>
    /// <param name="conversion">The cast or <c>as</c> expression.</param>
    /// <param name="statement">The statement holding the conversion.</param>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns><see langword="true"/> if the operand depends on a scope inside the statement; otherwise, <see langword="false"/>.</returns>
    private static bool OperandDependsOnScopeInside(
        ExpressionSyntax conversion,
        StatementSyntax statement,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        foreach (IdentifierNameSyntax identifier in GetOperand(conversion).DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
        {
            ISymbol? symbol = semanticModel.GetSymbolInfo(identifier, cancellationToken).Symbol;
            if (symbol is null)
            {
                continue;
            }

            // A symbol from metadata has no declaring syntax; one declared in another tree is never
            // contained by this statement, which Contains answers without a tree check of its own.
            foreach (SyntaxReference declaration in symbol.DeclaringSyntaxReferences)
            {
                if (statement.Contains(declaration.GetSyntax(cancellationToken)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether control can reach the end of the given run of statements.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="firstStatement">The first statement of the run.</param>
    /// <param name="lastStatement">The last statement of the run.</param>
    /// <returns><see langword="true"/> if the end point is reachable; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The runs asked about here are always statements of a block that the diagnostic was reported in,
    /// so the analysis always succeeds.
    /// </remarks>
    private static bool EndPointIsReachable(SemanticModel semanticModel, StatementSyntax firstStatement, StatementSyntax lastStatement)
    {
        ControlFlowAnalysis analysis = ReferenceEquals(firstStatement, lastStatement)
            ? semanticModel.AnalyzeControlFlow(firstStatement)!
            : semanticModel.AnalyzeControlFlow(firstStatement, lastStatement)!;
        return analysis.EndPointIsReachable;
    }

    /// <summary>
    /// Determines whether any statement that would move into the <c>if</c> block has code for the declared variable
    /// being null: an <c>if</c> on a null test with a branch the null case takes, any other null test, a <c>switch</c>, a
    /// conditional access, a coalescing, or a null guard or assertion.
    /// </summary>
    /// <param name="containingBlock">The block holding the declaration.</param>
    /// <param name="declarationIndex">The index of the declaration.</param>
    /// <param name="lastReplacedIndex">The index of the last statement that moves.</param>
    /// <param name="declaredVariable">The local the conversion initializes.</param>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <returns><see langword="true"/> if the null case has code of its own; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// The pattern variable is never null inside the block, so code for the null case would never run: the failing
    /// case skips the whole block instead. A guard that only wraps the work, <c>if (success != null) { ... }</c>, has no
    /// such code, and still converts.
    /// </remarks>
    private static bool HandlesNull(
        BlockSyntax containingBlock,
        int declarationIndex,
        int lastReplacedIndex,
        ISymbol declaredVariable,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        bool IsVariable(ExpressionSyntax expression) => SymbolEqualityComparer.Default.Equals(semanticModel.GetSymbolInfo(expression, cancellationToken).Symbol, declaredVariable);

        for (int i = declarationIndex + 1; i <= lastReplacedIndex; i++)
        {
            foreach (SyntaxNode node in containingBlock.Statements[i].DescendantNodesAndSelf())
            {
                bool handlesNull = node switch
                {
                    ExpressionSyntax test when IsNullTestOf(test, declaredVariable, semanticModel, cancellationToken, out bool trueWhenNull)
                        => test.Parent is not IfStatementSyntax ifStatement || ifStatement.Condition != test || trueWhenNull || ifStatement.Else is not null,
                    ConditionalAccessExpressionSyntax conditionalAccess => IsVariable(conditionalAccess.Expression),
                    BinaryExpressionSyntax coalesce when coalesce.IsKind(SyntaxKind.CoalesceExpression) => IsVariable(coalesce.Left),
                    SwitchStatementSyntax switchStatement => IsVariable(switchStatement.Expression),
                    SwitchExpressionSyntax switchExpression => IsVariable(switchExpression.GoverningExpression),
                    InvocationExpressionSyntax call => IsNullGuard(call, IsVariable),
                    _ => false,
                };

                if (handlesNull)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether a call checks a variable for null, told by its names: <c>ArgumentNullException.ThrowIfNull(success)</c>,
    /// <c>Assert.NotNull(success)</c>, <c>Assert.That(success, Is.Not.Null)</c> or <c>success.Should().NotBeNull()</c>, or may
    /// compare it with null: <c>ReferenceEquals(success, null)</c>.
    /// </summary>
    /// <param name="call">The call.</param>
    /// <param name="isVariable">Determines whether an expression is the variable.</param>
    /// <returns><see langword="true"/> if the call names null, or equality, and is given the variable itself; otherwise, <see langword="false"/>.</returns>
    private static bool IsNullGuard(InvocationExpressionSyntax call, Func<ExpressionSyntax, bool> isVariable)
    {
        return call.DescendantNodes().OfType<SimpleNameSyntax>().Any(name => name.Identifier.ValueText.Contains("Null") || name.Identifier.ValueText.Contains("Equals"))
            && call.DescendantNodes().OfType<ExpressionSyntax>().Any(expression => expression.Parent is ArgumentSyntax or MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax } && isVariable(expression));
    }

    /// <summary>
    /// Determines whether an expression tests the given variable for being null.
    /// </summary>
    /// <param name="condition">The condition to inspect.</param>
    /// <param name="declaredVariable">The local the conversion initializes.</param>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="cancellationToken">A cancellation token.</param>
    /// <param name="trueWhenNull">When this method returns <see langword="true"/>, whether the test holds for null.</param>
    /// <returns><see langword="true"/> if the expression is such a test; otherwise, <see langword="false"/>.</returns>
    private static bool IsNullTestOf(
        ExpressionSyntax condition,
        ISymbol declaredVariable,
        SemanticModel semanticModel,
        CancellationToken cancellationToken,
        out bool trueWhenNull)
    {
        // success == null, success is null, success is { } and success is EvaluateResultSuccess alike. A comparison with
        // anything but null says nothing about the conversion.
        ExpressionSyntax? tested = null;
        trueWhenNull = false;
        switch (condition)
        {
            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.EqualsExpression) || binary.IsKind(SyntaxKind.NotEqualsExpression):
                tested = IsNull(binary.Right, semanticModel) ? binary.Left
                    : IsNull(binary.Left, semanticModel) ? binary.Right : null;
                trueWhenNull = binary.IsKind(SyntaxKind.EqualsExpression);
                break;
            case BinaryExpressionSyntax typeTest when typeTest.IsKind(SyntaxKind.IsExpression):
                tested = typeTest.Left;
                break;
            case IsPatternExpressionSyntax isPattern:
                tested = isPattern.Expression;
                trueWhenNull = MatchesNull(isPattern.Pattern, semanticModel);
                break;
        }

        return tested is not null
            && SymbolEqualityComparer.Default.Equals(semanticModel.GetSymbolInfo(tested, cancellationToken).Symbol, declaredVariable);
    }

    private static bool IsNull(ExpressionSyntax expression, SemanticModel semanticModel)
    {
        return semanticModel.GetConstantValue(expression) is { HasValue: true, Value: null };
    }

    // A type written without a variable, success is not EvaluateResultSuccess, is read by the parser as a constant.
    private static bool MatchesNull(PatternSyntax pattern, SemanticModel semanticModel)
    {
        return pattern switch
        {
            UnaryPatternSyntax negated => !MatchesNull(negated.Pattern, semanticModel),
            ParenthesizedPatternSyntax parenthesized => MatchesNull(parenthesized.Pattern, semanticModel),
            ConstantPatternSyntax constant => IsNull(constant.Expression, semanticModel),
            RecursivePatternSyntax or DeclarationPatternSyntax => false,
            _ => true,
        };
    }

    /// <summary>
    /// Determines whether an <c>else</c> follows a statement directly, so that a bare <c>if</c> in the statement's place
    /// would take it: the statement ends the unbraced body of an <c>if</c> that has one, itself or through other
    /// unbraced bodies (<c>if (a) foreach (...) Use(...); else ...</c>).
    /// </summary>
    /// <param name="statement">The statement.</param>
    /// <returns><see langword="true"/> if an <c>else</c> follows; otherwise, <see langword="false"/>.</returns>
    private static bool IsFollowedByElse(StatementSyntax statement)
    {
        SyntaxNode child = statement;
        while (child.Parent is ElseClauseSyntax or StatementSyntax and not BlockSyntax)
        {
            if (child.Parent is IfStatementSyntax { Else: not null } outerIf && outerIf.Statement == child)
            {
                return true;
            }

            child = child.Parent;
        }

        return false;
    }

    private static async Task<Document> ConvertToPatternMatchingAsync(
        Document document,
        ExpressionSyntax conversion,
        CancellationToken cancellationToken)
    {
        SyntaxNode root = (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
        SemanticModel semanticModel = (await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;

        ExpressionSyntax operand = GetOperand(conversion);
        TypeSyntax targetType = conversion is CastExpressionSyntax cast ? cast.Type : (TypeSyntax)((BinaryExpressionSyntax)conversion).Right;

        // The parentheses a cast needs go with it: left around a name, they would read as a cast of what follows them,
        // as in (success)!.RealmId.
        ExpressionSyntax replaced = conversion;
        while (replaced.Parent is ParenthesizedExpressionSyntax parenthesized)
        {
            replaced = parenthesized;
        }

        StatementSyntax statement = conversion.FirstAncestorOrSelf<StatementSyntax>()!;
        LocalDeclarationStatementSyntax? directDeclaration = GetDirectlyInitializedDeclaration(conversion);

        // The pattern variable takes over the local's name when the conversion initializes it
        // directly; otherwise a name derived from the type is introduced.
        SyntaxToken variable = directDeclaration is not null
            ? directDeclaration.Declaration.Variables[0].Identifier.WithoutTrivia()
            : SyntaxFactory.Identifier(GenerateVariableName(semanticModel.GetTypeInfo(targetType, cancellationToken).Type!.Name, statement, semanticModel, cancellationToken));

        // What follows a replaced conversion, a comment say, stays behind it.
        IsPatternExpressionSyntax isPattern = SyntaxFactory.IsPatternExpression(
            directDeclaration is null ? operand.WithoutTrailingTrivia() : operand,
            SyntaxFactory.DeclarationPattern(
                targetType,
                SyntaxFactory.SingleVariableDesignation(variable)));

        if (statement is not LocalDeclarationStatementSyntax declaration || statement.Parent is not BlockSyntax containingBlock)
        {
            // An expression statement declares nothing that later statements could use, so wrapping
            // just that statement keeps every name in scope.
            StatementSyntax newStatement = statement.ReplaceNode(replaced, SyntaxFactory.IdentifierName(variable).WithTriviaFrom(replaced));
            StatementSyntax wrapped = SyntaxFactory.IfStatement(
                isPattern,
                SyntaxFactory.Block(SyntaxFactory.SingletonList(newStatement.WithoutLeadingTrivia().WithoutTrailingTrivia())));

            if (IsFollowedByElse(statement))
            {
                wrapped = SyntaxFactory.Block(wrapped).WithAdditionalAnnotations(Formatter.Annotation);
            }

            wrapped = wrapped.WithLeadingTrivia(statement.GetLeadingTrivia()).WithTrailingTrivia(statement.GetTrailingTrivia());
            return document.WithSyntaxRoot(root.ReplaceNode(statement, wrapped));
        }

        // A declaration's variables are visible to the rest of the block, so every statement through
        // the last one that uses any of them moves into the if block along with the declaration —
        // including intervening statements that use none of them. Stopping at the first
        // non-referencing statement would leave a later use outside the pattern variable's scope
        // (CS0103/CS0165). The locals those moved statements declare move with them, so a later use
        // of one of *those* pulls its statement in as well. When the conversion is the direct
        // initializer, the declaration itself is replaced by the pattern; otherwise it moves into the
        // block with the conversion replaced by the pattern variable, so that
        // `RemoteValue value = ((EvaluateResultSuccess)result).Result;` keeps `value` in scope for
        // the statements that follow it.
        int declarationIndex = containingBlock.Statements.IndexOf(declaration);
        int lastReferencingIndex = FindLastMovedStatementIndex(declaration, containingBlock, semanticModel, cancellationToken);

        // Every comment stays once. The declaration's leading trivia leads the if; a replaced declaration's trailing
        // comment follows the condition; the moved statements keep their own.
        List<StatementSyntax> ifBlockStatements = [];
        if (directDeclaration is null)
        {
            ifBlockStatements.Add(declaration.ReplaceNode(replaced, SyntaxFactory.IdentifierName(variable).WithTriviaFrom(replaced)).WithoutLeadingTrivia());
        }

        for (int i = declarationIndex + 1; i <= lastReferencingIndex; i++)
        {
            ifBlockStatements.Add(containingBlock.Statements[i]);
        }

        // The if statement replaces the declaration and every statement through the last
        // referencing one; with no referencing statement it replaces the declaration alone.
        int lastReplacedIndex = lastReferencingIndex >= 0 ? lastReferencingIndex : declarationIndex;
        SyntaxTriviaList closeParenTrivia = directDeclaration is null ? SyntaxFactory.TriviaList() : declaration.GetTrailingTrivia();
        IfStatementSyntax ifStatement = SyntaxFactory.IfStatement(
            SyntaxFactory.Token(SyntaxKind.IfKeyword),
            SyntaxFactory.Token(SyntaxKind.OpenParenToken),
            isPattern,
            SyntaxFactory.Token(SyntaxKind.CloseParenToken).WithTrailingTrivia(closeParenTrivia),
            SyntaxFactory.Block(SyntaxFactory.List(ifBlockStatements)),
            null)
            .WithLeadingTrivia(declaration.GetLeadingTrivia())
            .WithTrailingTrivia(containingBlock.Statements[lastReplacedIndex].GetTrailingTrivia().Where(trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia)))
            .WithAdditionalAnnotations(Formatter.Annotation);

        List<StatementSyntax> newStatements = [];
        for (int i = 0; i < containingBlock.Statements.Count; i++)
        {
            if (i < declarationIndex || i > lastReplacedIndex)
            {
                newStatements.Add(containingBlock.Statements[i]);
            }
            else if (i == declarationIndex)
            {
                newStatements.Add(ifStatement);
            }
        }

        SyntaxNode newRoot = root.ReplaceNode(containingBlock, containingBlock.WithStatements(SyntaxFactory.List(newStatements)));

        // The generated if statement carries Formatter.Annotation, so the host indents it as part of
        // applying the fix. Formatting the whole root here instead would reformat untouched code, and
        // reparsing its text would rewrite every line ending in the file to match Roslyn's internal
        // \n, corrupting a document that uses \r\n.
        return document.WithSyntaxRoot(newRoot);
    }

    private static IEnumerable<ISymbol> GetDeclaredLocals(StatementSyntax statement, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        // Locals declared by a declaration statement (`int x = 1;`) and by a designation anywhere in
        // the statement (`out var x`, `is T x`).
        return statement.DescendantNodesAndSelf()
            .Where(node => node is VariableDeclaratorSyntax or SingleVariableDesignationSyntax)
            .Select(node => semanticModel.GetDeclaredSymbol(node, cancellationToken))
            .OfType<ISymbol>();
    }

    private static bool StatementReferencesAny(
        StatementSyntax statement,
        HashSet<ISymbol> variableSymbols,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        // Match by symbol rather than by name so a same-named identifier bound elsewhere (a member
        // access, a lambda parameter) does not drag its statement into the block. An identifier that
        // binds to nothing (a member of a dynamic receiver, say) is skipped.
        return statement.DescendantNodes()
            .OfType<IdentifierNameSyntax>()
            .Select(identifier => semanticModel.GetSymbolInfo(identifier, cancellationToken).Symbol)
            .OfType<ISymbol>()
            .Any(variableSymbols.Contains);
    }

    private static string GenerateVariableName(string typeName, StatementSyntax statement, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        // Convert PascalCase type name to camelCase variable name
        // EvaluateResultSuccess -> success
        // EvaluateResultException -> exception
        string suffix = typeName.Substring("EvaluateResult".Length);
        string baseName = char.ToLowerInvariant(suffix[0]) + suffix.Substring(1);

        // The pattern variable is a new local of the enclosing block, so its name must not collide
        // with anything already in scope at the statement (a parameter, a field, an earlier local) or
        // declared anywhere else in the member (a later local of the same block, CS0128; one of a
        // nested block, CS0136). Take the first numbered variant that is free.
        // Every statement has a member declaration as an ancestor: a method, constructor or accessor
        // body, a field initializer's lambda, or, for a top-level statement, the global statement that
        // wraps it, which is itself a member declaration.
        HashSet<string> takenNames = new(semanticModel.LookupSymbols(statement.SpanStart).Select(symbol => symbol.Name));
        SyntaxNode member = statement.FirstAncestorOrSelf<MemberDeclarationSyntax>()!;
        foreach (SyntaxNode declared in member.DescendantNodes())
        {
            switch (declared)
            {
                case VariableDeclaratorSyntax declarator:
                    takenNames.Add(declarator.Identifier.ValueText);
                    break;
                case SingleVariableDesignationSyntax designation:
                    takenNames.Add(designation.Identifier.ValueText);
                    break;
                case ParameterSyntax parameter:
                    takenNames.Add(parameter.Identifier.ValueText);
                    break;
                case ForEachStatementSyntax forEach:
                    takenNames.Add(forEach.Identifier.ValueText);
                    break;
            }
        }

        string candidate = baseName;
        for (int suffixNumber = 1; takenNames.Contains(candidate); suffixNumber++)
        {
            candidate = baseName + suffixNumber;
        }

        return candidate;
    }
}
