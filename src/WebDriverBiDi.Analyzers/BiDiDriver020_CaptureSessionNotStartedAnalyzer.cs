// <copyright file="BiDiDriver020_CaptureSessionNotStartedAnalyzer.cs" company="WebDriverBiDi.NET Committers">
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
/// Analyzer that detects <see cref="EventObserver{T}.WaitForCapturedTasksAsync"/> or
/// <see cref="EventObserver{T}.WaitForCapturedTasksCompleteAsync"/> calls on an observer that has no
/// active capture session (i.e., <see cref="EventObserver{T}.StartCapturingTasks"/> was not called
/// first in the same method).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver020_CaptureSessionNotStartedAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI020";

    private const string Category = "Usage";

    private static readonly LocalizableString Title = "Capture session not started";

    private static readonly LocalizableString MessageFormat = "'{0}' is called on '{1}' but no capture session is active. Call 'StartCapturingTasks()' before calling '{0}'.";

    private static readonly LocalizableString Description = "WaitForCapturedTasksAsync and WaitForCapturedTasksCompleteAsync require an active capture session. Call StartCapturingTasks() before invoking these methods; calling them without an active session throws InvalidOperationException at runtime.";

    private static readonly Func<SyntaxNode, bool> ReportEverything = node => true;

    private static readonly Func<SyntaxNode, bool> ReportNothing = node => false;

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi020");

    private static readonly string[] CaptureSessionMethodNames = ["StartCapturingTasks", "StopCapturingTasks"];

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
        // A member that names neither wait cannot produce this diagnostic, and the test costs a token scan.
        if (!AnalyzerSymbolHelpers.ContainsIdentifier(context.Node, "WaitForCapturedTasksAsync")
            && !AnalyzerSymbolHelpers.ContainsIdentifier(context.Node, "WaitForCapturedTasksCompleteAsync"))
        {
            return;
        }

        // Track whether StartCapturingTasks has been seen for each local EventObserver<T> variable.
        // Only locally-declared variables are tracked; parameter-passed observers are not.
        Dictionary<string, bool> capturingState = [];

        // An observer this member hands to other code, or one a nested function opens or closes a
        // session on, may have a session this walk cannot see. Its capturing state is therefore
        // unknown from the outset, so it is never tracked and never reported on. Collecting the variables
        // up front, rather than at the point of escape, is what the Error severity of this rule
        // demands: the other code may run before or after the wait textually, and a wrong Error on
        // correct code is worse than a missed report.
        // Deferred, because both walks cover the whole body and only an observer declaration ever asks
        // for the result. A member that declares none never pays for them.
        Lazy<HashSet<ISymbol?>> untrackableVariables = new(() =>
        {
            HashSet<ISymbol?> variables = AnalyzerSymbolHelpers.FindObserversHandedToOtherCode(context.Node, context.SemanticModel);
            variables.UnionWith(AnalyzerSymbolHelpers.FindVariablesChangedInsideNestedFunctions(context.Node, context.SemanticModel, CaptureSessionMethodNames));
            return variables;
        });

        StateWalkTracker tracker = new(context.Node);
        foreach (StatementSyntax statement in tracker.GetStatementsToWalk())
        {
            // ProcessNode registers observer declarations and checks observer method calls,
            // wherever in the statement's subtree they appear.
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

            // Track only an observer this walk can reason about from its first statement: one the
            // declaration itself obtains from AddObserver. An observer handed over by something the
            // walk cannot see into -- a factory or helper that may already have opened a capture
            // session -- would otherwise start out recorded as not capturing, and its first
            // WaitForCapturedTasksAsync would be reported although the session is open. The handle
            // this returns is already known to be an EventObserver, so the local's own type needs no
            // separate test. This shape test comes first so that the escape walks are forced only by
            // a declaration that is actually an observer.
            if (variable.Initializer is null || !IsNewObserver(variable.Initializer.Value, semanticModel))
            {
                continue;
            }

            if (untrackableVariables.Value.Contains(semanticModel.GetDeclaredSymbol(variable)))
            {
                continue;
            }

            capturingState[variable.Identifier.ValueText] = false;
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
        // Walk the node's descendants in document order, checking each invocation against the
        // tracked capturing state. The walk does not descend into the bodies of nested
        // functions (lambdas, anonymous methods, local functions): their code runs when the
        // delegate is invoked, not at its textual position, so a call there must not be
        // judged against the capturing state at that position. It also stops at if, switch,
        // try, for, foreach and while statements — including one that is itself the root, which
        // the barrier yields without descending into — and processes them recursively below
        // with a forked copy of the state for each path through the statement.
        foreach (SyntaxNode descendant in AnalyzerSymbolHelpers.InEvaluationOrder(node.DescendantNodesAndSelf(descendIntoChildren: child =>
            AnalyzerSymbolHelpers.DoesNotBeginNestedFunction(child) &&
            child is not IfStatementSyntax &&
            child is not SwitchStatementSyntax &&
            child is not TryStatementSyntax &&
            child is not ForStatementSyntax &&
            child is not CommonForEachStatementSyntax &&
            child is not WhileStatementSyntax &&
            child is not DoStatementSyntax)))
        {
            if (descendant is IfStatementSyntax ifStatement)
            {
                ProcessIfStatement(ifStatement, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is SwitchStatementSyntax switchStatement)
            {
                ProcessSwitchStatement(switchStatement, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is TryStatementSyntax tryStatement)
            {
                ProcessTryStatement(tryStatement, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is ForStatementSyntax forStatement)
            {
                ProcessLoop(AnalyzerSymbolHelpers.GetForLoopPreamble(forStatement), forStatement.Condition, forStatement.Incrementors, forStatement.Statement, bodyAlwaysRuns: false, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is CommonForEachStatementSyntax forEachStatement)
            {
                AnalyzerSymbolHelpers.ForgetForEachVariables(forEachStatement, capturingState);
                ProcessLoop([forEachStatement.Expression], null, [], forEachStatement.Statement, bodyAlwaysRuns: false, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is WhileStatementSyntax whileStatement)
            {
                ProcessLoop([], whileStatement.Condition, [], whileStatement.Statement, bodyAlwaysRuns: false, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is DoStatementSyntax doStatement)
            {
                ProcessLoop([], null, [doStatement.Condition], doStatement.Statement, bodyAlwaysRuns: true, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is VariableDeclarationSyntax declaration)
            {
                // Register observer declarations wherever they appear: a local declaration
                // statement, a using declaration, or the declaration of a classic
                // using (T x = ...) statement, including inside nested blocks such as try
                // statements. The pre-order walk visits the declaration before any later use
                // of the variable.
                TrackObserverDeclarations(declaration, context.SemanticModel, capturingState, untrackableVariables, tracker);
            }
            else if (descendant is AssignmentExpressionSyntax assignment)
            {
                TrackObserverReassignment(assignment, context.SemanticModel, capturingState);
            }
            else if (descendant is SingleVariableDesignationSyntax designation)
            {
                // A pattern, out-variable or deconstruction can reuse a sibling scope's name.
                capturingState.Remove(designation.Identifier.ValueText);
            }
            else if (descendant is IdentifierNameSyntax identifier && AnalyzerSymbolHelpers.IsReadThrough(identifier, "IsCapturing"))
            {
                // What the code learns here may decide what it does next, which this walk does not follow.
                capturingState.Remove(identifier.Identifier.ValueText);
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

        // After the branch, an observer counts as not capturing only when every path through
        // the branch leaves it not capturing. This rule reports waits on an observer with no
        // active capture session, so treating "capturing on some path only" as not capturing
        // would flag correct conditional stop patterns with an Error-severity false positive;
        // the Error severity demands that the wait fail on every path.
        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(capturingState, branchStates);
        foreach (string observerName in capturingState.Keys.ToList())
        {
            capturingState[observerName] = branchStates.Any(branchState => branchState[observerName]);
        }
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

        // Sections are mutually exclusive in the same way if/else branches are.
        List<Dictionary<string, bool>> sectionStates = [];
        SwitchMatchWalk matchWalk = new(capturingState, (node, state) => ProcessNode(node, context, reportDiagnostics, state, untrackableVariables, tracker), StateWalkTracker.MergeAnyPath);
        List<Dictionary<string, bool>> entryStates = matchWalk.EnterSections(switchStatement);
        foreach (SwitchSectionSyntax section in switchStatement.Sections)
        {
            Dictionary<string, bool> sectionState = entryStates[sectionStates.Count];
            foreach (StatementSyntax sectionStatement in section.Statements)
            {
                ProcessNode(sectionStatement, context, reportDiagnostics, sectionState, untrackableVariables, tracker);
            }

            sectionStates.Add(sectionState);
        }

        // As for if statements, an observer counts as not capturing after the switch only when no path through
        // the switch leaves it capturing. Without a default section, matching no section is one of those paths.
        if (!AnalyzerSymbolHelpers.HasDefaultSection(switchStatement))
        {
            sectionStates.Add(matchWalk.NoMatchState);
        }

        // A break is a way out of the switch from wherever in a section it is written.
        sectionStates.AddRange(tracker.TakeBreakStates(switchStatement));
        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(capturingState, sectionStates);
        foreach (string observerName in capturingState.Keys.ToList())
        {
            capturingState[observerName] = sectionStates.Any(sectionState => sectionState[observerName]);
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

        // A catch clause may begin after any prefix of the try block has run, so inside one an observer
        // counts as capturing when any partial execution of the try could leave it capturing: it was
        // capturing at entry, or the try contains a StartCapturingTasks that may already have run, or an
        // assignment that may already have replaced it. The state after the whole block would miss a try that
        // starts and then stops a session. This is the polarity of BIDI009's walk, for the same reason: this
        // rule reports a wait only when no path can have opened a session.
        Dictionary<string, bool> partialTryState = [];
        foreach (string observerName in capturingState.Keys)
        {
            partialTryState[observerName] = capturingState[observerName] || MayBeginCapturing(tryStatement.Block, observerName);
        }

        // The try block and each catch clause are the ways the statement can complete normally, and after it
        // an observer counts as capturing when any of them leaves it capturing: a StopCapturingTasks in a
        // catch that rethrows must not condemn the wait after the statement.
        List<Dictionary<string, bool>> completionStates = [tryState];
        Dictionary<string, bool> exceptionState = new(partialTryState);
        foreach (CatchClauseSyntax catchClause in tryStatement.Catches)
        {
            Dictionary<string, bool> catchState = new(partialTryState);
            if (catchClause.Filter is not null)
            {
                ProcessNode(catchClause.Filter.FilterExpression, context, reportDiagnostics, catchState, untrackableVariables, tracker);
            }

            ProcessNode(catchClause.Block, context, reportDiagnostics, catchState, untrackableVariables, tracker);
            completionStates.Add(catchState);

            // The finally block may be entered from any point in the clause as well.
            foreach (string observerName in partialTryState.Keys)
            {
                exceptionState[observerName] = exceptionState[observerName] || MayBeginCapturing(catchClause, observerName);
            }
        }

        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(capturingState, completionStates);
        foreach (string observerName in capturingState.Keys.ToList())
        {
            capturingState[observerName] = completionStates.Any(completionState => completionState[observerName]);
        }

        // A finally block runs on every way out of the statement. The code in it is judged against a state that
        // allows for all of them: the try block or a catch clause completing, or an exception from any point in
        // the try. Only normal completion reaches the code after the statement, though, so the block is walked a
        // second time, from the completion state and without reporting, to find what it leaves there: a
        // StopCapturingTasks in a finally certainly ends the session for the code that follows.
        if (tryStatement.Finally is not null)
        {
            Dictionary<string, bool> finallyEntryState = [];
            foreach (string observerName in capturingState.Keys)
            {
                finallyEntryState[observerName] = capturingState[observerName] || exceptionState[observerName];
            }

            ProcessNode(tryStatement.Finally.Block, context, reportDiagnostics, finallyEntryState, untrackableVariables, tracker);
            // A break or a continue that leaves the statement runs the finally block on its way.
            tracker.ApplyFinallyBlock(
                tryStatement,
                tryStatement.Finally.Block,
                capturingState,
                state => ProcessNode(tryStatement.Finally.Block, context, reportDiagnostics: ReportNothing, state, untrackableVariables, tracker));
        }
    }

    private static bool MayBeginCapturing(SyntaxNode block, string observerName)
    {
        return AnalyzerSymbolHelpers.ContainsCallOnVariable(block, observerName, "StartCapturingTasks")
            || AnalyzerSymbolHelpers.ContainsRebinding(block, observerName);
    }

    private static void ProcessLoop(
        IEnumerable<SyntaxNode> preamble,
        ExpressionSyntax? entryCondition,
        IEnumerable<SyntaxNode> incrementors,
        StatementSyntax body,
        bool bodyAlwaysRuns,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        Dictionary<string, bool> capturingState,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        StateWalkTracker tracker)
    {
        // A for loop's declaration or initializers, a foreach loop's collection expression, and the loop
        // condition all run before the first test of the condition, so they are walked against the state as it
        // stands. The body may never run, so it (and a for loop's incrementors, which run only after it) is
        // walked as one path and the state at loop entry kept as the other, exactly as an if statement without
        // an else is: a StopCapturingTasks inside the loop does not certainly end a session for the code after
        // it. A do…while loop runs its body at least once, and its condition after it, so the state at entry is
        // not a way out of it.
        foreach (SyntaxNode node in preamble)
        {
            ProcessNode(node, context, reportDiagnostics, capturingState, untrackableVariables, tracker);
        }

        // Part of a condition may be skipped when it is first tested and run on a later test, so that part is judged
        // below, once what an iteration leaves is known.
        Dictionary<string, bool> conditionState = new(capturingState);
        bool reports = reportDiagnostics(body);
        if (entryCondition is not null)
        {
            ProcessNode(entryCondition, context, reports ? node => AnalyzerSymbolHelpers.RunsOnEveryIteration(node, body) : ReportNothing, capturingState, untrackableVariables, tracker);
        }

        // With nothing tracked coming in, an observer the body declares is declared afresh on every iteration, so one
        // walk finds everything the two below would.
        if (capturingState.Count == 0)
        {
            WalkLoopIteration(incrementors, body, context, reportDiagnostics, [], untrackableVariables, tracker);
            tracker.TakeBreakStates(body.Parent!);
            return;
        }

        // The loop is a branch of any loop around it, so either everything in it is reported or nothing is. What it
        // leaves when nothing is depends only on the state it is entered with, so it is walked once for each such state,
        // which keeps nested loops linear.
        string entryKey = StateWalkTracker.GetEntryKey(body, capturingState);
        if (!reports && tracker.TryRestoreExit(entryKey, capturingState))
        {
            return;
        }

        // A wait that runs on every iteration runs on the first, from the state on entry, and if it throws there no
        // later iteration is reached, so it is judged against that state alone.
        Dictionary<string, bool> iterationState = new(capturingState);
        WalkLoopIteration(incrementors, body, context, reports ? node => AnalyzerSymbolHelpers.RunsOnEveryIteration(node, body) : ReportNothing, iterationState, untrackableVariables, tracker);

        // Any other wait may first run on a later iteration, entered from the end of an earlier one, so what that walk
        // leaves joins the state on entry for the walk that reports them.
        Dictionary<string, bool> bodyState = new(capturingState);
        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(bodyState, [iterationState]);
        foreach (string observerName in bodyState.Keys.ToList())
        {
            bodyState[observerName] = bodyState[observerName] || iterationState[observerName];
        }

        WalkLoopIteration(incrementors, body, context, reports ? node => !AnalyzerSymbolHelpers.RunsOnEveryIteration(node, body) : ReportNothing, bodyState, untrackableVariables, tracker);
        if (reports && entryCondition is not null)
        {
            StateWalkTracker.MergeAnyPath(conditionState, [new Dictionary<string, bool>(conditionState), bodyState]);
            ProcessNode(entryCondition, context, node => !AnalyzerSymbolHelpers.RunsOnEveryIteration(node, body), conditionState, untrackableVariables, tracker);
        }

        // The loop is left from the end of an iteration, or through a break.
        List<Dictionary<string, bool>> exitStates = [bodyState, .. tracker.TakeBreakStates(body.Parent!)];
        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(capturingState, exitStates);
        foreach (string observerName in capturingState.Keys.ToList())
        {
            capturingState[observerName] = (!bodyAlwaysRuns && capturingState[observerName]) || exitStates.Any(exitState => exitState[observerName]);
        }

        tracker.SaveExit(entryKey, capturingState);
    }

    private static void WalkLoopIteration(
        IEnumerable<SyntaxNode> incrementors,
        StatementSyntax body,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        Dictionary<string, bool> iterationState,
        Lazy<HashSet<ISymbol?>> untrackableVariables,
        StateWalkTracker tracker)
    {
        ProcessNode(body, context, reportDiagnostics, iterationState, untrackableVariables, tracker);

        // A continue goes on from the end of the body: to a for loop's incrementors, or a do…while loop's condition.
        List<Dictionary<string, bool>> continueStates = tracker.TakeContinueStates(body.Parent!);
        AnalyzerSymbolHelpers.ForgetNamesUntrackedOnAnyPath(iterationState, continueStates);
        foreach (string observerName in iterationState.Keys.ToList())
        {
            iterationState[observerName] = iterationState[observerName] || continueStates.Any(continueState => continueState[observerName]);
        }

        foreach (SyntaxNode incrementor in incrementors)
        {
            ProcessNode(incrementor, context, reportDiagnostics, iterationState, untrackableVariables, tracker);
        }
    }

    private static void TrackObserverReassignment(AssignmentExpressionSyntax assignment, SemanticModel semanticModel, Dictionary<string, bool> capturingState)
    {
        // Rebinding the variable makes it name a different observer, so the session the old one had no
        // longer belongs to the name. A plain assignment from AddObserver binds it to a freshly created
        // observer, which certainly has no session, so a wait on it before a start is reported. Any other
        // rebinding — from a method that may have opened a session, by a deconstruction, or by a ??= that may
        // not rebind at all, or inside an expression that may skip it — leaves the session unknown, and this rule reports only certain misuse, so the
        // observer counts as capturing from then on.
        foreach (IdentifierNameSyntax target in AnalyzerSymbolHelpers.GetAssignedIdentifiers(assignment))
        {
            if (capturingState.ContainsKey(target.Identifier.ValueText))
            {
                capturingState[target.Identifier.ValueText] = assignment.Parent is not ExpressionStatementSyntax || !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) || !IsNewObserver(assignment.Right, semanticModel);
            }
        }
    }

    /// <summary>
    /// Determines whether a value is an observer the library's <c>AddObserver</c> has just created, which certainly has
    /// no capture session. A consumer's method of that name may have opened one.
    /// </summary>
    private static bool IsNewObserver(ExpressionSyntax value, SemanticModel semanticModel)
    {
        return AnalyzerSymbolHelpers.Unwrap(value) is InvocationExpressionSyntax invocation
            && AnalyzerSymbolHelpers.GetEventSubscriptionHandle(semanticModel, invocation) is { MethodName: "AddObserver" };
    }

    private static void CheckInvocation(
        InvocationExpressionSyntax invocation,
        SyntaxNodeAnalysisContext context,
        Func<SyntaxNode, bool> reportDiagnostics,
        Dictionary<string, bool> capturingState)
    {
        // The receiver may be wrapped: observer!.StartCapturingTasks() or observer?.StartCapturingTasks().
        IdentifierNameSyntax? receiverIdentifier = AnalyzerSymbolHelpers.GetDirectReceiver(invocation);
        if (receiverIdentifier is null || !capturingState.ContainsKey(receiverIdentifier.Identifier.ValueText))
        {
            return;
        }

        // State is keyed by name, and once a local's scope ends the name can bind to a field.
        if (context.SemanticModel.GetSymbolInfo(receiverIdentifier).Symbol is not ILocalSymbol)
        {
            return;
        }

        string receiverName = receiverIdentifier.Identifier.ValueText;
        string methodName = AnalyzerSymbolHelpers.GetInvokedMethodName(invocation);
        switch (methodName)
        {
            case "StartCapturingTasks":
                capturingState[receiverName] = true;
                break;

            case "StopCapturingTasks":
                capturingState[receiverName] = false;
                break;

            case "WaitForCapturedTasksAsync":
            case "WaitForCapturedTasksCompleteAsync":
                if (reportDiagnostics(invocation) && !capturingState[receiverName])
                {
                    context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation(), methodName, receiverName));
                }

                break;
        }
    }
}
