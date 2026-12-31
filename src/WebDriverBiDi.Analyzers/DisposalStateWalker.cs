// <copyright file="DisposalStateWalker.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Walks an executable body tracking, for each local of a disposable type the caller names, whether it
/// is disposed at the current point, and hands back every call that a disposed instance would answer
/// with <see cref="ObjectDisposedException"/>.
/// </summary>
/// <remarks>
/// Branches, loops, switches, try statements and using statements each walk against their own copy of
/// the state, so a call is reported only when disposal has happened on every path that reaches it.
/// BIDI029 tracks a <c>BiDiDriver</c> this way, BIDI038 an <c>EventObserver&lt;T&gt;</c>, BIDI039 an
/// <c>EventDataCollector&lt;T&gt;</c>, and BIDI040 a <c>Transport</c> or a <c>Connection</c>; they differ only
/// in the rules they supply.
/// </remarks>
internal static class DisposalStateWalker
{
    private static readonly Func<SyntaxNode, bool> ReportEverything = node => true;

    private static readonly Func<SyntaxNode, bool> ReportNothing = node => false;

    /// <summary>
    /// Receives a call made on an instance that is disposed at that point.
    /// </summary>
    /// <param name="invocation">The invocation.</param>
    /// <param name="method">The method the invocation binds to.</param>
    /// <param name="variableName">The name of the variable the call is made through.</param>
    internal delegate void DisposedUseHandler(InvocationExpressionSyntax invocation, IMethodSymbol method, string variableName);

    /// <summary>
    /// Walks the executable body of the analysis context's node.
    /// </summary>
    /// <param name="context">The analysis context whose node is the body to walk.</param>
    /// <param name="rules">What the rule tracks, and which of its members throw once it is disposed.</param>
    /// <param name="handler">Receives every call made on a disposed instance.</param>
    internal static void Walk(SyntaxNodeAnalysisContext context, DisposalRules rules, DisposedUseHandler handler)
    {
        // Nothing is disposed in a member that neither names a disposal method nor holds a using, and the test costs a
        // token scan.
        if (!context.Node.DescendantTokens().Any(token => token.IsKind(SyntaxKind.UsingKeyword)
            || (token.IsKind(SyntaxKind.IdentifierToken) && rules.DisposalMethodNames.Contains(token.ValueText))))
        {
            return;
        }

        SemanticModel semanticModel = context.SemanticModel;

        // Tracks, for each local of the tracked type, whether it is disposed at the current point of the walk.
        Dictionary<string, bool> disposedStatus = [];

        // An instance whose disposal or rebinding this member cannot place in its own execution order is
        // never tracked. The variables are collected for the whole member rather than at the point of
        // escape, as the Error severity demands: the nested function that disposes it may run before or
        // after the use textually, and a wrong Error on correct code is worse than a missed report. The
        // walk is deferred until a declaration asks for it, so a member that declares none never pays.
        Lazy<HashSet<ISymbol?>> untrackableVariables = new(() => FindUntrackableVariables(context.Node, semanticModel, rules));

        StateWalkTracker tracker = new(context.Node);
        foreach (StatementSyntax statement in AnalyzerSymbolHelpers.GetTopLevelStatements(context.Node))
        {
            ProcessNode(statement, context, ReportEverything, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
        }
    }

    /// <summary>
    /// Collects the local variables whose disposal state this member cannot determine.
    /// </summary>
    /// <param name="body">The member body being analyzed.</param>
    /// <param name="semanticModel">The semantic model for the member.</param>
    /// <returns>The locals that must not be tracked.</returns>
    private static HashSet<ISymbol?> FindUntrackableVariables(SyntaxNode body, SemanticModel semanticModel, DisposalRules rules)
    {
        HashSet<ISymbol?> untrackableVariables = new(SymbolEqualityComparer.Default);
        foreach (IdentifierNameSyntax identifier in AnalyzerSymbolHelpers.GetBodyDescendantNodes(body).OfType<IdentifierNameSyntax>())
        {
            if (IsPassedByReference(identifier, semanticModel, rules) || IsDisposedOrReboundInsideNestedFunction(identifier, body, rules))
            {
                untrackableVariables.UnionWith(AnalyzerSymbolHelpers.GetNamedLocals([identifier], semanticModel));
            }
        }

        return untrackableVariables;
    }

    /// <summary>
    /// Determines whether a mention of a variable hands it to a method by reference, or takes a reference to it
    /// (<c>ref BiDiDriver alias = ref driver;</c>), either of which lets other code rebind the variable to a
    /// different driver.
    /// </summary>
    /// <param name="identifier">The mention of the variable.</param>
    /// <param name="semanticModel">The semantic model for the member.</param>
    /// <returns><see langword="true"/> if a reference to the variable is taken; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// Passing a driver by value cannot change which object the caller's variable names, and nothing the
    /// callee does can undo disposal, so an ordinary argument is not an escape for this rule — unlike
    /// BIDI009, where a callee starting the driver does change the state being tracked.
    /// </remarks>
    private static bool IsPassedByReference(IdentifierNameSyntax identifier, SemanticModel semanticModel, DisposalRules rules)
    {
        SyntaxNode? parent = AnalyzerSymbolHelpers.PeelExpressionWrappers(identifier).Parent;
        return (parent is RefExpressionSyntax || (parent is ArgumentSyntax argument && !argument.RefKindKeyword.IsKind(SyntaxKind.None)))
            && rules.IsTrackedType(semanticModel.GetTypeInfo(identifier).Type);
    }

    /// <summary>
    /// Determines whether a mention of a variable inside a nested function disposes it or rebinds it.
    /// </summary>
    /// <param name="identifier">The mention of the variable.</param>
    /// <param name="body">The member body being analyzed.</param>
    /// <returns><see langword="true"/> if a nested function can change the variable's disposal state; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// A nested function runs when its delegate is invoked, not where it is written, so a
    /// <c>DisposeAsync</c> or an assignment inside one changes the driver's state at a point this rule's
    /// textual walk cannot place. A nested function that merely uses the driver leaves the state alone,
    /// and treating every capture as an escape would stop the rule reporting a genuine error elsewhere
    /// in the same member.
    /// </remarks>
    private static bool IsDisposedOrReboundInsideNestedFunction(IdentifierNameSyntax identifier, SyntaxNode body, DisposalRules rules)
    {
        // A deconstruction rebinds each of its targets: (driver, count) = (new BiDiDriver(), 1).
        bool disposesOrRebinds = identifier.Parent switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Expression == identifier
                && memberAccess.Parent is InvocationExpressionSyntax
                && rules.DisposalMethodNames.Contains(memberAccess.Name.Identifier.ValueText),
            _ => identifier.Ancestors().OfType<AssignmentExpressionSyntax>().FirstOrDefault() is { } assignment
                && AnalyzerSymbolHelpers.GetAssignedIdentifiers(assignment).Contains(identifier),
        };

        if (!disposesOrRebinds)
        {
            return false;
        }

        // The identifier came from the body's descendants, so the body is always an ancestor and always
        // stops the walk.
        return identifier.Ancestors()
            .TakeWhile(ancestor => ancestor != body)
            .Any(ancestor => !AnalyzerSymbolHelpers.DoesNotBeginNestedFunction(ancestor));
    }

