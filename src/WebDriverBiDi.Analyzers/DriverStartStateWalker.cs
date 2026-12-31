// <copyright file="DriverStartStateWalker.cs" company="WebDriverBiDi.NET Committers">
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
/// Walks an executable body (a method, a constructor, or a top-level program) tracking, for each
/// local driver variable, whether a <c>StartAsync</c> call is in effect at each textual position, and
/// hands every invocation made through a tracked driver to a callback together with that state.
/// </summary>
/// <remarks>
/// <para>
/// Shared by the rules that judge a driver call against the driver's started state: BIDI001, BIDI002
/// and BIDI003 (a registration on a started driver) and BIDI024 (a second start). All four report at
/// Error severity, so all four need the same conservative merge: after a branch, a driver counts as
/// started only when <em>every</em> path through the branch leaves it started. Treating "started on
/// some path" as started would report correct conditional start/stop code.
/// </para>
/// <para>
/// A driver variable is tracked from any declaration whose initializer has the driver type: a local
/// declaration statement, a <c>using</c> declaration, the declaration of a classic
/// <c>using (T x = ...)</c> statement, or a <c>for</c> initializer. Any later declaration of the same name in a
/// sibling scope (a local, a <c>foreach</c> variable, or a pattern, <c>out</c> or deconstruction variable) ends
/// the tracking of the earlier variable. The walk does not
/// descend into nested functions (lambdas, anonymous methods, local functions): their code runs when
/// the delegate is invoked, not where it is written. <c>if</c>, <c>switch</c> and <c>try</c>
/// statements are walked with a forked copy of the state per mutually exclusive branch, and the body
/// of a <c>for</c>, <c>foreach</c> or <c>while</c> loop is walked as a path that may not run at all. A
/// <c>finally</c> block runs on every way out of its <c>try</c>, so what it does holds for the code after
/// the statement. The conditional and <c>switch</c> expressions are forked like the statements, and the
/// right operand of <c>&amp;&amp;</c>, <c>||</c>, <c>??</c> and <c>??=</c> is walked as a path that may not run.
/// </para>
/// <para>
/// A driver whose started state the body cannot know is never tracked, and so never reported on: one the body
/// hands to other code that could start or stop it (passed as an argument, returned, stored, aliased, placed in a
/// collection, used as the receiver of an extension method or property or of a method a derived driver type declares or
/// overrides, or with its <c>StartAsync</c> or <c>StopAsync</c> taken as a method group), and one a nested function
/// starts, stops, or rebinds. Passing the driver to a module's constructor is
/// not such a hand-off, because a module holds the driver to issue commands and cannot start or stop it. The drivers are
/// collected for the whole body before any call is judged, because the other code may run before or after a call
/// textually, and all four rules report at Error severity, for which a wrong report on correct code is worse than a
/// missed one. BIDI009 shares this classification through
/// <see cref="FindDriversWithUnknownStartedState"/>.
/// </para>
/// </remarks>
internal sealed class DriverStartStateWalker
{
    private const string StartedPropertyName = "IsStarted";

    private static readonly Func<SyntaxNode, bool> ReportEverything = node => true;

    private static readonly Func<SyntaxNode, bool> ReportNothing = node => false;

    private readonly SyntaxNodeAnalysisContext context;
    private readonly Func<ITypeSymbol?, bool> isDriverType;
    private readonly DriverInvocationHandler handler;
    private readonly StateWalkTracker tracker;

    // Drivers this body hands to other code, or that a nested function starts, stops, or rebinds. Their started
    // state cannot be known from the body alone, so they are never tracked. Finding them walks every identifier in the
    // body and binds the invocations among them, so it is done only once the body is found to declare a driver at all,
    // which most bodies in a compilation do not.
    private HashSet<ISymbol?>? untrackableDrivers;

    // Which invocations are handed to the handler. Nothing is while a finally block is walked a second time, to find
    // the state it leaves for the code after its try statement, and a loop body is walked once for the calls that
    // every iteration makes and once for the rest.
    private Func<SyntaxNode, bool> reportFilter = ReportEverything;

    private DriverStartStateWalker(SyntaxNodeAnalysisContext context, Func<ITypeSymbol?, bool> isDriverType, DriverInvocationHandler handler)
    {
        this.context = context;
        this.isDriverType = isDriverType;
        this.handler = handler;
        this.tracker = new StateWalkTracker(context.Node);
    }

    /// <summary>
    /// Receives an invocation made through a tracked driver variable.
    /// </summary>
    /// <param name="invocation">The invocation.</param>
    /// <param name="method">The method the invocation binds to.</param>
    /// <param name="driverVariableName">The name of the driver variable the invocation is made through.</param>
    /// <param name="isStarted">
    /// <see langword="true"/> if a <c>StartAsync</c> call on the driver is in effect on every path that
    /// reaches the invocation; otherwise <see langword="false"/>. For a <c>StartAsync</c> invocation
    /// this is the state before the call takes effect.
    /// </param>
    /// <param name="isDirectDriverCall">
    /// <see langword="true"/> when the method is invoked on the driver variable itself
    /// (<c>driver.StartAsync()</c>); <see langword="false"/> when it is invoked on something reached
    /// through the driver (<c>driver.Session.SubscribeAsync()</c>). A rule whose subject is the
    /// driver's own lifecycle must require this; one that treats anything reached through the driver
    /// as part of its registration surface need not.
    /// </param>
    internal delegate void DriverInvocationHandler(InvocationExpressionSyntax invocation, IMethodSymbol method, string driverVariableName, bool isStarted, bool isDirectDriverCall);

    /// <summary>
    /// Walks the executable body of the analysis context's node.
    /// </summary>
    /// <param name="context">The analysis context whose node is the body to walk.</param>
    /// <param name="isDriverType">Determines whether a declaration's initializer type is a driver to track.</param>
    /// <param name="handler">Receives every invocation made through a tracked driver.</param>
    internal static void Walk(SyntaxNodeAnalysisContext context, Func<ITypeSymbol?, bool> isDriverType, DriverInvocationHandler handler)
    {
        DriverStartStateWalker walker = new(context, isDriverType, handler);
        Dictionary<string, bool> driverStartedStatus = [];
        foreach (StatementSyntax statement in walker.tracker.GetStatementsToWalk())
        {
            walker.ProcessNode(statement, driverStartedStatus);
        }
    }

