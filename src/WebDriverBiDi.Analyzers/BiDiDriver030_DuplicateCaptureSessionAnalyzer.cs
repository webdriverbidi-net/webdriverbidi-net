// <copyright file="BiDiDriver030_DuplicateCaptureSessionAnalyzer.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Analyzer that detects a second <c>StartCapturingTasks()</c> call on an
/// <c>EventObserver&lt;T&gt;</c> whose capture session is already active.
/// </summary>
/// <remarks>
/// An observer permits one capture session at a time; starting a second throws
/// <c>WebDriverBiDiException</c>. This is the companion of BIDI020, which reports the opposite
/// mistake — reading captured tasks with no session started.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver030_DuplicateCaptureSessionAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI030";

    private const string Category = "Usage";

    private static readonly LocalizableString Title = "Capture session already started";

    private static readonly LocalizableString MessageFormat = "'StartCapturingTasks()' is called on '{0}', which already has an active capture session. Call 'StopCapturingTasks()' first, or read the captured tasks.";

    private static readonly LocalizableString Description = "An EventObserver allows only one capture session at a time. Calling StartCapturingTasks() while a session is already active throws WebDriverBiDiException at runtime. End the session with StopCapturingTasks(), or let a completed WaitForCapturedTasksAsync or WaitForCapturedTasksCompleteAsync end it, before starting another.";

    private static readonly Func<SyntaxNode, bool> ReportEverything = node => true;

    private static readonly Func<SyntaxNode, bool> ReportNothing = node => false;

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi030");

    // Every method that opens or may end a session: a wait that collects its batch ends it, and disposal ends it.
    private static readonly string[] CaptureSessionMethodNames = ["StartCapturingTasks", "StopCapturingTasks", "WaitForCapturedTasksAsync", "WaitForCapturedTasksCompleteAsync", "Dispose", "DisposeAsync"];

    private static readonly string[] SessionEndingMethodNames = ["StopCapturingTasks", "WaitForCapturedTasksAsync", "WaitForCapturedTasksCompleteAsync", "Dispose", "DisposeAsync"];

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeMethodBody, AnalyzerSymbolHelpers.ExecutableBodyKinds);
    }

    private static void AnalyzeMethodBody(SyntaxNodeAnalysisContext context)
    {
        // A member that never names StartCapturingTasks cannot produce this diagnostic, and the test
        // costs a token scan rather than a bind per local declaration.
        if (!AnalyzerSymbolHelpers.ContainsIdentifier(context.Node, "StartCapturingTasks"))
        {
            return;
        }

        // Tracks, for each local EventObserver<T> variable, whether a capture session is certainly
        // active at the current point of the walk. Only locally-declared variables are tracked.
        Dictionary<string, bool> capturingState = [];

        // An observer this member hands to other code, or one a nested function opens or closes a
        // session on, may have a session this walk cannot see, so it is never tracked and never
        // reported on. The variables are collected up front because the other code may run before or
        // after the StartCapturingTasks textually.
        // Deferred, because both walks cover the whole body and only an observer declaration ever asks
        // for the result. A member that declares none never pays for them.
        Lazy<HashSet<ISymbol?>> untrackableVariables = new(() =>
        {
            HashSet<ISymbol?> variables = AnalyzerSymbolHelpers.FindObserversHandedToOtherCode(context.Node, context.SemanticModel);
            variables.UnionWith(AnalyzerSymbolHelpers.FindVariablesChangedInsideNestedFunctions(context.Node, context.SemanticModel, CaptureSessionMethodNames));
            return variables;
        });

        StateWalkTracker tracker = new(context.Node);
        foreach (StatementSyntax statement in AnalyzerSymbolHelpers.GetTopLevelStatements(context.Node))
        {
            ProcessNode(statement, context, reportDiagnostics: ReportEverything, capturingState, untrackableVariables, tracker);
        }
    }

    private static void TrackObserverDeclarations(
        VariableDeclarationSyntax declaration,
        SemanticModel semanticModel,
        Dictionary<string, bool> capturingState,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        StateWalkTracker tracker)
    {
        foreach (VariableDeclaratorSyntax variable in declaration.Variables)
        {
            // A sibling scope may have declared a variable of the same name, whose state does not apply.
            capturingState.Remove(variable.Identifier.ValueText);

            // The type test comes first so that the escape walks are forced only by a declaration that
            // is actually an observer, rather than by any local the member happens to declare. A declaration
            // still being typed may have no symbol.
            if (semanticModel.GetDeclaredSymbol(variable) is not ILocalSymbol localSymbol
                || !AnalyzerSymbolHelpers.IsLibraryTypeNamed(localSymbol.Type, "EventObserver"))
            {
                continue;
            }

            if (!untrackableVariables.Value.Contains(localSymbol) && !tracker.ContainsGoto)
            {
                capturingState[variable.Identifier.ValueText] = false;
            }
        }
    }

    private static void ProcessNode(
        SyntaxNode node,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        Dictionary<string, bool> capturingState,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        StateWalkTracker tracker)
    {
        // Walk the node's descendants in document order, checking each invocation against the tracked
        // capturing state. The walk does not descend into the bodies of nested functions: their code
        // runs when the delegate is invoked, not at its textual position. It also stops at if, switch, try,
        // using and loop statements — including one that is itself the root, which the barrier yields without
        // descending into — and processes them recursively below with a forked copy of the state for each
        // path through the statement.
        foreach (SyntaxNode descendant in node.DescendantNodesAndSelf(descendIntoChildren: child =>
            AnalyzerSymbolHelpers.DoesNotBeginNestedFunction(child) &&
            child is not IfStatementSyntax &&
            child is not SwitchStatementSyntax &&
            child is not TryStatementSyntax &&
            child is not ForStatementSyntax &&
            child is not CommonForEachStatementSyntax &&
            child is not WhileStatementSyntax &&
            child is not DoStatementSyntax &&
            child is not UsingStatementSyntax))
        {
            if (descendant is IfStatementSyntax ifStatement)
            {
                ProcessIfStatement(ifStatement, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is ForStatementSyntax forStatement)
            {
                ProcessLoop(GetForLoopPreamble(forStatement), forStatement.Incrementors, forStatement.Statement, bodyAlwaysRuns: false, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is CommonForEachStatementSyntax forEachStatement)
            {
                AnalyzerSymbolHelpers.ForgetForEachVariables(forEachStatement, capturingState);
                ProcessLoop([forEachStatement.Expression], [], forEachStatement.Statement, bodyAlwaysRuns: false, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is WhileStatementSyntax whileStatement)
            {
                ProcessLoop([whileStatement.Condition], [], whileStatement.Statement, bodyAlwaysRuns: false, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is DoStatementSyntax doStatement)
            {
                ProcessLoop([], [doStatement.Condition], doStatement.Statement, bodyAlwaysRuns: true, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is SwitchStatementSyntax switchStatement)
            {
                ProcessSwitchStatement(switchStatement, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is TryStatementSyntax tryStatement)
            {
                ProcessTryStatement(tryStatement, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is UsingStatementSyntax usingStatement)
            {
                ProcessUsingStatement(usingStatement, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is VariableDeclarationSyntax declaration)
            {
                TrackObserverDeclarations(declaration, context.SemanticModel, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is AssignmentExpressionSyntax assignment)
            {
                TrackObserverReassignment(assignment, capturingState);
            }
            else if (descendant is SingleVariableDesignationSyntax designation)
            {
                // A pattern, out-variable or deconstruction can reuse a sibling scope's name.
                capturingState.Remove(designation.Identifier.ValueText);
            }
            else if (descendant is InvocationExpressionSyntax invocation)
            {
                CheckInvocation(invocation, context, reportDiagnostics, capturingState);
            }
            else if (descendant is BreakStatementSyntax or ContinueStatementSyntax)
            {
                tracker.RecordJump((StatementSyntax)descendant, capturingState);
            }
        }
    }

    private static void ProcessUsingStatement(
        UsingStatementSyntax usingStatement,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        Dictionary<string, bool> capturingState,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        StateWalkTracker tracker)
    {
        foreach (SyntaxNode child in usingStatement.ChildNodes())
        {
            ProcessNode(child, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
        }

        // The statement disposes its resource once the body, its last child, has finished, which ends the session. An
        // observer that the body replaced is no longer tracked.
        foreach (string observerName in GetDisposedVariables(usingStatement).Where(capturingState.ContainsKey))
        {
            capturingState[observerName] = false;
        }
    }

    // The variables named by a using statement over an expression, whether `observer` or `observer.ConfigureAwait(false)`.
    private static IEnumerable<string> GetDisposedVariables(UsingStatementSyntax usingStatement)
    {
        return usingStatement.ChildNodes()
            .OfType<ExpressionSyntax>()
            .SelectMany(resource => resource.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
            .Select(identifier => identifier.Identifier.ValueText);
    }

    private static void ProcessIfStatement(
        IfStatementSyntax ifStatement,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        Dictionary<string, bool> capturingState,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        StateWalkTracker tracker)
    {
        // The branches are mutually exclusive, so each is walked against its own copy of the state at the point where its
        // condition holds. A condition is evaluated only when every one before it was false.
        IReadOnlyCollection<IfStatementSyntax> chain = AnalyzerSymbolHelpers.GetElseIfChain(ifStatement);
        List<Dictionary<string, bool>> branchStates = [];
        Dictionary<string, bool> elseState = new(capturingState);
        foreach (IfStatementSyntax current in chain)
        {
            ProcessNode(current.Condition, context, reportDiagnostics, elseState, untrackableVariables, tracker);

            Dictionary<string, bool> thenState = new(elseState);
            ProcessNode(current.Statement, context, reportDiagnostics, thenState, untrackableVariables, tracker);
            branchStates.Add(thenState);
        }

        if (chain.Last().Else is { } elseClause)
        {
            ProcessNode(elseClause.Statement, context, reportDiagnostics, elseState, untrackableVariables, tracker);
        }

        branchStates.Add(elseState);

        // After the branch an observer counts as capturing only when every path through the branch
        // leaves a session active. This is the mirror image of the merge in BIDI020, and the polarity
        // follows from what is reported: a second start is a mistake only when a session is certainly
        // active already, so a conditional start must not condemn a later one.
        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(capturingState, branchStates);
        foreach (string observerName in capturingState.Keys.ToList())
        {
            capturingState[observerName] = branchStates.All(branchState => branchState[observerName]);
        }
    }

    private static void ProcessTryStatement(
        TryStatementSyntax tryStatement,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        Dictionary<string, bool> capturingState,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        StateWalkTracker tracker)
    {
        Dictionary<string, bool> tryState = new(capturingState);
        ProcessNode(tryStatement.Block, context, reportDiagnostics, tryState, untrackableVariables, tracker);

        // A catch clause may begin after any prefix of the try block has run, so inside one a session counts
        // as certainly active only when every partial execution of the try leaves it active: the conjunction
        // of the state at try entry and the state after the whole try block. A StartCapturingTasks in the try
        // may not have run yet, and a call that ends the session may already have run, a wait among them: one
        // that ends the session and then rethrows a handler's exception enters the catch. This is the mirror
        // image of the same walk in BIDI020, as the if merge is.
        Dictionary<string, bool> partialTryState = [];
        foreach (string observerName in capturingState.Keys)
        {
            bool everNotCapturing = SessionEndingMethodNames.Any(methodName => AnalyzerSymbolHelpers.ContainsCallOnVariable(tryStatement.Block, observerName, methodName))
                || tryStatement.Block.DescendantNodes().OfType<UsingStatementSyntax>().Any(usingStatement => GetDisposedVariables(usingStatement).Contains(observerName))
                || AnalyzerSymbolHelpers.ContainsRebinding(tryStatement.Block, observerName);
            partialTryState[observerName] = capturingState[observerName] && !everNotCapturing;
        }

        // The try block and each catch clause are the ways the statement can complete normally, and after it a
        // session counts as certainly active only when every one of them leaves it active.
        List<Dictionary<string, bool>> completionStates = [tryState];
        foreach (CatchClauseSyntax catchClause in tryStatement.Catches)
        {
            Dictionary<string, bool> catchState = new(partialTryState);
            if (catchClause.Filter is not null)
            {
                ProcessNode(catchClause.Filter.FilterExpression, context, reportDiagnostics, catchState, untrackableVariables, tracker);
            }

            ProcessNode(catchClause.Block, context, reportDiagnostics, catchState, untrackableVariables, tracker);
            completionStates.Add(catchState);
        }

        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(capturingState, completionStates);
        foreach (string observerName in capturingState.Keys.ToList())
        {
            capturingState[observerName] = completionStates.All(completionState => completionState[observerName]);
        }

        // A finally block runs on every way out of the statement. The code in it is judged against a state that
        // allows for all of them: the try block or a catch clause completing, or an exception from any point in
        // the try. Only normal completion reaches the code after the statement, though, so the block is walked a
        // second time, from the completion state and without reporting, to find what it leaves there: a
        // StartCapturingTasks in a finally certainly opens a session for the code that follows.
        if (tryStatement.Finally is not null)
        {
            Dictionary<string, bool> finallyEntryState = [];
            foreach (string observerName in capturingState.Keys)
            {
                finallyEntryState[observerName] = capturingState[observerName] && partialTryState[observerName];
            }

            ProcessNode(tryStatement.Finally.Block, context, reportDiagnostics, finallyEntryState, untrackableVariables, tracker);
            ProcessNode(tryStatement.Finally.Block, context, reportDiagnostics: ReportNothing, capturingState, untrackableVariables, tracker);

            // A break or a continue that leaves the statement runs the finally block on its way.
            foreach (Dictionary<string, bool> jumpState in tracker.GetStatesOfJumpsLeaving(tryStatement))
            {
                ProcessNode(tryStatement.Finally.Block, context, reportDiagnostics: ReportNothing, jumpState, untrackableVariables, tracker);
            }
        }
    }

    private static void ProcessLoop(
        IEnumerable<SyntaxNode> preamble,
        IEnumerable<SyntaxNode> afterBody,
        StatementSyntax body,
        bool bodyAlwaysRuns,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        Dictionary<string, bool> capturingState,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        StateWalkTracker tracker)
    {
        // A for loop's declaration or initializers, a foreach loop's collection expression, and the
        // loop condition all run before the first test of the condition, so they are walked against the
        // state as it stands. The body of a for, foreach or while loop may never run — a false condition at
        // once, an empty collection — so it (and a for loop's incrementors, which run only after it) is walked
        // as one path and the state at loop entry kept as the other, exactly as an if statement without an
        // else is: a StartCapturingTasks inside the loop does not make a session certainly active after it.
        // A do…while body runs at least once, and its condition after it. A continue goes on from the end of
        // the body, to a for loop's incrementors or a do…while loop's condition, and a break is another way out.
        foreach (SyntaxNode node in preamble)
        {
            ProcessNode(node, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
        }

        // With nothing tracked coming in, an observer the body declares is declared afresh on every iteration, so one
        // walk finds everything the two below would.
        if (capturingState.Count == 0)
        {
            WalkLoopIteration(afterBody, body, context, reportDiagnostics, [], untrackableVariables, tracker);
            tracker.TakeBreakStates(body.Parent!);
            return;
        }

        // The loop is a branch of any loop around it, so either everything in it is reported or nothing is. What it
        // leaves when nothing is depends only on the state it is entered with, so it is walked once for each such state,
        // which keeps nested loops linear.
        bool reports = reportDiagnostics(body);
        string entryKey = StateWalkTracker.GetLoopEntryKey(body, capturingState);
        if (!reports && tracker.TryRestoreLoopExit(entryKey, capturingState))
        {
            return;
        }

        // A start that runs on every iteration runs on the first, from the state on entry, and if it throws there no
        // later iteration is reached, so it is judged against that state alone.
        Dictionary<string, bool> iterationState = new(capturingState);
        WalkLoopIteration(afterBody, body, context, reports ? node => AnalyzerSymbolHelpers.RunsOnEveryIteration(node, body) : ReportNothing, iterationState, untrackableVariables, tracker);

        // Any other start may first run on a later iteration, entered from the end of an earlier one, so what that walk
        // leaves joins the state on entry for the walk that reports them.
        Dictionary<string, bool> bodyState = new(capturingState);
        MergeAllPaths(bodyState, [bodyState, iterationState]);
        WalkLoopIteration(afterBody, body, context, reports ? node => !AnalyzerSymbolHelpers.RunsOnEveryIteration(node, body) : ReportNothing, bodyState, untrackableVariables, tracker);

        List<Dictionary<string, bool>> exitStates = [bodyState, .. tracker.TakeBreakStates(body.Parent!)];
        if (!bodyAlwaysRuns)
        {
            exitStates.Add(new Dictionary<string, bool>(capturingState));
        }

        MergeAllPaths(capturingState, exitStates);
        tracker.SaveLoopExit(entryKey, capturingState);
    }

    private static void WalkLoopIteration(
        IEnumerable<SyntaxNode> afterBody,
        StatementSyntax body,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        Dictionary<string, bool> iterationState,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        StateWalkTracker tracker)
    {
        ProcessNode(body, context, reportDiagnostics, iterationState, untrackableVariables, tracker);
        MergeAllPaths(iterationState, [iterationState, .. tracker.TakeContinueStates(body.Parent!)]);
        foreach (SyntaxNode node in afterBody)
        {
            ProcessNode(node, context, reportDiagnostics, iterationState, untrackableVariables, tracker);
        }
    }

    private static void MergeAllPaths(Dictionary<string, bool> capturingState, List<Dictionary<string, bool>> pathStates)
    {
        // A session is certainly active after a join only when every path leaves it active.
        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(capturingState, pathStates);
        foreach (string observerName in capturingState.Keys.ToList())
        {
            capturingState[observerName] = pathStates.All(pathState => pathState[observerName]);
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
        Dictionary<string, bool> capturingState,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        StateWalkTracker tracker)
    {
        // The governing expression executes unconditionally, before any section.
        ProcessNode(switchStatement.Expression, context, reportDiagnostics, capturingState, untrackableVariables, tracker);

        List<Dictionary<string, bool>> sectionStates = [];
        foreach (SwitchSectionSyntax section in switchStatement.Sections)
        {
            Dictionary<string, bool> sectionState = new(capturingState);

            // A label's pattern may declare a variable, and its when clause runs code.
            foreach (SwitchLabelSyntax label in section.Labels)
            {
                ProcessNode(label, context, reportDiagnostics, sectionState, untrackableVariables, tracker);
            }

            foreach (StatementSyntax sectionStatement in section.Statements)
            {
                ProcessNode(sectionStatement, context, reportDiagnostics, sectionState, untrackableVariables, tracker);
            }

            sectionStates.Add(sectionState);
        }

        // As for if statements, an observer counts as capturing after the switch only when every path through it
        // leaves a session active. Without a default section, matching no section is one of those paths.
        if (!AnalyzerSymbolHelpers.HasDefaultSection(switchStatement))
        {
            sectionStates.Add(new Dictionary<string, bool>(capturingState));
        }

        // A break is a way out of the switch from wherever in a section it is written.
        sectionStates.AddRange(tracker.TakeBreakStates(switchStatement));
        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(capturingState, sectionStates);
        foreach (string observerName in capturingState.Keys.ToList())
        {
            capturingState[observerName] = sectionStates.All(sectionState => sectionState[observerName]);
        }
    }

    private static void TrackObserverReassignment(AssignmentExpressionSyntax assignment, Dictionary<string, bool> capturingState)
    {
        // Rebinding the variable makes it name a different observer, so the session the old one had no
        // longer belongs to the name. The new observer's session is unknown unless it is created here, and
        // unknown is enough: a start after the assignment is no longer certain to be a duplicate, and this
        // rule reports only certain misuse.
        foreach (IdentifierNameSyntax target in AnalyzerSymbolHelpers.GetAssignedIdentifiers(assignment))
        {
            if (capturingState.ContainsKey(target.Identifier.ValueText))
            {
                capturingState[target.Identifier.ValueText] = false;
            }
        }
    }

    private static void CheckInvocation(
        InvocationExpressionSyntax invocation,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        Dictionary<string, bool> capturingState)
    {
        // The receiver may be wrapped: observer!.StopCapturingTasks() or observer?.StopCapturingTasks().
        string? methodName = invocation.Expression switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText,
            MemberBindingExpressionSyntax memberBinding => memberBinding.Name.Identifier.ValueText,
            _ => null,
        };

        if (methodName != "StartCapturingTasks" && !SessionEndingMethodNames.Contains(methodName))
        {
            return;
        }

        IdentifierNameSyntax? receiverIdentifier = AnalyzerSymbolHelpers.GetMemberChainRoot(invocation.Expression, out int memberDepth);
        if (receiverIdentifier is null || memberDepth != 1 || !capturingState.ContainsKey(receiverIdentifier.Identifier.ValueText))
        {
            return;
        }

        // State is keyed by name, and once a local's scope ends the name can bind to a field.
        if (context.SemanticModel.GetSymbolInfo(receiverIdentifier).Symbol is not ILocalSymbol)
        {
            return;
        }

        string receiverName = receiverIdentifier.Identifier.ValueText;
        if (methodName == "StartCapturingTasks")
        {
            if (reportDiagnostics(invocation) && capturingState[receiverName])
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation(), receiverName));
            }

            capturingState[receiverName] = true;
            return;
        }

        // A stop or a disposal ends the session. A wait that collects its full batch ends it too, and one that times
        // out leaves it open; which happened is a runtime outcome, so the session is no longer certainly active.
        capturingState[receiverName] = false;
    }
}