    private static void TrackDeclarations(
        VariableDeclarationSyntax declaration,
        SemanticModel semanticModel,
        Dictionary<string, bool> disposedStatus,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        DisposalRules rules,
        DisposedUseHandler handler,
        StateWalkTracker tracker)
    {
        foreach (VariableDeclaratorSyntax variable in declaration.Variables)
        {
            // A sibling scope may have declared a variable of the same name, whose state does not apply.
            disposedStatus.Remove(variable.Identifier.ValueText);

            // The type test comes first so that the escape walk is forced only by a declaration that
            // is actually a driver, as the sibling capture-session rules do. A declaration still being typed
            // may have no symbol.
            if (semanticModel.GetDeclaredSymbol(variable) is ILocalSymbol localSymbol
                && rules.IsTrackedType(localSymbol.Type)
                && !untrackableVariables.Value.Contains(localSymbol)
                && !tracker.ContainsGoto)
            {
                disposedStatus[variable.Identifier.ValueText] = false;
            }
        }
    }

    private static void ProcessNode(
        SyntaxNode node,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        SemanticModel semanticModel,
        Dictionary<string, bool> disposedStatus,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        DisposalRules rules,
        DisposedUseHandler handler,
        StateWalkTracker tracker)
    {
        // Walk the node's descendants in document order, checking each invocation against the tracked
        // disposal state. The walk does not descend into the bodies of nested functions: their code runs
        // when the delegate is invoked, not at its textual position. It also stops at if, switch, try and
        // using statements — including one that is itself the root, which the barrier yields without
        // descending into — and processes them recursively below, so that each mutually exclusive branch
        // is walked against its own copy of the state and a using statement's disposal is applied after
        // its body rather than before it, and likewise at a block that holds a using declaration.
        foreach (SyntaxNode descendant in node.DescendantNodesAndSelf(descendIntoChildren: child =>
            AnalyzerSymbolHelpers.DoesNotBeginNestedFunction(child) &&
            child is not AssignmentExpressionSyntax &&
            child is not ConditionalAccessExpressionSyntax &&
            !AnalyzerSymbolHelpers.IsShortCircuitOperation(child) &&
            child is not ConditionalExpressionSyntax &&
            child is not SwitchExpressionSyntax &&
            child is not IfStatementSyntax &&
            child is not SwitchStatementSyntax &&
            child is not TryStatementSyntax &&
            child is not UsingStatementSyntax &&
            !HoldsUsingDeclaration(child) &&
            child is not ForStatementSyntax &&
            child is not CommonForEachStatementSyntax &&
            child is not WhileStatementSyntax &&
            child is not DoStatementSyntax))
        {
            if (descendant is IfStatementSyntax ifStatement)
            {
                ProcessIfStatement(ifStatement, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (descendant is ForStatementSyntax forStatement)
            {
                ProcessLoop(GetForLoopPreamble(forStatement), forStatement.Incrementors, forStatement.Statement, bodyAlwaysRuns: false, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (descendant is CommonForEachStatementSyntax forEachStatement)
            {
                AnalyzerSymbolHelpers.ForgetForEachVariables(forEachStatement, disposedStatus);
                ProcessLoop([forEachStatement.Expression], [], forEachStatement.Statement, bodyAlwaysRuns: false, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (descendant is WhileStatementSyntax whileStatement)
            {
                ProcessLoop([whileStatement.Condition], [], whileStatement.Statement, bodyAlwaysRuns: false, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (descendant is DoStatementSyntax doStatement)
            {
                ProcessLoop([], [doStatement.Condition], doStatement.Statement, bodyAlwaysRuns: true, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (descendant is SwitchStatementSyntax switchStatement)
            {
                ProcessSwitchStatement(switchStatement, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (descendant is TryStatementSyntax tryStatement)
            {
                ProcessTryStatement(tryStatement, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (descendant is UsingStatementSyntax usingStatement)
            {
                ProcessUsingStatement(usingStatement, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (HoldsUsingDeclaration(descendant))
            {
                ProcessBlockWithUsingDeclarations((BlockSyntax)descendant, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (descendant is ConditionalExpressionSyntax conditional)
            {
                ProcessConditionalExpression(conditional, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (descendant is SwitchExpressionSyntax switchExpression)
            {
                ProcessSwitchExpression(switchExpression, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (descendant is BinaryExpressionSyntax shortCircuit && AnalyzerSymbolHelpers.IsShortCircuitOperation(shortCircuit))
            {
                IReadOnlyCollection<BinaryExpressionSyntax> operations = AnalyzerSymbolHelpers.GetShortCircuitChain(shortCircuit);
                ProcessNode(operations.First().Left, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
                foreach (BinaryExpressionSyntax operation in operations)
                {
                    ProcessShortCircuitRightOperand(operation.Right, null, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
                }
            }
            else if (descendant is AssignmentExpressionSyntax coalesceAssignment && AnalyzerSymbolHelpers.IsShortCircuitOperation(coalesceAssignment))
            {
                ProcessNode(coalesceAssignment.Left, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
                ProcessShortCircuitRightOperand(coalesceAssignment.Right, coalesceAssignment, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (descendant is VariableDeclarationSyntax declaration)
            {
                TrackDeclarations(declaration, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (descendant is AssignmentExpressionSyntax assignment)
            {
                // The variable is rebound only once the right side has been evaluated.
                ProcessNode(assignment.Left, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
                ProcessNode(assignment.Right, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
                CheckAssignment(assignment, disposedStatus);
            }
            else if (descendant is ConditionalAccessExpressionSyntax conditionalAccess)
            {
                ProcessConditionalAccess(conditionalAccess, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
            }
            else if (descendant is SingleVariableDesignationSyntax designation)
            {
                // A pattern, out-variable or deconstruction can reuse a sibling scope's name.
                disposedStatus.Remove(designation.Identifier.ValueText);
            }
            else if (descendant is InvocationExpressionSyntax invocation)
            {
                CheckInvocation(invocation, context, reportDiagnostics, semanticModel, disposedStatus, rules, handler);
            }
            else if (descendant is BreakStatementSyntax or ContinueStatementSyntax)
            {
                tracker.RecordJump((StatementSyntax)descendant, disposedStatus);
            }
        }
    }

    private static void ProcessIfStatement(
        IfStatementSyntax ifStatement,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        SemanticModel semanticModel,
        Dictionary<string, bool> disposedStatus,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        DisposalRules rules,
        DisposedUseHandler handler,
        StateWalkTracker tracker)
    {
        // The branches are mutually exclusive, so each is walked against its own copy of the state at the point where its
        // condition holds. A condition is evaluated only when every one before it was false.
        IReadOnlyCollection<IfStatementSyntax> chain = AnalyzerSymbolHelpers.GetElseIfChain(ifStatement);
        List<Dictionary<string, bool>> branchStatuses = [];
        Dictionary<string, bool> elseStatus = new(disposedStatus);
        foreach (IfStatementSyntax current in chain)
        {
            ProcessNode(current.Condition, context, reportDiagnostics, semanticModel, elseStatus, untrackableVariables, rules, handler, tracker);

            Dictionary<string, bool> thenStatus = new(elseStatus);
            ProcessNode(current.Statement, context, reportDiagnostics, semanticModel, thenStatus, untrackableVariables, rules, handler, tracker);
            branchStatuses.Add(thenStatus);
        }

        if (chain.Last().Else is { } elseClause)
        {
            ProcessNode(elseClause.Statement, context, reportDiagnostics, semanticModel, elseStatus, untrackableVariables, rules, handler, tracker);
        }

        branchStatuses.Add(elseStatus);

        // After the branch a driver counts as disposed only when every path through it disposed the
        // driver. This is the mirror image of the merge in BIDI009, and the polarity follows from what
        // is reported: a use is an error only if the driver is certainly disposed on every path that
        // reaches it, so a conditional dispose must not condemn the code that follows.
        MergeAllPaths(disposedStatus, branchStatuses);
    }

    private static void ProcessConditionalExpression(
        ConditionalExpressionSyntax conditional,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        SemanticModel semanticModel,
        Dictionary<string, bool> disposedStatus,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        DisposalRules rules,
        DisposedUseHandler handler,
        StateWalkTracker tracker)
    {
        // The condition is evaluated before either arm, and exactly one arm is evaluated after it: the shape of an
        // if statement with an else clause, forked and merged the same way: a driver counts as disposed after it only when both arms dispose it.
        ProcessNode(conditional.Condition, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);

        Dictionary<string, bool> whenTrueStatus = new(disposedStatus);
        ProcessNode(conditional.WhenTrue, context, reportDiagnostics, semanticModel, whenTrueStatus, untrackableVariables, rules, handler, tracker);

        Dictionary<string, bool> whenFalseStatus = new(disposedStatus);
        ProcessNode(conditional.WhenFalse, context, reportDiagnostics, semanticModel, whenFalseStatus, untrackableVariables, rules, handler, tracker);

        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(disposedStatus, [whenTrueStatus, whenFalseStatus]);
        foreach (string driverName in disposedStatus.Keys.ToList())
        {
            disposedStatus[driverName] = whenTrueStatus[driverName] && whenFalseStatus[driverName];
        }
    }

    private static void ProcessSwitchExpression(
        SwitchExpressionSyntax switchExpression,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        SemanticModel semanticModel,
        Dictionary<string, bool> disposedStatus,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        DisposalRules rules,
        DisposedUseHandler handler,
        StateWalkTracker tracker)
    {
        // The governing expression is evaluated before any arm, and the arms are mutually exclusive. Matching no arm
        // throws rather than continuing after the expression, so the arms are the only paths out; with no arms at
        // all nothing after the expression is reached, and the state is left alone.
        ProcessNode(switchExpression.GoverningExpression, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);

        List<Dictionary<string, bool>> armStatuses = [];
        foreach (SwitchExpressionArmSyntax arm in switchExpression.Arms)
        {
            Dictionary<string, bool> armStatus = new(disposedStatus);
            ProcessNode(arm.Pattern, context, reportDiagnostics, semanticModel, armStatus, untrackableVariables, rules, handler, tracker);
            if (arm.WhenClause is not null)
            {
                ProcessNode(arm.WhenClause.Condition, context, reportDiagnostics, semanticModel, armStatus, untrackableVariables, rules, handler, tracker);
            }

            ProcessNode(arm.Expression, context, reportDiagnostics, semanticModel, armStatus, untrackableVariables, rules, handler, tracker);
            armStatuses.Add(armStatus);
        }

        if (armStatuses.Count > 0)
        {
            AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(disposedStatus, armStatuses);
            foreach (string driverName in disposedStatus.Keys.ToList())
            {
                disposedStatus[driverName] = armStatuses.All(armStatus => armStatus[driverName]);
            }
        }
    }

    private static void ProcessShortCircuitRightOperand(
        ExpressionSyntax right,
        AssignmentExpressionSyntax? coalesceAssignment,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        SemanticModel semanticModel,
        Dictionary<string, bool> disposedStatus,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        DisposalRules rules,
        DisposedUseHandler handler,
        StateWalkTracker tracker)
    {
        // The left operand is always evaluated, and has been walked before this. The right one is evaluated only when the left does
        // not settle the result (&&, ||) or is null (??, ??=). The right operand is therefore walked as a path that may not run, as the
        // branch of an if statement without an else is, and a ??= assigns only on that path.
        Dictionary<string, bool> rightStatus = new(disposedStatus);
        ProcessNode(right, context, reportDiagnostics, semanticModel, rightStatus, untrackableVariables, rules, handler, tracker);
        if (coalesceAssignment is not null)
        {
            CheckAssignment(coalesceAssignment, rightStatus);
        }

        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(disposedStatus, [rightStatus]);
        foreach (string driverName in disposedStatus.Keys.ToList())
        {
            disposedStatus[driverName] = disposedStatus[driverName] && rightStatus[driverName];
        }
    }

    private static void ProcessConditionalAccess(
        ConditionalAccessExpressionSyntax conditionalAccess,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        SemanticModel semanticModel,
        Dictionary<string, bool> disposedStatus,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        DisposalRules rules,
        DisposedUseHandler handler,
        StateWalkTracker tracker)
    {
        ProcessNode(conditionalAccess.Expression, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);

        // What follows ?. is walked as a path that may not run: logger?.Log(driver.DisposeAsync()) disposes nothing when
        // logger is null. The receiver itself is the exception. After driver?.DisposeAsync(), the driver is either
        // disposed or null, and a null driver has no later use that succeeds.
        Dictionary<string, bool> whenNotNullStatus = new(disposedStatus);
        ProcessNode(conditionalAccess.WhenNotNull, context, reportDiagnostics, semanticModel, whenNotNullStatus, untrackableVariables, rules, handler, tracker);

        string? receiverName = (AnalyzerSymbolHelpers.Unwrap(conditionalAccess.Expression) as IdentifierNameSyntax)?.Identifier.ValueText;
        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(disposedStatus, [whenNotNullStatus]);
        foreach (string variableName in disposedStatus.Keys.ToList())
        {
            disposedStatus[variableName] = whenNotNullStatus[variableName] && (disposedStatus[variableName] || variableName == receiverName);
        }
    }

    private static void ProcessLoop(
        IEnumerable<SyntaxNode> preamble,
        IEnumerable<SyntaxNode> incrementors,
        StatementSyntax body,
        bool bodyAlwaysRuns,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        SemanticModel semanticModel,
        Dictionary<string, bool> disposedStatus,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        DisposalRules rules,
        DisposedUseHandler handler,
        StateWalkTracker tracker)
    {
        // A for loop's declaration or initializers, a foreach loop's collection expression, and the
        // loop condition all run before the first test of the condition, so they are walked against the
        // state as it stands. The body of a for, foreach or while loop may never run, so the state at loop
        // entry is one path out of it; a do…while body runs at least once, and its condition after it. A break
        // is another way out.
        foreach (SyntaxNode node in preamble)
        {
            ProcessNode(node, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
        }

        // With nothing tracked coming in, a variable the body declares is declared afresh on every iteration, so one walk
        // finds everything the two below would.
        if (disposedStatus.Count == 0)
        {
            WalkLoopIteration(incrementors, body, context, reportDiagnostics, semanticModel, [], untrackableVariables, rules, handler, tracker);
            tracker.TakeBreakStates(body.Parent!);
            return;
        }

        // The loop is a branch of any loop around it, so either everything in it is reported or nothing is. What it
        // leaves when nothing is depends only on the state it is entered with, so it is walked once for each such state,
        // which keeps nested loops linear.
        bool reports = reportDiagnostics(body);
        string entryKey = StateWalkTracker.GetLoopEntryKey(body, disposedStatus);
        if (!reports && tracker.TryRestoreLoopExit(entryKey, disposedStatus))
        {
            return;
        }

        // A use that runs on every iteration runs on the first, from the state on entry, and if it throws there no
        // later iteration is reached, so it is judged against that state alone.
        Dictionary<string, bool> iterationStatus = new(disposedStatus);
        WalkLoopIteration(incrementors, body, context, reports ? node => AnalyzerSymbolHelpers.RunsOnEveryIteration(node, body) : ReportNothing, semanticModel, iterationStatus, untrackableVariables, rules, handler, tracker);

        // Any other use may first run on a later iteration, entered from the end of an earlier one, which may have
        // rebound the variable, so what that walk leaves joins the state on entry for the walk that reports them.
        Dictionary<string, bool> bodyStatus = new(disposedStatus);
        MergeAllPaths(bodyStatus, [bodyStatus, iterationStatus]);
        WalkLoopIteration(incrementors, body, context, reports ? node => !AnalyzerSymbolHelpers.RunsOnEveryIteration(node, body) : ReportNothing, semanticModel, bodyStatus, untrackableVariables, rules, handler, tracker);

        List<Dictionary<string, bool>> exitStatuses = [bodyStatus, .. tracker.TakeBreakStates(body.Parent!)];
        if (!bodyAlwaysRuns)
        {
            exitStatuses.Add(new Dictionary<string, bool>(disposedStatus));
        }

        MergeAllPaths(disposedStatus, exitStatuses);
        tracker.SaveLoopExit(entryKey, disposedStatus);
    }

    private static void WalkLoopIteration(
        IEnumerable<SyntaxNode> incrementors,
        StatementSyntax body,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        SemanticModel semanticModel,
        Dictionary<string, bool> iterationStatus,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        DisposalRules rules,
        DisposedUseHandler handler,
        StateWalkTracker tracker)
    {
        ProcessNode(body, context, reportDiagnostics, semanticModel, iterationStatus, untrackableVariables, rules, handler, tracker);

        // A continue goes on from the end of the body: to a for loop's incrementors, or a do…while loop's condition.
        MergeAllPaths(iterationStatus, [new Dictionary<string, bool>(iterationStatus), .. tracker.TakeContinueStates(body.Parent!)]);
        foreach (SyntaxNode incrementor in incrementors)
        {
            ProcessNode(incrementor, context, reportDiagnostics, semanticModel, iterationStatus, untrackableVariables, rules, handler, tracker);
        }
    }

    /// <summary>
    /// Sets each tracked variable's state after a branch: disposed only when every path disposed it, and no longer
    /// tracked when any path stopped tracking it.
    /// </summary>
    /// <param name="disposedStatus">The state at the branch point, updated in place.</param>
    /// <param name="pathStatuses">The state at the end of each path.</param>
    private static void MergeAllPaths(Dictionary<string, bool> disposedStatus, List<Dictionary<string, bool>> pathStatuses)
    {
        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(disposedStatus, pathStatuses);
        foreach (string variableName in disposedStatus.Keys.ToList())
        {
            disposedStatus[variableName] = pathStatuses.All(pathStatus => pathStatus[variableName]);
        }
    }

    /// <summary>
    /// Gets the parts of a for statement that run before its body is first entered: its declaration or
    /// initializers and its condition, which is to say every child except the body and the incrementors.
    /// </summary>
    /// <param name="forStatement">The for statement.</param>
    /// <returns>The nodes that run unconditionally.</returns>
    private static IEnumerable<SyntaxNode> GetForLoopPreamble(ForStatementSyntax forStatement)
    {
        return forStatement.ChildNodes().Where(child => child != forStatement.Statement && !forStatement.Incrementors.Contains(child));
    }

    private static void ProcessSwitchStatement(
        SwitchStatementSyntax switchStatement,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        SemanticModel semanticModel,
        Dictionary<string, bool> disposedStatus,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        DisposalRules rules,
        DisposedUseHandler handler,
        StateWalkTracker tracker)
    {
        // The governing expression executes unconditionally, before any section.
        ProcessNode(switchStatement.Expression, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);

        // As for if statements, a driver counts as disposed after the switch only when every path
        // through it disposed the driver. Without a default section, matching no section is one of them.
        List<Dictionary<string, bool>> sectionStatuses = [];
        if (!AnalyzerSymbolHelpers.HasDefaultSection(switchStatement))
        {
            sectionStatuses.Add(new Dictionary<string, bool>(disposedStatus));
        }

        foreach (SwitchSectionSyntax section in switchStatement.Sections)
        {
            Dictionary<string, bool> sectionStatus = new(disposedStatus);

            // A label's pattern may declare a variable, and its when clause runs code.
            foreach (SwitchLabelSyntax label in section.Labels)
            {
                ProcessNode(label, context, reportDiagnostics, semanticModel, sectionStatus, untrackableVariables, rules, handler, tracker);
            }

            foreach (StatementSyntax sectionStatement in section.Statements)
            {
                ProcessNode(sectionStatement, context, reportDiagnostics, semanticModel, sectionStatus, untrackableVariables, rules, handler, tracker);
            }

            sectionStatuses.Add(sectionStatus);
        }

        // A break is a way out of the switch from wherever in a section it is written.
        sectionStatuses.AddRange(tracker.TakeBreakStates(switchStatement));
        MergeAllPaths(disposedStatus, sectionStatuses);
    }

    private static void ProcessTryStatement(
        TryStatementSyntax tryStatement,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        SemanticModel semanticModel,
        Dictionary<string, bool> disposedStatus,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        DisposalRules rules,
        DisposedUseHandler handler,
        StateWalkTracker tracker)
    {
        Dictionary<string, bool> entryStatus = new(disposedStatus);
        Dictionary<string, bool> tryStatus = new(disposedStatus);
        ProcessNode(tryStatement.Block, context, reportDiagnostics, semanticModel, tryStatus, untrackableVariables, rules, handler, tracker);

        // A catch clause (or a finally block) may begin executing after any prefix of the try block has
        // run, so inside one a driver counts as disposed only when every partial execution of the try
        // leaves it disposed: it was disposed at entry and the try cannot have replaced it with a fresh
        // driver. A DisposeAsync inside the try may not have run yet, so it cannot raise the state here,
        // and an assignment inside the try may have run, so it lowers it.
        Dictionary<string, bool> certainlyDisposedStatus = [];
        foreach (string driverName in entryStatus.Keys)
        {
            certainlyDisposedStatus[driverName] = entryStatus[driverName]
                && !AnalyzerSymbolHelpers.ContainsRebinding(tryStatement.Block, driverName);
        }

        // The try block and each catch clause are the ways the statement can complete normally, and after it a
        // driver counts as disposed only when every one of them leaves it disposed, matching how the if and
        // switch merges treat mutually exclusive branches.
        List<Dictionary<string, bool>> completionStatuses = [tryStatus];
        foreach (CatchClauseSyntax catchClause in tryStatement.Catches)
        {
            Dictionary<string, bool> catchStatus = new(certainlyDisposedStatus);
            if (catchClause.Filter is not null)
            {
                ProcessNode(catchClause.Filter.FilterExpression, context, reportDiagnostics, semanticModel, catchStatus, untrackableVariables, rules, handler, tracker);
            }

            ProcessNode(catchClause.Block, context, reportDiagnostics, semanticModel, catchStatus, untrackableVariables, rules, handler, tracker);
            completionStatuses.Add(catchStatus);
        }

        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(disposedStatus, completionStatuses);
        foreach (string driverName in disposedStatus.Keys.ToList())
        {
            disposedStatus[driverName] = completionStatuses.All(completionStatus => completionStatus[driverName]);
        }

        // A finally block runs on every way out of the statement. The code in it is judged against a state that
        // allows for all of them: the try block or a catch clause completing, or an exception from any point in
        // the try. Only normal completion reaches the code after the statement, though, so the block is walked a
        // second time, from the completion state and without reporting, to find what it leaves there: a DisposeAsync
        // in a finally certainly leaves the driver disposed for the code that follows.
        if (tryStatement.Finally is not null)
        {
            Dictionary<string, bool> finallyEntryStatus = [];
            foreach (string driverName in disposedStatus.Keys)
            {
                finallyEntryStatus[driverName] = disposedStatus[driverName] && certainlyDisposedStatus[driverName];
            }

            ProcessNode(tryStatement.Finally.Block, context, reportDiagnostics, semanticModel, finallyEntryStatus, untrackableVariables, rules, handler, tracker);
            ProcessNode(tryStatement.Finally.Block, context, ReportNothing, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);

            // A break or a continue that leaves the statement runs the finally block on its way.
            foreach (Dictionary<string, bool> jumpStatus in tracker.GetStatesOfJumpsLeaving(tryStatement))
            {
                ProcessNode(tryStatement.Finally.Block, context, ReportNothing, semanticModel, jumpStatus, untrackableVariables, rules, handler, tracker);
            }
        }
    }

    private static void ProcessUsingStatement(
        UsingStatementSyntax usingStatement,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        SemanticModel semanticModel,
        Dictionary<string, bool> disposedStatus,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        DisposalRules rules,
        DisposedUseHandler handler,
        StateWalkTracker tracker)
    {
        // A classic using statement disposes its resource when the body finishes, so the body is walked
        // against the state as it stands and the disposal is applied afterwards.
        foreach (SyntaxNode resource in GetUsingResources(usingStatement))
        {
            ProcessNode(resource, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
        }

        ProcessNode(usingStatement.Statement, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);

        // A using statement without a declaration has an expression.
        IEnumerable<ExpressionSyntax> resources = usingStatement.Declaration is null ? [usingStatement.Expression!] : GetInitializers(usingStatement.Declaration);
        MarkResourcesDisposed(resources, [usingStatement.Statement], disposedStatus);
    }

    private static bool HoldsUsingDeclaration(SyntaxNode node)
    {
        return node is BlockSyntax block && block.Statements.Any(IsUsingDeclaration);
    }

    private static bool IsUsingDeclaration(StatementSyntax statement)
    {
        return statement is LocalDeclarationStatementSyntax declaration && declaration.UsingKeyword.IsKind(SyntaxKind.UsingKeyword);
    }

    private static void ProcessBlockWithUsingDeclarations(
        BlockSyntax block,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        SemanticModel semanticModel,
        Dictionary<string, bool> disposedStatus,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        DisposalRules rules,
        DisposedUseHandler handler,
        StateWalkTracker tracker)
    {
        foreach (StatementSyntax statement in block.Statements)
        {
            ProcessNode(statement, context, reportDiagnostics, semanticModel, disposedStatus, untrackableVariables, rules, handler, tracker);
        }

        // A using declaration disposes its resource when the block it stands in finishes. The block a member consists of
        // is not walked as one, since nothing follows it.
        foreach (LocalDeclarationStatementSyntax declaration in block.Statements.OfType<LocalDeclarationStatementSyntax>().Where(IsUsingDeclaration))
        {
            MarkResourcesDisposed(GetInitializers(declaration.Declaration), block.Statements.Where(statement => statement.SpanStart > declaration.SpanStart), disposedStatus);
        }
    }

    private static IEnumerable<ExpressionSyntax> GetInitializers(VariableDeclarationSyntax declaration)
    {
        return declaration.Variables.Select(variable => variable.Initializer).OfType<EqualsValueClauseSyntax>().Select(initializer => initializer.Value);
    }

    /// <summary>
    /// Marks each variable whose instance a <c>using</c> has disposed: one declared before it, as in
    /// <c>await using (driver)</c>, <c>await using (driver = ...)</c> or either of them with <c>ConfigureAwait</c>.
    /// </summary>
    /// <param name="resources">The resources of the <c>using</c>.</param>
    /// <param name="scope">The statements that run before the disposal; a variable they give another instance is not marked.</param>
    /// <param name="disposedStatus">The state after those statements, updated in place.</param>
    /// <remarks>
    /// A variable the <c>using</c> declares itself goes out of scope with the disposal, so it needs no mark.
    /// </remarks>
    private static void MarkResourcesDisposed(IEnumerable<ExpressionSyntax> resources, IEnumerable<StatementSyntax> scope, Dictionary<string, bool> disposedStatus)
    {
        foreach (ExpressionSyntax resourceExpression in resources)
        {
            ExpressionSyntax resource = AnalyzerSymbolHelpers.Unwrap(AnalyzerSymbolHelpers.UnwrapConfigureAwait(resourceExpression));
            if ((resource is AssignmentExpressionSyntax assignment ? assignment.Left : resource) is IdentifierNameSyntax resourceIdentifier &&
                disposedStatus.ContainsKey(resourceIdentifier.Identifier.ValueText) &&
                !scope.Any(statement => AnalyzerSymbolHelpers.ContainsRebinding(statement, resourceIdentifier.Identifier.ValueText)))
            {
                disposedStatus[resourceIdentifier.Identifier.ValueText] = true;
            }
        }
    }

    /// <summary>
    /// Gets the header of a using statement, its declaration or its expression, which runs before the body.
    /// </summary>
    /// <param name="usingStatement">The using statement.</param>
    /// <returns>Every child except the body.</returns>
    private static IEnumerable<SyntaxNode> GetUsingResources(UsingStatementSyntax usingStatement)
    {
        return usingStatement.ChildNodes().Where(child => child != usingStatement.Statement);
    }

    private static void CheckAssignment(AssignmentExpressionSyntax assignment, Dictionary<string, bool> disposedStatus)
    {
        // Rebinding the variable makes it name a different driver, so whatever was disposed before is no
        // longer what the name refers to. The new driver's own state is unknown unless it is constructed
        // here, and treating it as not disposed is the conservative choice either way: this rule reports
        // only certain misuse.
        foreach (IdentifierNameSyntax target in AnalyzerSymbolHelpers.GetAssignedIdentifiers(assignment))
        {
            if (disposedStatus.ContainsKey(target.Identifier.ValueText))
            {
                disposedStatus[target.Identifier.ValueText] = false;
            }
        }
    }

    private static void CheckInvocation(
        InvocationExpressionSyntax invocation,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        SemanticModel semanticModel,
        Dictionary<string, bool> disposedStatus,
        DisposalRules rules,
        DisposedUseHandler handler)
    {
        // Nothing to report until a driver variable is being tracked; skip the expensive semantic bind
        // for every invocation seen before the first driver is declared.
        if (disposedStatus.Count == 0)
        {
            return;
        }

        // Resolve the receiver before binding the invocation. The receiver walk starts from syntax and
        // gives up on anything that is not a one- or two-deep chain rooted in an identifier, so most of
        // the invocations in a file never reach a bind at all; binding first paid for every one of them.
        string? variableName = rules.ResolveReceiverName(invocation, context.Node, semanticModel, out bool isDirectCall);
        if (variableName is null || !disposedStatus.ContainsKey(variableName))
        {
            return;
        }

        // A late-bound (dynamic) invocation resolves to no symbol at all, so there is nothing to classify.
        if (semanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol methodSymbol)
        {
            return;
        }

        // Disposal is recognized by its receiver being the driver itself, not by the type declaring DisposeAsync: a
        // call through a cast, `((IAsyncDisposable)driver).DisposeAsync()`, binds to IAsyncDisposable's member but
        // disposes the same driver.
        if (isDirectCall && rules.DisposalMethodNames.Contains(methodSymbol.Name) && AnalyzerSymbolHelpers.IsLibraryOperation(methodSymbol))
        {
            disposedStatus[variableName] = true;
            return;
        }

        if (reportDiagnostics(invocation)
            && disposedStatus[variableName]
            && rules.ThrowsAfterDisposal(methodSymbol)
            && !IsImplementedByConstructedType(variableName, methodSymbol, context.Node, semanticModel))
        {
            handler(invocation, methodSymbol, variableName);
        }
    }

    /// <summary>
    /// Determines whether the variable is ever assigned an instance whose implementation of the method is not the
    /// library's: an override, or a consumer's implementation of a library interface. Neither need reach the library's
    /// disposal guard.
    /// </summary>
    /// <param name="variableName">The variable the call is made through.</param>
    /// <param name="method">The method the call binds to.</param>
    /// <param name="body">The member body being walked.</param>
    /// <param name="semanticModel">The semantic model for the member.</param>
    /// <returns><see langword="true"/> if a constructed type implements the method itself; otherwise <see langword="false"/>.</returns>
    private static bool IsImplementedByConstructedType(string variableName, IMethodSymbol method, SyntaxNode body, SemanticModel semanticModel)
    {
        IEnumerable<ExpressionSyntax> assignedValues = AnalyzerSymbolHelpers.GetBodyDescendantNodes(body)
            .Select(node => node switch
            {
                VariableDeclaratorSyntax declarator when declarator.Identifier.ValueText == variableName => declarator.Initializer?.Value,
                AssignmentExpressionSyntax { Left: IdentifierNameSyntax target } assignment when target.Identifier.ValueText == variableName => assignment.Right,
                _ => null,
            })
            .OfType<BaseObjectCreationExpressionSyntax>();

        foreach (ExpressionSyntax value in assignedValues)
        {
            ITypeSymbol constructedType = semanticModel.GetTypeInfo(value).Type!;
            IMethodSymbol? implementation = method.ContainingType.TypeKind == TypeKind.Interface
                ? constructedType.FindImplementationForInterfaceMember(method.OriginalDefinition) as IMethodSymbol
                : FindOverride(constructedType, method);
            if (implementation is not null && !AnalyzerSymbolHelpers.IsInWebDriverBiDiNamespace(implementation.ContainingType))
            {
                return true;
            }
        }

        return false;
    }

    private static IMethodSymbol? FindOverride(ITypeSymbol type, IMethodSymbol method)
    {
        for (ITypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            foreach (IMethodSymbol member in current.GetMembers(method.Name).OfType<IMethodSymbol>())
            {
                for (IMethodSymbol? overridden = member.OverriddenMethod; overridden is not null; overridden = overridden.OverriddenMethod)
                {
                    if (SymbolEqualityComparer.Default.Equals(overridden.OriginalDefinition, method.OriginalDefinition))
                    {
                        return member;
                    }
                }
            }
        }

        return null;
    }
}