    /// <summary>
    /// Collects the local variables that this member hands to something else, or that a nested
    /// function could start, stop, or rebind, so that their started state is never tracked.
    /// </summary>
    /// <param name="body">The member body being analyzed.</param>
    /// <param name="semanticModel">The semantic model for the member.</param>
    /// <returns>The locals whose started state cannot be known from this member alone.</returns>
    internal static HashSet<ISymbol?> FindDriversWithUnknownStartedState(SyntaxNode body, SemanticModel semanticModel)
    {
        HashSet<ISymbol?> escapedVariables = new(SymbolEqualityComparer.Default);

        // Only the body's own code is scanned. A top-level program's compilation unit also holds the types the
        // program declares, and a same-named parameter handed on there (a module constructor's base(driver),
        // say) is not the program's local driver escaping.
        foreach (IdentifierNameSyntax identifier in AnalyzerSymbolHelpers.GetBodyDescendantNodes(body).OfType<IdentifierNameSyntax>())
        {
            // The nested-function classification is asked first so that each predicate answers only for
            // the shape it owns: the driver on the right of an assignment is an escape wherever it is
            // written, and this order lets that case reach the escape check rather than being absorbed
            // by the rebind test.
            if (IsStartedStoppedOrReboundInsideNestedFunction(identifier, body) || IsEscapingPosition(identifier, semanticModel))
            {
                // A local given the driver is another name for it, and no easier to follow.
                escapedVariables.UnionWith(AnalyzerSymbolHelpers.GetNamedLocals([identifier], semanticModel));
                escapedVariables.UnionWith(AnalyzerSymbolHelpers.GetLocalsGivenValueOf(AnalyzerSymbolHelpers.PeelExpressionWrappers(identifier), semanticModel));
            }
        }

        return escapedVariables;
    }

    /// <summary>
    /// Determines whether a mention of a variable hands it to something else, so that other code could
    /// start it.
    /// </summary>
    /// <param name="identifier">The mention of the variable.</param>
    /// <param name="semanticModel">The semantic model for the member.</param>
    /// <returns><see langword="true"/> if the variable escapes at this position; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// A mention that merely uses the driver (<c>driver.Session.StatusAsync()</c>, a null test, a using
    /// statement) is not an escape. Any other is: returned, stored, placed in a collection, or given another
    /// name (<c>driver as IBiDiDriverLifecycleManager</c>, <c>other ?? driver</c>, a pattern variable, a lambda
    /// that returns it), since <see cref="AnalyzerSymbolHelpers.IsHandedOffOrAliased"/> lists the uses rather
    /// than the escapes.
    /// </remarks>
    private static bool IsEscapingPosition(IdentifierNameSyntax identifier, SemanticModel semanticModel)
    {
        // The mention may be wrapped (parenthesized, cast to an interface, null-forgiven, or one arm of a
        // conditional) before it reaches the construct that decides what happens to the driver.
        SyntaxNode mention = AnalyzerSymbolHelpers.PeelExpressionWrappers(identifier);
        return mention.Parent switch
        {
            // Possibly started or stopped, depending on a condition: await (useFirst ? driver : other).StartAsync(url);
            MemberAccessExpressionSyntax or ConditionalAccessExpressionSyntax when AnalyzerSymbolHelpers.IsChosenByCondition(mention) => true,

            // Passed to a method or constructor that may start it: await StartHelperAsync(driver);
            ArgumentSyntax argument => !AnalyzerSymbolHelpers.IsModuleConstructionArgument(argument, semanticModel),

            // The receiver of a method the library does not define: `await driver.StartWithRetryAsync(url);`.
            MemberAccessExpressionSyntax memberAccess when memberAccess.Expression == mention
                && memberAccess.Parent is InvocationExpressionSyntax invocation => InvokesMethodUnknownToLibrary(invocation, semanticModel),

            // StartAsync or StopAsync taken as a method group runs wherever the delegate is invoked:
            // `await RetryAsync(driver.StartAsync, url);`. So does an extension method, and an extension
            // property, or one a derived driver declares, runs where it is read: `await driver.Started;`.
            MemberAccessExpressionSyntax member when member.Expression == mention
                => IsStartOrStop(member.Name) || RunsCodeUnknownToLibrary(semanticModel.GetSymbolInfo(member).Symbol),

            // The same members reached through a null-conditional receiver:
            // `await (driver?.StartWithRetryAsync(url) ?? Task.CompletedTask);`.
            ConditionalAccessExpressionSyntax conditionalAccess when conditionalAccess.Expression == mention
                && AnalyzerSymbolHelpers.GetReceiverMemberBinding(conditionalAccess) is { } binding
                => binding.Parent is InvocationExpressionSyntax conditionalInvocation
                    ? InvokesMethodUnknownToLibrary(conditionalInvocation, semanticModel)
                    : RunsCodeUnknownToLibrary(semanticModel.GetSymbolInfo(binding).Symbol),

            _ => AnalyzerSymbolHelpers.IsHandedOffOrAliased(mention),
        };
    }

    /// <summary>
    /// Determines whether an invocation on the driver calls a method whose effect on the driver's started state
    /// the walk cannot know, because the library does not define it.
    /// </summary>
    /// <param name="invocation">The invocation whose receiver is the driver.</param>
    /// <param name="semanticModel">The semantic model for the member.</param>
    /// <returns><see langword="true"/> if the invoked method may start or stop the driver unseen; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// <para>
    /// Two kinds of method qualify. An extension method receives the driver as its first argument, and the
    /// argument case already treats that as an escape; the only difference is the spelling. A method a derived
    /// driver declares itself (<c>class ConnectingDriver : BiDiDriver { public Task ConnectAsync(string url) =&gt;
    /// this.StartAsync(url); }</c>) can call the library's lifecycle methods from inside, where the walk cannot see.
    /// </para>
    /// <para>
    /// A method that overrides a library method (an override of <c>StartAsync</c>, say) is still the library's
    /// operation, so the walk goes on recognizing it by name. A method the driver inherits from
    /// <see cref="object"/> cannot touch the driver's state and is not an escape either.
    /// </para>
    /// </remarks>
    private static bool InvokesMethodUnknownToLibrary(InvocationExpressionSyntax invocation, SemanticModel semanticModel)
    {
        if (semanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
        {
            return false;
        }

        return IsExtensionMember(method)
            || (AnalyzerSymbolHelpers.IsCommandExecutorType(method.ContainingType) && !AnalyzerSymbolHelpers.IsDeclaredOrOverriddenFromLibrary(method));
    }

    /// <summary>
    /// Determines whether a symbol is an extension method, in either of its forms, or an extension property.
    /// </summary>
    /// <param name="symbol">The symbol a member access binds to, if any.</param>
    /// <returns><see langword="true"/> if the symbol extends the type it is used on; otherwise <see langword="false"/>.</returns>
    internal static bool IsExtensionMember(ISymbol? symbol)
    {
        // The compiler places the members of an extension block in a type of its own kind, and does not call its
        // methods extension methods.
        return symbol is IMethodSymbol { IsExtensionMethod: true } or { ContainingType.TypeKind: TypeKind.Extension };
    }

    /// <summary>
    /// Determines whether a member read, rather than called, runs code the library does not define, which may do
    /// anything to the object it is read from: an extension property, or a property a derived type declares that
    /// returns a task.
    /// </summary>
    /// <param name="symbol">The symbol a member access binds to, if any.</param>
    /// <returns><see langword="true"/> if reading the member may change the object unseen; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// Any other property of a derived type is taken only to return something, as one that exposes a custom module does.
    /// </remarks>
    internal static bool RunsCodeUnknownToLibrary(ISymbol? symbol)
    {
        return IsExtensionMember(symbol)
            || (symbol is IPropertySymbol { Type.Name: "Task" or "ValueTask" } property && !AnalyzerSymbolHelpers.IsInWebDriverBiDiNamespace(property.ContainingType));
    }

    /// <summary>
    /// Determines whether a mention of a variable inside a nested function starts it, stops it, or
    /// rebinds it to a different driver.
    /// </summary>
    /// <param name="identifier">The mention of the variable.</param>
    /// <param name="body">The member body being analyzed.</param>
    /// <returns><see langword="true"/> if a nested function can change the variable's started state; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// A nested function runs when its delegate is invoked, not where it is declared, so a
    /// <c>StartAsync</c>, a <c>StopAsync</c>, or an assignment inside one can change the driver's state
    /// at a point this rule's textual walk cannot place. An assignment counts because the variable then
    /// names a driver that came from somewhere else and may already be started, which is the same
    /// reason <see cref="TrackDriverAssignment"/> stops tracking such a rebind on a straight-line path.
    /// Only those mentions make the state unknown: a nested function that merely issues commands on the
    /// driver leaves the state alone, and treating every capture as an escape would stop the rule
    /// reporting a genuine error elsewhere in the same method.
    /// </remarks>
    private static bool IsStartedStoppedOrReboundInsideNestedFunction(IdentifierNameSyntax identifier, SyntaxNode body)
    {
        // The receiver of a start or a stop may be wrapped (driver!.StartAsync()), as the walk itself allows.
        SyntaxNode mention = AnalyzerSymbolHelpers.PeelExpressionWrappers(identifier);
        bool changesStartedState = mention.Parent switch
        {
            // Rebound to another driver: driver = await pool.RentStartedAsync();
            AssignmentExpressionSyntax assignment => assignment.Left == mention,

            // Started or stopped: driver.StartAsync() or driver.StopAsync().
            MemberAccessExpressionSyntax memberAccess => memberAccess.Expression == mention
                && memberAccess.Parent is InvocationExpressionSyntax
                && IsStartOrStop(memberAccess.Name),

            // Started or stopped through a null-conditional receiver: driver?.StartAsync().
            ConditionalAccessExpressionSyntax conditionalAccess => conditionalAccess.Expression == mention
                && AnalyzerSymbolHelpers.GetReceiverMemberBinding(conditionalAccess) is { Parent: InvocationExpressionSyntax } binding
                && IsStartOrStop(binding.Name),

            _ => false,
        };

        if (!changesStartedState)
        {
            return false;
        }

        // The identifier came from the body's descendants, so the body is always an ancestor and always
        // stops the walk.
        return identifier.Ancestors()
            .TakeWhile(ancestor => ancestor != body)
            .Any(ancestor => !AnalyzerSymbolHelpers.DoesNotBeginNestedFunction(ancestor));
    }

    private static bool IsStartOrStop(SimpleNameSyntax name)
    {
        return name.Identifier.ValueText is "StartAsync" or "StopAsync";
    }

    private void ProcessNode(SyntaxNode node, Func<SyntaxNode, bool> filter, Dictionary<string, bool> driverStartedStatus)
    {
        Func<SyntaxNode, bool> filterOnEntry = this.reportFilter;
        this.reportFilter = filter;
        try
        {
            this.ProcessNode(node, driverStartedStatus);
        }
        finally
        {
            this.reportFilter = filterOnEntry;
        }
    }

    private void ProcessNode(SyntaxNode node, Dictionary<string, bool> driverStartedStatus)
    {
        // Walk the node's descendants in document order. The walk stops at every branching construct
        // — the if, switch and try statements, the conditional and switch expressions, the operators
        // whose right operand may not be evaluated, and the loops whose body may not run, including one
        // that is itself the root, which the barrier yields without descending into — and processes each
        // recursively below with a forked copy of the state for each path.
        foreach (SyntaxNode descendant in AnalyzerSymbolHelpers.InEvaluationOrder(node.DescendantNodesAndSelf(descendIntoChildren: child =>
            AnalyzerSymbolHelpers.DoesNotBeginNestedFunction(child) &&
            !AnalyzerSymbolHelpers.IsShortCircuitOperation(child) &&
            child is not IfStatementSyntax &&
            child is not SwitchStatementSyntax &&
            child is not TryStatementSyntax &&
            child is not ConditionalExpressionSyntax &&
            child is not SwitchExpressionSyntax &&
            child is not ForStatementSyntax &&
            child is not CommonForEachStatementSyntax &&
            child is not WhileStatementSyntax &&
            child is not DoStatementSyntax)))
        {
            switch (descendant)
            {
                case IfStatementSyntax ifStatement:
                    this.ProcessIfStatement(ifStatement, driverStartedStatus);
                    break;

                case ForStatementSyntax forStatement:
                    this.ProcessLoop(AnalyzerSymbolHelpers.GetForLoopPreamble(forStatement), forStatement.Condition, forStatement.Incrementors, forStatement.Statement, bodyAlwaysRuns: false, driverStartedStatus);
                    break;

                case CommonForEachStatementSyntax forEachStatement:
                    AnalyzerSymbolHelpers.ForgetForEachVariables(forEachStatement, driverStartedStatus);
                    this.ProcessLoop([forEachStatement.Expression], null, [], forEachStatement.Statement, bodyAlwaysRuns: false, driverStartedStatus);
                    break;

                case WhileStatementSyntax whileStatement:
                    this.ProcessLoop([], whileStatement.Condition, [], whileStatement.Statement, bodyAlwaysRuns: false, driverStartedStatus);
                    break;

                case DoStatementSyntax doStatement:
                    this.ProcessLoop([], doStatement.Condition, [doStatement.Condition], doStatement.Statement, bodyAlwaysRuns: true, driverStartedStatus);
                    break;

                case SwitchStatementSyntax switchStatement:
                    this.ProcessSwitchStatement(switchStatement, driverStartedStatus);
                    break;

                case TryStatementSyntax tryStatement:
                    this.ProcessTryStatement(tryStatement, driverStartedStatus);
                    break;

                case ConditionalExpressionSyntax conditional:
                    this.ProcessConditionalExpression(conditional, driverStartedStatus);
                    break;

                case SwitchExpressionSyntax switchExpression:
                    this.ProcessSwitchExpression(switchExpression, driverStartedStatus);
                    break;

                case BinaryExpressionSyntax shortCircuit when AnalyzerSymbolHelpers.IsShortCircuitOperation(shortCircuit):
                    IReadOnlyCollection<BinaryExpressionSyntax> operations = AnalyzerSymbolHelpers.GetShortCircuitChain(shortCircuit);
                    this.ProcessNode(operations.First().Left, driverStartedStatus);
                    foreach (BinaryExpressionSyntax operation in operations)
                    {
                        this.ProcessShortCircuitRightOperand(operation, operation.Left, operation.Right, null, driverStartedStatus);
                    }

                    break;

                case AssignmentExpressionSyntax coalesceAssignment when AnalyzerSymbolHelpers.IsShortCircuitOperation(coalesceAssignment):
                    this.ProcessNode(coalesceAssignment.Left, driverStartedStatus);
                    this.ProcessShortCircuitRightOperand(coalesceAssignment, coalesceAssignment.Left, coalesceAssignment.Right, coalesceAssignment, driverStartedStatus);
                    break;

                case AssignmentExpressionSyntax assignment:
                    this.TrackDriverAssignment(assignment, driverStartedStatus);
                    break;

                case SingleVariableDesignationSyntax designation:
                    // A pattern, out-variable or deconstruction can reuse a sibling scope's name.
                    driverStartedStatus.Remove(designation.Identifier.ValueText);
                    break;

                case VariableDeclarationSyntax declaration:
                    // Register driver declarations wherever they appear; the pre-order walk visits
                    // the declaration before any later use of the variable, and before the
                    // invocations inside its own initializer.
                    this.TrackDriverDeclarations(declaration, driverStartedStatus);
                    break;

                case InvocationExpressionSyntax invocation:
                    this.CheckInvocation(invocation, driverStartedStatus);
                    break;

                case BreakStatementSyntax or ContinueStatementSyntax:
                    this.tracker.RecordJump((StatementSyntax)descendant, driverStartedStatus);
                    break;
            }
        }
    }

    private void TrackDriverDeclarations(VariableDeclarationSyntax declaration, Dictionary<string, bool> driverStartedStatus)
    {
        foreach (VariableDeclaratorSyntax variable in declaration.Variables)
        {
            // A sibling scope may have declared a variable of the same name, whose state does not apply.
            driverStartedStatus.Remove(variable.Identifier.ValueText);
            if (variable.Initializer is null || !this.isDriverType(this.context.SemanticModel.GetTypeInfo(variable.Initializer.Value).Type))
            {
                continue;
            }

            // A driver handed a Transport is started by connecting that transport, which this walk
            // never sees, so its state is not known here.
            if (AnalyzerSymbolHelpers.IsDriverConstructedFromTransport(this.context.SemanticModel, variable.Initializer.Value))
            {
                continue;
            }

            this.untrackableDrivers ??= FindDriversWithUnknownStartedState(this.context.Node, this.context.SemanticModel);
            if (!this.untrackableDrivers.Contains(this.context.SemanticModel.GetDeclaredSymbol(variable)))
            {
                driverStartedStatus[variable.Identifier.ValueText] = false;
            }
        }
    }

    private void TrackDriverAssignment(AssignmentExpressionSyntax assignment, Dictionary<string, bool> driverStartedStatus)
    {
        // Assigning to a tracked variable replaces the driver it names, and with it the started state
        // the walk has accumulated. Keeping the old state would judge calls on the new driver against
        // the old one's history, which is how an Error-severity rule ends up reporting correct code.
        if (assignment.Left is not IdentifierNameSyntax identifier ||
            !driverStartedStatus.ContainsKey(identifier.Identifier.ValueText))
        {
            return;
        }

        if (assignment.Right is ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax
            && !AnalyzerSymbolHelpers.IsDriverConstructedFromTransport(this.context.SemanticModel, assignment.Right))
        {
            // A freshly constructed driver has not been started, unless it was handed a transport.
            driverStartedStatus[identifier.Identifier.ValueText] = false;
        }
        else
        {
            // The driver came from somewhere the walk cannot see, such as a factory method or a
            // parameter, so its started state is unknown. Tracking stops rather than guessing: an
            // untracked variable produces no reports at all.
            driverStartedStatus.Remove(identifier.Identifier.ValueText);
        }
    }

    /// <summary>
    /// Determines whether a condition tests the started state of a tracked driver, so that each arm of
    /// the branch can be walked with the state the condition establishes for it.
    /// </summary>
    /// <param name="condition">The condition of the branch.</param>
    /// <param name="driverStartedStatus">The drivers being tracked at the branch point.</param>
    /// <param name="driverVariableName">When this method returns <see langword="true"/>, the driver the condition tests.</param>
    /// <param name="startedWhenConditionHolds">When this method returns <see langword="true"/>, the driver's state where the condition holds.</param>
    /// <returns><see langword="true"/> if the condition tests a tracked driver's started state; otherwise, <see langword="false"/>.</returns>
    /// <remarks>
    /// <c>driver.IsStarted</c> is recognized alone, negated with <c>!</c>, compared with <c>==</c> or <c>!=</c> to a
    /// <see langword="bool"/> literal, or matched with <c>is</c> or <c>is not</c> against one, in parentheses or not.
    /// Any other condition that reads a tracked driver's <c>IsStarted</c> is handled by
    /// <see cref="ForgetDriversReadByCondition"/>.
    /// </remarks>
    internal static bool TryGetStartedStateTest(ExpressionSyntax condition, Dictionary<string, bool> driverStartedStatus, out string driverVariableName, out bool startedWhenConditionHolds)
    {
        driverVariableName = string.Empty;
        startedWhenConditionHolds = true;
        ExpressionSyntax expression = condition;
        while (true)
        {
            switch (expression)
            {
                case ParenthesizedExpressionSyntax parenthesized:
                    expression = parenthesized.Expression;
                    continue;

                // Logical negation is the only prefix unary operator defined over a bool, and the operand must
                // be the bool-typed IsStarted, so the operator need not be tested.
                case PrefixUnaryExpressionSyntax logicalNot:
                    startedWhenConditionHolds = !startedWhenConditionHolds;
                    expression = logicalNot.Operand;
                    continue;

                case BinaryExpressionSyntax comparison when comparison.IsKind(SyntaxKind.EqualsExpression) || comparison.IsKind(SyntaxKind.NotEqualsExpression):
                    if (!TryGetBooleanLiteral(comparison.Right, out bool comparedValue))
                    {
                        return false;
                    }

                    startedWhenConditionHolds ^= comparison.IsKind(SyntaxKind.EqualsExpression) != comparedValue;
                    expression = comparison.Left;
                    continue;

                case IsPatternExpressionSyntax patternMatch when TryGetBooleanPattern(patternMatch.Pattern, out bool matchedValue):
                    startedWhenConditionHolds ^= !matchedValue;
                    expression = patternMatch.Expression;
                    continue;
            }

            break;
        }

        // The receiver has to be an identifier the walk is tracking, possibly wrapped (driver!.IsStarted). A driver
        // reached any other way (a field, a property, an element of a collection) is not tracked in the first place,
        // so there is no state to seed for it.
        if (expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: StartedPropertyName } memberAccess
            && AnalyzerSymbolHelpers.GetMemberChainRoot(memberAccess, out int memberDepth) is IdentifierNameSyntax driverIdentifier
            && memberDepth == 1
            && driverStartedStatus.ContainsKey(driverIdentifier.Identifier.ValueText))
        {
            driverVariableName = driverIdentifier.Identifier.ValueText;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Stops tracking, on a path a condition guards, every tracked driver whose <c>IsStarted</c> the condition reads
    /// in a form <see cref="TryGetStartedStateTest"/> does not recognize.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="pathStatus">The state of the guarded path, updated in place.</param>
    /// <remarks>
    /// Such a condition may establish either state on the path it guards, so neither the state before the test nor
    /// a guess is safe for an Error-severity rule.
    /// </remarks>
    internal static void ForgetDriversReadByCondition(ExpressionSyntax condition, Dictionary<string, bool> pathStatus)
    {
        foreach (IdentifierNameSyntax identifier in condition.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
        {
            SyntaxNode mention = AnalyzerSymbolHelpers.PeelExpressionWrappers(identifier);
            bool readsStartedState = mention.Parent switch
            {
                MemberAccessExpressionSyntax memberAccess => memberAccess.Expression == mention && memberAccess.Name.Identifier.ValueText == StartedPropertyName,
                // An expression directly under a conditional access, or under an is pattern, is always its receiver.
                ConditionalAccessExpressionSyntax conditionalAccess => AnalyzerSymbolHelpers.GetReceiverMemberBinding(conditionalAccess)?.Name.Identifier.ValueText == StartedPropertyName,

                // driver is { IsStarted: false }
                IsPatternExpressionSyntax patternMatch => patternMatch.Pattern.DescendantNodesAndSelf().OfType<SubpatternSyntax>()
                    .Any(subpattern => subpattern.ExpressionColon?.Expression is IdentifierNameSyntax { Identifier.ValueText: StartedPropertyName }),
                _ => false,
            };

            if (readsStartedState)
            {
                pathStatus.Remove(identifier.Identifier.ValueText);
            }
        }
    }

    /// <summary>
    /// Seeds the state of a path that a condition guards: from the condition, when it tests a driver's started state,
    /// and otherwise by forgetting every driver whose <c>IsStarted</c> the condition reads.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="whenConditionHolds"><see langword="true"/> for the path on which the condition holds; otherwise <see langword="false"/>.</param>
    /// <param name="pathStatus">The state of the guarded path, updated in place.</param>
    internal static void SeedGuardedPath(ExpressionSyntax condition, bool whenConditionHolds, Dictionary<string, bool> pathStatus)
    {
        if (TryGetStartedStateTest(condition, pathStatus, out string guardedDriverName, out bool startedWhenConditionHolds))
        {
            pathStatus[guardedDriverName] = startedWhenConditionHolds == whenConditionHolds;
            return;
        }

        ForgetDriversReadByCondition(condition, pathStatus);
    }

    /// <summary>
    /// Seeds the state of the path on which a <c>when</c> clause is false.
    /// </summary>
    /// <param name="condition">The condition of the clause.</param>
    /// <param name="pathStatus">The state of the path, updated in place.</param>
    internal static void SettleFailedCondition(ExpressionSyntax condition, Dictionary<string, bool> pathStatus)
    {
        SeedGuardedPath(condition, false, pathStatus);
    }

    /// <summary>
    /// Seeds the state of the path on which a short-circuit operation evaluates its right operand.
    /// </summary>
    /// <param name="operation">The <c>&amp;&amp;</c>, <c>||</c>, <c>??</c> or <c>??=</c> operation.</param>
    /// <param name="left">The left operand.</param>
    /// <param name="rightStatus">The state of the right operand's path, updated in place.</param>
    internal static void SeedShortCircuitRightOperand(SyntaxNode operation, ExpressionSyntax left, Dictionary<string, bool> rightStatus)
    {
        bool isLogicalAnd = operation.IsKind(SyntaxKind.LogicalAndExpression);
        if (isLogicalAnd || operation.IsKind(SyntaxKind.LogicalOrExpression))
        {
            SeedGuardedPath(left, isLogicalAnd, rightStatus);
            return;
        }

        ForgetDriversReadByCondition(left, rightStatus);
    }

    /// <summary>
    /// Gets the ways out of a loop: through its condition being false, which settles what the condition tests, and
    /// through each <c>break</c>.
    /// </summary>
    /// <param name="condition">The loop condition, or <see langword="null"/> when the loop has none.</param>
    /// <param name="joinedStatus">The state after the loop's paths that end an iteration are joined.</param>
    /// <param name="breakStatuses">The state at each <c>break</c> that leaves the loop.</param>
    /// <returns>The state on each way out, for the caller to merge.</returns>
    internal static List<Dictionary<string, bool>> GetLoopExitStatuses(ExpressionSyntax? condition, Dictionary<string, bool> joinedStatus, List<Dictionary<string, bool>> breakStatuses)
    {
        Dictionary<string, bool> conditionFalseStatus = new(joinedStatus);
        if (condition is not null)
        {
            SeedGuardedPath(condition, false, conditionFalseStatus);
        }

        return [conditionFalseStatus, .. breakStatuses];
    }

    private static bool TryGetBooleanLiteral(ExpressionSyntax expression, out bool value)
    {
        value = expression.IsKind(SyntaxKind.TrueLiteralExpression);
        return value || expression.IsKind(SyntaxKind.FalseLiteralExpression);
    }

    private static bool TryGetBooleanPattern(PatternSyntax pattern, out bool value)
    {
        if (pattern is UnaryPatternSyntax { Pattern: ConstantPatternSyntax negatedConstant })
        {
            bool isLiteral = TryGetBooleanLiteral(negatedConstant.Expression, out bool negatedValue);
            value = !negatedValue;
            return isLiteral;
        }

        value = false;
        return pattern is ConstantPatternSyntax constant && TryGetBooleanLiteral(constant.Expression, out value);
    }

    private void ProcessIfStatement(IfStatementSyntax ifStatement, Dictionary<string, bool> driverStartedStatus)
    {
        // The branches are mutually exclusive, so each is walked against its own copy of the state at the point where its
        // condition holds. A condition is evaluated only when every one before it was false.
        IReadOnlyCollection<IfStatementSyntax> chain = AnalyzerSymbolHelpers.GetElseIfChain(ifStatement);
        List<Dictionary<string, bool>> branchStatuses = [];
        Dictionary<string, bool> elseStatus = new(driverStartedStatus);
        foreach (IfStatementSyntax current in chain)
        {
            this.ProcessNode(current.Condition, elseStatus);

            Dictionary<string, bool> thenStatus = new(elseStatus);

            // A condition that tests IsStarted settles the driver's state on each side of it. Without this, the recovery
            // the driver documents -- after a remote disconnect IsStarted is false and StartAsync proceeds -- would be reported
            // as a duplicate start.
            SeedGuardedPath(current.Condition, true, thenStatus);
            SeedGuardedPath(current.Condition, false, elseStatus);

            this.ProcessNode(current.Statement, thenStatus);
            branchStatuses.Add(thenStatus);
        }

        if (chain.Last().Else is { } elseClause)
        {
            this.ProcessNode(elseClause.Statement, elseStatus);
        }

        branchStatuses.Add(elseStatus);
        StateWalkTracker.MergeAllPaths(driverStartedStatus, branchStatuses);
    }

    private void ProcessLoop(
        IEnumerable<SyntaxNode> preamble,
        ExpressionSyntax? condition,
        IEnumerable<SyntaxNode> afterBody,
        StatementSyntax body,
        bool bodyAlwaysRuns,
        Dictionary<string, bool> driverStartedStatus)
    {
        // What runs before the first test of the loop condition runs unconditionally: a for loop's
        // declaration or initializers, a foreach loop's collection expression, and the condition
        // itself, which is evaluated at least once. The body is another matter: a for or while loop
        // whose condition is false at once, or a foreach over an empty collection, never enters it, so
        // the state at loop entry is one path out of it and a StartAsync inside the loop does not count
        // as having certainly run for the code after it. A do…while body runs at least once, and its
        // condition after it. Entering an iteration through the condition, or leaving through it, settles
        // what the condition tests, and a break is another way out.
        foreach (SyntaxNode node in preamble)
        {
            this.ProcessNode(node, driverStartedStatus);
        }

        // Part of a condition may be skipped when it is first tested and run on a later test, so that part is judged
        // below, once what an iteration leaves is known.
        ExpressionSyntax? entryCondition = bodyAlwaysRuns ? null : condition;
        Dictionary<string, bool> conditionStatus = new(driverStartedStatus);
        bool reports = this.reportFilter(body);
        if (entryCondition is not null)
        {
            this.ProcessNode(entryCondition, reports ? node => AnalyzerSymbolHelpers.RunsOnEveryIteration(node, body) : ReportNothing, driverStartedStatus);
        }

        // With nothing tracked coming in, a driver the body declares is declared afresh on every iteration, so one walk
        // finds everything the two below would.
        if (driverStartedStatus.Count == 0)
        {
            this.WalkLoopIteration(afterBody, body, this.reportFilter, []);
            this.tracker.TakeBreakStates(body.Parent!);
            return;
        }

        // The loop is a branch of any loop around it, so either everything in it is reported or nothing is. What it
        // leaves when nothing is depends only on the state it is entered with, so it is walked once for each such state,
        // which keeps nested loops linear.
        string entryKey = StateWalkTracker.GetEntryKey(body, driverStartedStatus);
        if (!reports && this.tracker.TryRestoreExit(entryKey, driverStartedStatus))
        {
            return;
        }

        Dictionary<string, bool> entryStatus = new(driverStartedStatus);
        if (!bodyAlwaysRuns && condition is not null)
        {
            SeedGuardedPath(condition, true, entryStatus);
        }

        // A call that runs on every iteration runs on the first, from the state on entry, and if it throws there no
        // later iteration is reached, so it is judged against that state alone.
        Dictionary<string, bool> iterationStatus = new(entryStatus);
        this.WalkLoopIteration(afterBody, body, reports ? node => AnalyzerSymbolHelpers.RunsOnEveryIteration(node, body) : ReportNothing, iterationStatus);

        // Any other call may first run on a later iteration, entered from the end of an earlier one, so what that walk
        // leaves joins the state on entry for the walk that hands those over.
        if (condition is not null)
        {
            SeedGuardedPath(condition, true, iterationStatus);
        }

        Dictionary<string, bool> bodyStatus = new(entryStatus);
        StateWalkTracker.MergeAllPaths(bodyStatus, [bodyStatus, iterationStatus]);
        this.WalkLoopIteration(afterBody, body, reports ? node => !AnalyzerSymbolHelpers.RunsOnEveryIteration(node, body) : ReportNothing, bodyStatus);
        if (reports && entryCondition is not null)
        {
            StateWalkTracker.MergeAllPaths(conditionStatus, [new Dictionary<string, bool>(conditionStatus), bodyStatus]);
            this.ProcessNode(entryCondition, node => !AnalyzerSymbolHelpers.RunsOnEveryIteration(node, body), conditionStatus);
        }

        StateWalkTracker.MergeAllPaths(driverStartedStatus, bodyAlwaysRuns ? [bodyStatus] : [bodyStatus, driverStartedStatus]);
        StateWalkTracker.MergeAllPaths(driverStartedStatus, GetLoopExitStatuses(condition, driverStartedStatus, this.tracker.TakeBreakStates(body.Parent!)));
        this.tracker.SaveExit(entryKey, driverStartedStatus);
    }

    private void WalkLoopIteration(IEnumerable<SyntaxNode> afterBody, StatementSyntax body, Func<SyntaxNode, bool> filter, Dictionary<string, bool> iterationStatus)
    {
        // A continue goes on from the end of the body: to a for loop's incrementors, or a do…while loop's condition.
        this.ProcessNode(body, filter, iterationStatus);
        StateWalkTracker.MergeAllPaths(iterationStatus, [iterationStatus, .. this.tracker.TakeContinueStates(body.Parent!)]);
        foreach (SyntaxNode node in afterBody)
        {
            this.ProcessNode(node, filter, iterationStatus);
        }
    }

    private void ProcessConditionalExpression(ConditionalExpressionSyntax conditional, Dictionary<string, bool> driverStartedStatus)
    {
        // The condition is evaluated before either arm, and exactly one arm is evaluated after it.
        // That is the same shape as an if statement with an else clause, and it is forked the same
        // way: without the fork, a StartAsync in one arm would count as started on both paths.
        this.ProcessNode(conditional.Condition, driverStartedStatus);

        Dictionary<string, bool> whenTrueStatus = new(driverStartedStatus);
        SeedGuardedPath(conditional.Condition, true, whenTrueStatus);
        this.ProcessNode(conditional.WhenTrue, whenTrueStatus);

        Dictionary<string, bool> whenFalseStatus = new(driverStartedStatus);
        SeedGuardedPath(conditional.Condition, false, whenFalseStatus);
        this.ProcessNode(conditional.WhenFalse, whenFalseStatus);

        StateWalkTracker.MergeAllPaths(driverStartedStatus, [whenTrueStatus, whenFalseStatus]);
    }

    private void ProcessSwitchExpression(SwitchExpressionSyntax switchExpression, Dictionary<string, bool> driverStartedStatus)
    {
        // The governing expression is evaluated before any arm, and the arms are mutually exclusive.
        // Unlike a switch statement, matching no arm does not fall through to the code after the
        // expression: it throws. The arms are therefore the only paths out, except when there are no
        // arms at all, in which case nothing after the expression is reached and the state at the
        // expression is left alone.
        this.ProcessNode(switchExpression.GoverningExpression, driverStartedStatus);
        ForgetDriversReadByCondition(switchExpression.GoverningExpression, driverStartedStatus);

        List<Dictionary<string, bool>> armStatuses = [];
        SwitchMatchWalk matchWalk = new(driverStartedStatus, this.ProcessNode, StateWalkTracker.MergeAllPaths, SettleFailedCondition);
        foreach (SwitchExpressionArmSyntax arm in switchExpression.Arms)
        {
            Dictionary<string, bool> armStatus = matchWalk.EnterPattern(arm.Pattern, arm.WhenClause);
            if (arm.WhenClause is not null)
            {
                SeedGuardedPath(arm.WhenClause.Condition, true, armStatus);
            }

            this.ProcessNode(arm.Expression, armStatus);
            armStatuses.Add(armStatus);
        }

        if (armStatuses.Count > 0)
        {
            StateWalkTracker.MergeAllPaths(driverStartedStatus, armStatuses);
        }
    }

    private void ProcessShortCircuitRightOperand(SyntaxNode operation, ExpressionSyntax left, ExpressionSyntax right, AssignmentExpressionSyntax? coalesceAssignment, Dictionary<string, bool> driverStartedStatus)
    {
        // The left operand is always evaluated, and has been walked before this. The right one is evaluated only when the left does
        // not settle the result (&&, ||) or is null (??, ??=). The right operand is therefore walked as a path that may not run, as the
        // branch of an if statement without an else is, and a ??= assigns only on that path.
        Dictionary<string, bool> rightStatus = new(driverStartedStatus);
        SeedShortCircuitRightOperand(operation, left, rightStatus);
        this.ProcessNode(right, rightStatus);
        if (coalesceAssignment is not null)
        {
            this.TrackDriverAssignment(coalesceAssignment, rightStatus);
        }

        StateWalkTracker.MergeAllPaths(driverStartedStatus, [rightStatus, new Dictionary<string, bool>(driverStartedStatus)]);
    }

    private void ProcessSwitchStatement(SwitchStatementSyntax switchStatement, Dictionary<string, bool> driverStartedStatus)
    {
        // The governing expression executes unconditionally, before any section.
        this.ProcessNode(switchStatement.Expression, driverStartedStatus);
        ForgetDriversReadByCondition(switchStatement.Expression, driverStartedStatus);

        // Sections are mutually exclusive in the same way if/else branches are. When no default
        // section exists, the switch may match nothing, so the unchanged state at the switch is
        // one of the possible paths.
        List<Dictionary<string, bool>> sectionStatuses = [];
        SwitchMatchWalk matchWalk = new(driverStartedStatus, this.ProcessNode, StateWalkTracker.MergeAllPaths, SettleFailedCondition);
        List<Dictionary<string, bool>> entryStatuses = matchWalk.EnterSections(switchStatement);
        foreach (SwitchSectionSyntax section in switchStatement.Sections)
        {
            Dictionary<string, bool> sectionStatus = entryStatuses[sectionStatuses.Count];

            // A when clause may read IsStarted.
            foreach (WhenClauseSyntax whenClause in section.Labels.SelectMany(label => label.ChildNodes()).OfType<WhenClauseSyntax>())
            {
                ForgetDriversReadByCondition(whenClause.Condition, sectionStatus);
            }

            foreach (StatementSyntax sectionStatement in section.Statements)
            {
                this.ProcessNode(sectionStatement, sectionStatus);
            }

            sectionStatuses.Add(sectionStatus);
        }

        if (!AnalyzerSymbolHelpers.HasDefaultSection(switchStatement))
        {
            sectionStatuses.Add(matchWalk.NoMatchState);
        }

        // A break is a way out of the switch from wherever in a section it is written.
        sectionStatuses.AddRange(this.tracker.TakeBreakStates(switchStatement));

        StateWalkTracker.MergeAllPaths(driverStartedStatus, sectionStatuses);
    }

    private static bool MayLeaveNotStarted(SyntaxNode block, string driverName)
    {
        return AnalyzerSymbolHelpers.ContainsCallOnVariable(block, driverName, "StopAsync")
            || AnalyzerSymbolHelpers.ContainsRebinding(block, driverName);
    }

    private void ProcessTryStatement(TryStatementSyntax tryStatement, Dictionary<string, bool> driverStartedStatus)
    {
        Dictionary<string, bool> entryStatus = new(driverStartedStatus);
        Dictionary<string, bool> tryStatus = new(driverStartedStatus);
        this.ProcessNode(tryStatement.Block, tryStatus);

        // A catch clause (or a finally block) may begin executing after any prefix of the try
        // block has run, so inside one a driver counts as started only when every partial
        // execution of the try leaves it started: it was started at entry and nothing in the try
        // could have made it otherwise. Reading the state after the full try walk instead would
        // miss a try that stops and restarts the driver, whose end state says nothing about the
        // moment a catch is entered. Judging catch and finally code
        // against this conjunction keeps an Error-severity diagnostic to statically certain
        // cases: a registration or a StartAsync retry in a catch after a failed StartAsync in
        // the try is not reported (the library rolls the driver back to not-started when a
        // start fails), while the same call in a catch on a driver that was already started
        // before the try (with nothing in the try stopping it) still is.
        //
        // A variable the try block rebound to something the walk cannot see is no longer tracked
        // after that walk, so its state inside a catch or a finally is unknown. It is left out of
        // the conservative status rather than read out of a state that no longer holds it.
        Dictionary<string, bool> conservativeStatus = [];
        foreach (string driverName in entryStatus.Keys)
        {
            if (tryStatus.ContainsKey(driverName))
            {
                conservativeStatus[driverName] = entryStatus[driverName] && !MayLeaveNotStarted(tryStatement.Block, driverName);
            }
        }

        // The try block and each catch clause are the ways the statement can complete normally, and after it a
        // driver counts as started only when every one of them leaves it started.
        List<Dictionary<string, bool>> completionStatuses = [tryStatus];
        Dictionary<string, bool> exceptionStatus = new(conservativeStatus);
        foreach (CatchClauseSyntax catchClause in tryStatement.Catches)
        {
            Dictionary<string, bool> catchStatus = new(conservativeStatus);
            if (catchClause.Filter is not null)
            {
                this.ProcessNode(catchClause.Filter.FilterExpression, catchStatus);
                SeedGuardedPath(catchClause.Filter.FilterExpression, true, catchStatus);
            }

            this.ProcessNode(catchClause.Block, catchStatus);
            completionStatuses.Add(catchStatus);

            // The finally block may be entered from any point in the clause as well.
            foreach (string driverName in conservativeStatus.Keys)
            {
                exceptionStatus[driverName] = exceptionStatus[driverName] && !MayLeaveNotStarted(catchClause, driverName);
            }
        }

        StateWalkTracker.MergeAllPaths(driverStartedStatus, completionStatuses);

        // A finally block runs on every way out of the statement. The code in it is judged against a state that
        // allows for all of them: the try block or a catch clause completing, or an exception from any point in
        // the try. Only normal completion reaches the code after the statement, though, so the block is walked a
        // second time, from the completion state and without reporting, to find what it leaves there: a StartAsync
        // in a finally certainly leaves the driver started for the code that follows, and a StopAsync there
        // certainly leaves it stopped.
        if (tryStatement.Finally is not null)
        {
            Dictionary<string, bool> finallyEntryStatus = new(driverStartedStatus);
            StateWalkTracker.MergeAllPaths(finallyEntryStatus, [new Dictionary<string, bool>(driverStartedStatus), exceptionStatus]);
            this.ProcessNode(tryStatement.Finally.Block, finallyEntryStatus);

            // A break or a continue that leaves the statement runs the finally block on its way.
            this.tracker.ApplyFinallyBlock(
                tryStatement,
                tryStatement.Finally.Block,
                driverStartedStatus,
                state => this.ProcessNode(tryStatement.Finally.Block, ReportNothing, state));
        }
    }

    private void CheckInvocation(InvocationExpressionSyntax invocation, Dictionary<string, bool> driverStartedStatus)
    {
        // Nothing to do until a driver variable is being tracked; skip the semantic bind for every
        // invocation seen before the first driver is declared.
        if (driverStartedStatus.Count == 0)
        {
            return;
        }

        // Only a call whose receiver chain roots in a tracked driver variable matters; the receiver's
        // type was checked when the variable was declared. Resolving the name first keeps the
        // expensive semantic bind to calls that can affect a tracked driver. The chain is read through
        // the wrappers a receiver may carry, so driver!.StartAsync() and driver?.StartAsync() are calls
        // on the driver exactly as driver.StartAsync() is.
        IdentifierNameSyntax? driverIdentifier = AnalyzerSymbolHelpers.GetMemberChainRoot(invocation.Expression, out int memberDepth);
        if (driverIdentifier is null || !driverStartedStatus.TryGetValue(driverIdentifier.Identifier.ValueText, out bool started))
        {
            return;
        }

        string driverVariableName = driverIdentifier.Identifier.ValueText;

        // State is keyed by name, and once a local's scope ends the name can bind to a field. When the arguments
        // replaced the driver, the call is on the one the variable held before them.
        if (AnalyzerSymbolHelpers.ContainsRebinding(invocation.ArgumentList, driverVariableName)
            || this.context.SemanticModel.GetSymbolInfo(driverIdentifier).Symbol is not ILocalSymbol
            || this.context.SemanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
        {
            return;
        }

        // Whether the call is on the driver itself rather than on something reached through it. The
        // receiver chain only has to *root* in a tracked driver for the call to arrive here, so
        // driver.Session.SubscribeAsync() and driver.Tracing.StartAsync() both do.
        bool isDirectDriverCall = memberDepth == 1;

        if (this.reportFilter(invocation))
        {
            this.handler(invocation, method, driverVariableName, started, isDirectDriverCall);
        }

        // StartAsync puts the driver in the started state; StopAsync returns it to the not-started
        // state, in which the runtime permits registration and a new start again.
        //
        // Only a call on the driver itself moves this state. A method of the same name on something
        // the driver exposes is a different lifecycle: a custom module with a command named StartAsync
        // (driver.Tracing.StartAsync()) would otherwise mark the driver started, making its real
        // StartAsync a reported duplicate, and a module's StopAsync would re-open registration while
        // the driver is running. The test is on the receiver rather than on the method's containing
        // type, because a custom driver type implementing the library's interfaces declares StartAsync
        // itself, and that call must still count.
        if (!isDirectDriverCall)
        {
            return;
        }

        if (method.Name == "StartAsync")
        {
            driverStartedStatus[driverVariableName] = true;
        }
        else if (method.Name == "StopAsync")
        {
            driverStartedStatus[driverVariableName] = false;
        }
    }
}
