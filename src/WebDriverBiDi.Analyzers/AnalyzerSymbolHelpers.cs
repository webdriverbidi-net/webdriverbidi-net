// <copyright file="AnalyzerSymbolHelpers.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

/// <summary>
/// Helper methods for identifying WebDriver BiDi driver-related symbols.
/// </summary>
internal static class AnalyzerSymbolHelpers
{
    private static readonly SyntaxKind[] LoopKinds =
        [SyntaxKind.ForStatement, SyntaxKind.ForEachStatement, SyntaxKind.ForEachVariableStatement, SyntaxKind.WhileStatement, SyntaxKind.DoStatement];

    // The methods an EventObserver<T> declares or inherits from object.
    private static readonly string[] ObserverMemberNames =
        ["StartCapturingTasks", "StopCapturingTasks", "WaitForCapturedTasksAsync", "WaitForCapturedTasksCompleteAsync", "GetCapturedTasks", "Unobserve", "Dispose", "DisposeAsync", "ToString", "Equals", "GetHashCode", "GetType"];

    private static readonly string[] CaptureMethodNames =
        ["StartCapturingTasks", "StopCapturingTasks", "WaitForCapturedTasksAsync", "WaitForCapturedTasksCompleteAsync", "GetCapturedTasks"];

    private static readonly string[] LibraryAssemblyNames =
        ["WebDriverBiDi", "WebDriverBiDi.Chromium", "WebDriverBiDi.Extensions", "WebDriverBiDi.Firefox"];

    private static readonly SyntaxKind[] ConditionalConstructKinds =
        [SyntaxKind.IfStatement, SyntaxKind.SwitchStatement, SyntaxKind.TryStatement, SyntaxKind.ConditionalExpression, SyntaxKind.SwitchExpression];

    /// <summary>
    /// The name of the diagnostic property that BIDI007 and BIDI023 set on a diagnostic for an operation that
    /// runs before an <c>async</c> handler's first <c>await</c>, telling their code fix that awaiting first is
    /// what moves the operation off the dispatching thread.
    /// </summary>
    internal const string RunsBeforeFirstAwaitPropertyName = "RunsBeforeFirstAwait";

    /// <summary>
    /// The diagnostic properties that mark an operation running before an <c>async</c> handler's first
    /// <c>await</c>.
    /// </summary>
    internal static readonly ImmutableDictionary<string, string?> RunsBeforeFirstAwaitProperties =
        ImmutableDictionary<string, string?>.Empty.Add(RunsBeforeFirstAwaitPropertyName, "true");

    /// <summary>
    /// Determines whether the symbol represents the driver: <c>BiDiDriver</c> itself, or a type implementing
    /// <c>IBiDiModuleHost</c> or <c>IBiDiDriverLifecycleManager</c>.
    /// </summary>
    /// <param name="type">The symbol to inspect.</param>
    /// <returns><see langword="true"/> if the symbol represents the driver; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// The driver's capabilities are split across the two interfaces: commands and event registration are
    /// declared on <c>IBiDiModuleHost</c>, and starting, stopping and disposal on
    /// <c>IBiDiDriverLifecycleManager</c>. Their member names do not overlap, so one predicate serves callers
    /// that look for either kind of member.
    /// </remarks>
    internal static bool IsCommandExecutorType(ITypeSymbol? type)
    {
        return HasTypeOrBaseOrInterface(type, "BiDiDriver", "IBiDiModuleHost", "IBiDiDriverLifecycleManager");
    }

    /// <summary>
    /// Determines whether a construction creates a <c>BiDiDriver</c> with the default transport: the
    /// library's own driver type, through a constructor that takes no <c>Transport</c>.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the expression.</param>
    /// <param name="creation">The construction to test.</param>
    /// <returns><see langword="true"/> if the driver uses the default WebSocket transport; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// A type deriving from <c>BiDiDriver</c> may hand its base a transport of its own, so only the
    /// library's type is judged.
    /// </remarks>
    internal static bool IsDefaultTransportConstruction(SemanticModel semanticModel, BaseObjectCreationExpressionSyntax creation)
    {
        return semanticModel.GetSymbolInfo(creation).Symbol is IMethodSymbol { ContainingType: { Name: "BiDiDriver" } driverType } constructor
            && IsInWebDriverBiDiNamespace(driverType)
            && constructor.Parameters.All(parameter => parameter.Type.Name != "Transport");
    }

    /// <summary>
    /// Determines whether an expression constructs a driver from a transport the calling code holds.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the expression.</param>
    /// <param name="expression">The expression to test.</param>
    /// <returns><see langword="true"/> when the construction passes a <c>Transport</c>.</returns>
    /// <remarks>
    /// <c>BiDiDriver.StartAsync</c> is <c>transport.ConnectAsync</c>, so such a driver is started by
    /// connecting that transport directly, which a walk of the driver variable never sees. A rule that
    /// tracks the started state must not treat it as known to be not started.
    /// </remarks>
    internal static bool IsDriverConstructedFromTransport(SemanticModel semanticModel, ExpressionSyntax expression)
    {
        return expression is BaseObjectCreationExpressionSyntax creation
            && semanticModel.GetSymbolInfo(creation).Symbol is IMethodSymbol constructor
            && constructor.Parameters.Any(parameter => IsLibraryTypeNamed(parameter.Type, "Transport"));
    }

    /// <summary>
    /// Determines whether constructing a driver may start it: a constructor of a consumer's own driver type calls
    /// <c>StartAsync</c>, itself or through the type's other members.
    /// </summary>
    /// <param name="driverType">The constructed type.</param>
    /// <returns><see langword="true"/> if a constructor may start the driver; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// Read from the names the declarations mention, so a type declared in another assembly is taken to start nothing.
    /// </remarks>
    internal static bool MayStartItself(ITypeSymbol? driverType)
    {
        return GetConsumerTypes(driverType).Any(type => MentionsStart(type, ".ctor", []));
    }

    /// <summary>
    /// Gets a type and the types it derives from, up to the first that the library or the runtime declares.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The types a consumer declares, the most derived first.</returns>
    internal static IEnumerable<INamedTypeSymbol> GetConsumerTypes(ITypeSymbol? type)
    {
        for (INamedTypeSymbol? current = type as INamedTypeSymbol; current is { SpecialType: SpecialType.None } && !IsInWebDriverBiDiNamespace(current); current = current.BaseType)
        {
            yield return current;
        }
    }

    /// <summary>
    /// Determines whether a consumer's own driver or module type may send a subscription itself: its source, or that
    /// of a type it derives from, mentions one, or cannot be read.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><see langword="true"/> if the type may subscribe; otherwise, including for the library's own types, <see langword="false"/>.</returns>
    internal static bool MaySubscribe(ITypeSymbol? type)
    {
        return GetConsumerTypes(type).Any(consumerType => consumerType.DeclaringSyntaxReferences.IsEmpty
            || consumerType.DeclaringSyntaxReferences
                .SelectMany(declaration => declaration.GetSyntax().DescendantNodes().OfType<SimpleNameSyntax>())
                .Any(mention => mention.Identifier.ValueText.StartsWith("Subscribe", StringComparison.Ordinal)));
    }

    private static bool MentionsStart(INamedTypeSymbol type, string memberName, HashSet<string> visitedNames)
    {
        return visitedNames.Add(memberName)
            && type.GetMembers(memberName)
                .SelectMany(member => member.DeclaringSyntaxReferences)
                .SelectMany(declaration => declaration.GetSyntax().DescendantNodes().OfType<SimpleNameSyntax>())
                .Any(mention => mention.Identifier.ValueText == "StartAsync" || MentionsStart(type, mention.Identifier.ValueText, visitedNames));
    }

    /// <summary>
    /// Determines whether the symbol represents a driver configuration capability.
    /// </summary>
    /// <param name="type">The symbol to inspect.</param>
    /// <returns><see langword="true"/> if the symbol represents a driver configuration capability; otherwise <see langword="false"/>.</returns>
    internal static bool IsDriverConfigurationType(ITypeSymbol? type)
    {
        return HasTypeOrBaseOrInterface(type, "BiDiDriver", "IBiDiDriverConfiguration");
    }

    /// <summary>
    /// Determines whether the given AddObserver invocation has the RunHandlerAsynchronously option.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="invocation">The AddObserver invocation to inspect.</param>
    /// <returns><see langword="true"/> if the RunHandlerAsynchronously option is present; otherwise <see langword="false"/>.</returns>
    internal static bool HasRunHandlerAsynchronouslyOption(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        foreach (ArgumentSyntax argument in invocation.ArgumentList.Arguments)
        {
            ITypeSymbol? argType = context.SemanticModel.GetTypeInfo(argument.Expression).Type;
            if (argType?.Name != "ObservableEventHandlerOptions")
            {
                continue;
            }

            // Resolve the option value semantically rather than by source text, which fails when the
            // option is passed through a variable. RunHandlerAsynchronously has the underlying value 1.
            // A non-constant argument (for example a variable) cannot be resolved at compile time, so
            // treat it as present to avoid a false positive on code that does opt in.
            Optional<object?> constantValue = context.SemanticModel.GetConstantValue(argument.Expression);
            if (!constantValue.HasValue || constantValue.Value is int and 1)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether an <c>AddObserver</c> invocation is bound to the overload whose handler is an
    /// <c>Action&lt;T&gt;</c>.
    /// </summary>
    /// <param name="addObserverMethod">The resolved AddObserver overload.</param>
    /// <returns><see langword="true"/> if the handler parameter is an <c>Action&lt;T&gt;</c>; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// With <c>RunHandlerAsynchronously</c> the library queues the whole of such a handler to the thread pool,
    /// so none of it runs on the thread dispatching the event. A <c>Task</c>-returning handler is different:
    /// the option detaches only the task it returns, so the code that runs before the handler returns that
    /// task still runs on the dispatching thread.
    /// </remarks>
    internal static bool IsBoundToActionOverload(IMethodSymbol addObserverMethod)
    {
        return addObserverMethod.Parameters[0].Type.Name == "Action";
    }

    /// <summary>
    /// Determines whether a handler passed to <c>AddObserver</c> is <c>async</c>: an <c>async</c> lambda or
    /// anonymous method, or a method group that resolves to an <c>async</c> method.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="handler">The handler expression.</param>
    /// <returns><see langword="true"/> if the handler is <c>async</c>; otherwise <see langword="false"/>.</returns>
    internal static bool IsAsyncHandler(SyntaxNodeAnalysisContext context, ExpressionSyntax handler)
    {
        return handler switch
        {
            AnonymousFunctionExpressionSyntax anonymousFunction => anonymousFunction.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword),
            IdentifierNameSyntax or MemberAccessExpressionSyntax => context.SemanticModel.GetSymbolInfo(handler).Symbol switch
            {
                IMethodSymbol method => (method.PartialImplementationPart ?? method).IsAsync,
                ILocalSymbol local => GetLambdaHeldInLocal(local, context.SemanticModel)?.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword) == true,
                _ => false,
            },
            _ => false,
        };
    }

    /// <summary>
    /// Gets the lambda or anonymous method a handler expression names through a local variable, when the local is
    /// declared with one and never given another value.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the handler expression's tree.</param>
    /// <param name="handler">The handler expression.</param>
    /// <returns>The anonymous function, or <see langword="null"/> when the expression does not name such a local.</returns>
    /// <remarks>
    /// <c>Action&lt;EntryAddedEventArgs&gt; handler = e =&gt; Thread.Sleep(1000); observable.AddObserver(handler);</c> passes
    /// exactly the handler an inline lambda would, so the rules that inspect a handler's body read it through the local.
    /// A local that is assigned again, or passed by reference, may hold a different delegate by the time it is passed,
    /// and is left unresolved rather than guessed at.
    /// </remarks>
    internal static AnonymousFunctionExpressionSyntax? GetLambdaHeldInLocal(SemanticModel semanticModel, ExpressionSyntax handler)
    {
        return handler is IdentifierNameSyntax && semanticModel.GetSymbolInfo(handler).Symbol is ILocalSymbol local
            ? GetLambdaHeldInLocal(local, semanticModel)
            : null;
    }

    /// <summary>
    /// Gets the descendant nodes of the scope a local variable is declared in, which is everywhere the local can be
    /// mentioned.
    /// </summary>
    /// <param name="declarator">The local's declarator.</param>
    /// <returns>The descendant nodes of the local's scope.</returns>
    /// <remarks>
    /// A local's scope is the block that declares it; for a local declared in a switch section it is the whole switch
    /// block, and for a top-level statement it is the program's global statements. A local declared by a
    /// <c>for</c>, <c>using</c> or <c>fixed</c> statement is searched through the block enclosing that statement,
    /// which contains its real scope. Searching the scope rather than the whole member keeps a same-named local in a
    /// sibling scope from being mistaken for this one.
    /// </remarks>
    internal static IEnumerable<SyntaxNode> GetLocalScopeDescendantNodes(VariableDeclaratorSyntax declarator)
    {
        // declarator → variable declaration → declaring statement → the statement's container. Every local is
        // declared inside a statement, and every statement has a container, so the chain is always complete.
        SyntaxNode scope = declarator.Parent!.Parent!.Parent!;

        // A label is not a scope: the local lives in whatever contains the labeled statement.
        while (scope is LabeledStatementSyntax)
        {
            scope = scope.Parent!;
        }

        if (scope is SwitchSectionSyntax or GlobalStatementSyntax)
        {
            scope = scope.Parent!;
        }

        return scope is CompilationUnitSyntax ? GetBodyDescendantNodes(scope) : scope.DescendantNodes();
    }

    private static AnonymousFunctionExpressionSyntax? GetLambdaHeldInLocal(ILocalSymbol local, SemanticModel semanticModel)
    {
        if (local.DeclaringSyntaxReferences[0].GetSyntax() is not VariableDeclaratorSyntax { Initializer: { } initializer } declarator
            || UnwrapHandler(initializer.Value) is not AnonymousFunctionExpressionSyntax anonymousFunction)
        {
            return null;
        }

        return GetLocalScopeDescendantNodes(declarator).Any(node => MayRebind(node, local, semanticModel)) ? null : anonymousFunction;
    }

    /// <summary>
    /// Determines whether a node's source contains an identifier of the given name.
    /// </summary>
    /// <param name="node">The node to scan.</param>
    /// <param name="identifierName">The identifier to look for.</param>
    /// <returns><see langword="true"/> when the name appears anywhere in the node.</returns>
    /// <remarks>
    /// A prefilter for a rule that cannot report without a particular call: scanning tokens costs
    /// nothing next to the binds the rule's walk would otherwise perform on every member it sees.
    /// </remarks>
    internal static bool ContainsIdentifier(SyntaxNode node, string identifierName)
    {
        foreach (SyntaxToken token in node.DescendantTokens())
        {
            if (token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == identifierName)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether a block contains a call of the given name made directly on the given variable, through
    /// whatever wrappers the receiver carries (<c>driver!.StopAsync()</c>, <c>driver?.StopAsync()</c>).
    /// </summary>
    /// <param name="block">The block to scan.</param>
    /// <param name="variableName">The variable the call must be made on.</param>
    /// <param name="methodName">The method name to look for.</param>
    /// <returns><see langword="true"/> when the block contains such a call.</returns>
    /// <remarks>
    /// A <c>catch</c> or <c>finally</c> may begin after any prefix of the <c>try</c> has run, so what
    /// matters there is whether the state could have been changed at all, not what it is at the end of
    /// the block: a <c>try</c> that stops and restarts a driver leaves it started, yet a <c>catch</c>
    /// can be entered between the two. The scan does not descend into a nested function, whose body
    /// runs only when that delegate is invoked.
    /// </remarks>
    internal static bool ContainsCallOnVariable(SyntaxNode block, string variableName, string methodName)
    {
        foreach (InvocationExpressionSyntax invocation in block.DescendantNodes(DoesNotBeginNestedFunction).OfType<InvocationExpressionSyntax>())
        {
            string? invokedName = invocation.Expression switch
            {
                MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText,
                MemberBindingExpressionSyntax memberBinding => memberBinding.Name.Identifier.ValueText,
                _ => null,
            };

            if (invokedName == methodName
                && GetMemberChainRoot(invocation.Expression, out int memberDepth)?.Identifier.ValueText == variableName
                && memberDepth == 1)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether a block assigns to the given variable.
    /// </summary>
    /// <param name="block">The block to scan.</param>
    /// <param name="variableName">The variable name.</param>
    /// <returns><see langword="true"/> when the block assigns to the name.</returns>
    /// <remarks>
    /// Rebinding replaces the object the name refers to, so any state accumulated for it stops
    /// holding from that point on; a <c>catch</c> entered after the assignment sees the new object.
    /// </remarks>
    internal static bool ContainsRebinding(SyntaxNode block, string variableName)
    {
        return block.DescendantNodes(DoesNotBeginNestedFunction)
            .OfType<AssignmentExpressionSyntax>()
            .Any(assignment => GetAssignedIdentifiers(assignment).Any(assigned => assigned.Identifier.ValueText == variableName));
    }

    /// <summary>
    /// Determines whether an expression is the target of an assignment, in parentheses or not.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns><see langword="true"/> if it is assigned to; otherwise <see langword="false"/>.</returns>
    internal static bool IsAssignedTo(ExpressionSyntax expression)
    {
        SyntaxNode target = PeelExpressionWrappers(expression);
        return target.Parent is AssignmentExpressionSyntax assignment && assignment.Left == target;
    }

    /// <summary>
    /// Gets the variable, declared before a <c>using</c> statement, whose object the statement has disposed by its end:
    /// <c>using (driver)</c> or <c>using (driver = ...)</c>.
    /// </summary>
    /// <param name="usingStatement">The statement.</param>
    /// <param name="trackedVariables">The state of the variables followed, keyed by name.</param>
    /// <returns>The name, or <see langword="null"/> if the statement disposes no such variable, or its body gives it another object.</returns>
    internal static string? GetVariableDisposedByUsing(UsingStatementSyntax usingStatement, Dictionary<string, bool> trackedVariables)
    {
        ExpressionSyntax? resource = usingStatement.Expression is null ? null : Unwrap(usingStatement.Expression);
        return (resource is AssignmentExpressionSyntax assignment ? Unwrap(assignment.Left) : resource) is IdentifierNameSyntax identifier
            && trackedVariables.ContainsKey(identifier.Identifier.ValueText)
            && !ContainsRebinding(usingStatement.Statement, identifier.Identifier.ValueText)
            ? identifier.Identifier.ValueText
            : null;
    }

    /// <summary>
    /// Gets the variables an assignment rebinds: its target, or each target of a deconstruction
    /// (<c>(first, second) = (second, first)</c>).
    /// </summary>
    /// <param name="assignment">The assignment.</param>
    /// <returns>The identifiers assigned to.</returns>
    internal static IEnumerable<IdentifierNameSyntax> GetAssignedIdentifiers(AssignmentExpressionSyntax assignment)
    {
        return GetAssignedIdentifiers(assignment.Left);
    }

    private static IEnumerable<IdentifierNameSyntax> GetAssignedIdentifiers(ExpressionSyntax target)
    {
        return GetAssignedTargets(target).OfType<IdentifierNameSyntax>();
    }

    private static IEnumerable<ExpressionSyntax> GetAssignedTargets(ExpressionSyntax target)
    {
        ExpressionSyntax unwrapped = Unwrap(target);
        return unwrapped is TupleExpressionSyntax tuple
            ? tuple.Arguments.SelectMany(argument => GetAssignedTargets(argument.Expression))
            : [unwrapped];
    }

    /// <summary>
    /// Determines whether a node is a construct that may give a variable another value: an assignment or a
    /// deconstruction to it, or a reference taken to it (<c>Replace(ref driver)</c>, <c>ref BiDiDriver alias = ref driver</c>).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="variable">The variable.</param>
    /// <param name="semanticModel">The semantic model for the node.</param>
    /// <returns><see langword="true"/> if the node itself may rebind the variable; otherwise <see langword="false"/>.</returns>
    internal static bool MayRebind(SyntaxNode node, ISymbol variable, SemanticModel semanticModel)
    {
        IEnumerable<ExpressionSyntax> targets = node switch
        {
            AssignmentExpressionSyntax assignment => GetAssignedTargets(assignment.Left),
            ArgumentSyntax argument when !argument.RefKindKeyword.IsKind(SyntaxKind.None) => [argument.Expression],
            RefExpressionSyntax reference => [reference.Expression],
            _ => [],
        };
        // The names are compared first because binding costs far more.
        return targets.Select(Unwrap).Any(target =>
            (target is not IdentifierNameSyntax identifier || identifier.Identifier.ValueText == variable.Name)
            && SymbolEqualityComparer.Default.Equals(semanticModel.GetSymbolInfo(target).Symbol, variable));
    }

    /// <summary>
    /// Gets the argument bound to a parameter of the given name, whether it is written positionally or
    /// by name.
    /// </summary>
    /// <param name="invocation">The invocation whose arguments to search.</param>
    /// <param name="method">The method the invocation binds to.</param>
    /// <param name="parameterName">The parameter's name.</param>
    /// <returns>The argument, or <see langword="null"/> when the call passes none.</returns>
    /// <remarks>
    /// <c>AddObserver(handlerOptions: …, handler: …)</c> is the same call as the positional form, so a
    /// rule that reads <c>Arguments[0]</c> analyzes the wrong expression, or none.
    /// </remarks>
    internal static ArgumentSyntax? GetArgumentForParameter(InvocationExpressionSyntax invocation, IMethodSymbol method, string parameterName)
    {
        return GetArgumentForParameter(invocation.ArgumentList, method, parameterName);
    }

    /// <summary>
    /// Gets the argument bound to a method's first parameter, whether it is written positionally or by name.
    /// </summary>
    /// <param name="invocation">The invocation whose arguments to search.</param>
    /// <param name="method">The method the invocation binds to.</param>
    /// <returns>The argument, or <see langword="null"/> when the method has no parameters or the call passes none for the first.</returns>
    /// <remarks>
    /// <c>Session.SubscribeAsync</c> and the driver's <c>ExecuteCommandAsync</c> both take the command parameters first,
    /// so <c>SubscribeAsync(timeoutOverride: …, commandParameters: …)</c> is the same call as the positional form.
    /// </remarks>
    internal static ArgumentSyntax? GetArgumentForFirstParameter(InvocationExpressionSyntax invocation, IMethodSymbol method)
    {
        return method.Parameters.Length == 0 ? null : GetArgumentForParameter(invocation, method, method.Parameters[0].Name);
    }

    /// <summary>
    /// Gets the arguments naming the events of a <c>SubscribeCommandParameters</c> construction, whether they are written
    /// positionally or by name.
    /// </summary>
    /// <param name="semanticModel">The semantic model of the construction's document.</param>
    /// <param name="objectCreation">The construction.</param>
    /// <param name="argumentList">The construction's argument list, which passes at least one argument.</param>
    /// <returns>The events arguments, or <see langword="null"/> when the construction binds to no constructor.</returns>
    /// <remarks>
    /// Both constructors require their first parameter, <c>events</c> or <c>eventName</c>, so a construction that binds
    /// passes an argument for it. Any more event names are for the <see langword="params"/> parameter after
    /// <c>eventName</c>, as single arguments or as one array.
    /// </remarks>
    internal static IReadOnlyList<ExpressionSyntax>? GetSubscribeEventsArguments(SemanticModel semanticModel, BaseObjectCreationExpressionSyntax objectCreation, ArgumentListSyntax argumentList)
    {
        if (semanticModel.GetSymbolInfo(objectCreation).Symbol is not IMethodSymbol constructor)
        {
            return null;
        }

        List<ExpressionSyntax> eventsArguments = [GetArgumentForParameter(argumentList, constructor, constructor.Parameters[0].Name)!.Expression];
        IParameterSymbol lastParameter = constructor.Parameters[constructor.Parameters.Length - 1];
        if (lastParameter.IsParams)
        {
            eventsArguments.AddRange(argumentList.Arguments
                .Where((argument, index) => argument.NameColon is null ? index >= lastParameter.Ordinal : argument.NameColon.Name.Identifier.ValueText == lastParameter.Name)
                .Select(argument => argument.Expression));
        }

        return eventsArguments;
    }

    /// <summary>
    /// Gets the argument in an argument list bound to a parameter of the given name, whether it is written
    /// positionally or by name.
    /// </summary>
    /// <param name="argumentList">The argument list to search.</param>
    /// <param name="method">The method or constructor the argument list binds to.</param>
    /// <param name="parameterName">The parameter's name.</param>
    /// <returns>The argument, or <see langword="null"/> when the call passes none.</returns>
    internal static ArgumentSyntax? GetArgumentForParameter(BaseArgumentListSyntax argumentList, IMethodSymbol method, string parameterName)
    {
        SeparatedSyntaxList<ArgumentSyntax> arguments = argumentList.Arguments;
        ArgumentSyntax? namedArgument = arguments.FirstOrDefault(argument => argument.NameColon?.Name.Identifier.ValueText == parameterName);
        if (namedArgument is not null)
        {
            return namedArgument;
        }

        // Written without a name, an argument sits at its parameter's position: C# permits a positional
        // argument only there. The parameter may be absent, or optional and omitted, in which case the
        // argument at its position, if any, is named for another parameter.
        IParameterSymbol? parameter = method.Parameters.FirstOrDefault(candidate => candidate.Name == parameterName);
        if (parameter is null || parameter.Ordinal >= arguments.Count || arguments[parameter.Ordinal].NameColon is not null)
        {
            return null;
        }

        return arguments[parameter.Ordinal];
    }

    /// <summary>
    /// Determines whether a method waits with a timeout, by taking one.
    /// </summary>
    /// <param name="method">The method the invocation binds to.</param>
    /// <returns><see langword="true"/> if the method declares a timeout parameter; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// <c>Monitor.TryEnter(object)</c> takes the lock or returns immediately, so it never blocks; the
    /// overloads that take <c>millisecondsTimeout</c> or <c>timeout</c> do. The parameter names are the
    /// framework's own, the same ones <see cref="HasZeroTimeoutArgument"/> reads.
    /// </remarks>
    internal static bool HasTimeoutParameter(IMethodSymbol method)
    {
        return method.Parameters.Any(parameter => parameter.Name is "millisecondsTimeout" or "timeout");
    }

    /// <summary>
    /// Determines whether a call to a synchronization method is given an explicit timeout of zero, which makes it
    /// return at once rather than wait: <c>semaphore.Wait(0)</c>, <c>handle.WaitOne(TimeSpan.Zero)</c>.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the invocation's tree.</param>
    /// <param name="invocation">The invocation.</param>
    /// <param name="method">The method the invocation binds to.</param>
    /// <returns><see langword="true"/> if the timeout argument is written as zero; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// The timeout is recognized by its parameter name, <c>millisecondsTimeout</c> or <c>timeout</c>, which is what
    /// every waiting method in the framework calls it. <c>Thread.Sleep</c> also names its parameter
    /// <c>millisecondsTimeout</c>, but a sleep is not a poll, and the caller excludes it. An argument beyond the
    /// method's parameter list belongs to a <c>params</c> array (<c>Task.WaitAll(first, second)</c>), which is never
    /// a timeout.
    /// </remarks>
    internal static bool HasZeroTimeoutArgument(SemanticModel semanticModel, InvocationExpressionSyntax invocation, IMethodSymbol method)
    {
        SeparatedSyntaxList<ArgumentSyntax> arguments = invocation.ArgumentList.Arguments;
        for (int i = 0; i < arguments.Count && i < method.Parameters.Length; i++)
        {
            ArgumentSyntax argument = arguments[i];
            string parameterName = argument.NameColon is null ? method.Parameters[i].Name : argument.NameColon.Name.Identifier.ValueText;
            if (parameterName is not ("millisecondsTimeout" or "timeout"))
            {
                continue;
            }

            return IsZeroTimeout(semanticModel, argument.Expression);
        }

        return false;
    }

    /// <summary>
    /// Determines whether a timeout is written as zero: <c>0</c>, <c>TimeSpan.Zero</c>, <c>default</c>, or a
    /// <c>TimeSpan</c> made from nothing but zeros (<c>TimeSpan.FromSeconds(0)</c>, <c>new TimeSpan(0)</c>).
    /// </summary>
    private static bool IsZeroTimeout(SemanticModel semanticModel, ExpressionSyntax timeout)
    {
        ExpressionSyntax value = Unwrap(timeout);
        return IsZeroConstant(semanticModel, value)
            || value.IsKind(SyntaxKind.DefaultLiteralExpression)
            || (semanticModel.GetSymbolInfo(value).Symbol is { ContainingType: { Name: "TimeSpan", ContainingNamespace.Name: "System" } } member && value switch
            {
                InvocationExpressionSyntax factory => member.Name.StartsWith("From", StringComparison.Ordinal) && factory.ArgumentList.Arguments.All(argument => IsZeroConstant(semanticModel, argument.Expression)),
                BaseObjectCreationExpressionSyntax creation => creation.ArgumentList is null || creation.ArgumentList.Arguments.All(argument => IsZeroConstant(semanticModel, argument.Expression)),
                _ => member.Name == "Zero",
            })
            || value is DefaultExpressionSyntax;
    }

    private static bool IsZeroConstant(SemanticModel semanticModel, ExpressionSyntax expression)
    {
        return semanticModel.GetConstantValue(expression).Value is 0 or 0L or 0D;
    }

    /// <summary>
    /// Gets a predicate telling whether a node of an <c>async</c> handler's body may run before the handler first
    /// yields, which is to say on the thread that invoked the handler.
    /// </summary>
    /// <param name="handlerBody">The body of the <c>async</c> handler.</param>
    /// <returns>A predicate that is <see langword="true"/> for a node that may run before the handler first yields.</returns>
    /// <remarks>
    /// <para>
    /// An <c>async</c> handler runs synchronously until it awaits something that has not completed, and
    /// <c>RunHandlerAsynchronously</c> detaches only what follows. Whether a particular <c>await</c> completes
    /// synchronously is decided at run time, so each one is taken as a point the handler yields. Its operand is
    /// evaluated before it yields, so a node inside the operand runs before that point, while a node that contains
    /// the <c>await</c> (a call taking the awaited value as an argument, say) runs only after it. An
    /// <c>await foreach</c> yields once its collection expression has been evaluated.
    /// </para>
    /// <para>
    /// A node runs after the handler has yielded only when some <c>await</c> is finished before the node begins
    /// and runs on every path to it. An <c>await</c> in a part of a statement or expression that may be skipped
    /// (a branch of an <c>if</c> or a conditional expression, a <c>switch</c> section or arm, the right operand of
    /// <c>&amp;&amp;</c>, <c>||</c>, <c>??</c> or <c>??=</c>, what follows a <c>?.</c>, the body of a
    /// <c>while</c>, <c>for</c> or <c>foreach</c> loop, a <c>catch</c> clause, or a <c>try</c> block that has
    /// one) counts only for nodes inside that same part. An <c>await</c> inside a nested function does not make
    /// the handler yield, and an <c>await using</c> yields only when its scope ends, so neither counts. A jump
    /// that skips an <c>await</c> (<c>break</c>, <c>continue</c>, <c>goto</c>) is not followed.
    /// </para>
    /// </remarks>
    internal static Func<SyntaxNode, bool> GetRunsBeforeFirstYield(SyntaxNode handlerBody)
    {
        List<SyntaxNode> yields = handlerBody.DescendantNodesAndSelf(DoesNotBeginNestedFunction)
            .Where(node => node is AwaitExpressionSyntax || (node is CommonForEachStatementSyntax forEachStatement && forEachStatement.AwaitKeyword.IsKind(SyntaxKind.AwaitKeyword)))
            .ToList();
        return node => !yields.Any(yield => HasYieldedBefore(yield, node));
    }

    /// <summary>
    /// Gets a predicate telling whether a node of an <c>async</c> handler's body may run after the handler has
    /// yielded, on whichever path reaches it.
    /// </summary>
    /// <param name="handlerBody">The body of the <c>async</c> handler.</param>
    /// <returns>A predicate that is <see langword="true"/> for a node that may run after an <c>await</c>.</returns>
    /// <remarks>
    /// Not the negation of <see cref="GetRunsBeforeFirstYield"/>: a node that follows an <c>await</c> a branch may
    /// skip satisfies both. An <c>await</c> later in an enclosing loop counts, since the next iteration follows it, and
    /// so does the disposal at the end of an <c>await using</c>. A <c>goto</c> is not followed.
    /// </remarks>
    internal static Func<SyntaxNode, bool> GetMayRunAfterYield(SyntaxNode handlerBody)
    {
        // The disposal of an await using declaration comes at the end of the block that holds it.
        List<SyntaxNode> yields = handlerBody.DescendantNodesAndSelf(DoesNotBeginNestedFunction)
            .Where(node => node is AwaitExpressionSyntax
                || (node is CommonForEachStatementSyntax forEachStatement && forEachStatement.AwaitKeyword.IsKind(SyntaxKind.AwaitKeyword))
                || (node is UsingStatementSyntax usingStatement && usingStatement.AwaitKeyword.IsKind(SyntaxKind.AwaitKeyword))
                || (node is LocalDeclarationStatementSyntax declaration && declaration.AwaitKeyword.IsKind(SyntaxKind.AwaitKeyword)))
            .Select(node => node is LocalDeclarationStatementSyntax ? node.Parent! : node)
            .ToList();
        return node => yields.Any(yield => MayYieldBefore(yield, node));
    }

    private static bool MayYieldBefore(SyntaxNode yield, SyntaxNode node)
    {
        // An await in an argument of a call is finished before the call.
        if (node.Span.Contains(yield.Span))
        {
            return true;
        }

        if (node.SpanStart >= GetYieldPosition(yield))
        {
            return yield.Span.Contains(node.Span) || MayRunAfter(yield, node);
        }

        return yield.Ancestors().Any(loop => IsLoop(loop) && IsRepeatedBy(loop, node) && !AlwaysLeaves(yield, loop, loop));
    }

    private static int GetYieldPosition(SyntaxNode yield)
    {
        return yield is CommonForEachStatementSyntax forEachStatement ? forEachStatement.Expression.Span.End : yield.Span.End;
    }

    // Whether a loop runs a node again on each iteration.
    private static bool IsRepeatedBy(SyntaxNode loop, SyntaxNode node)
    {
        return loop.Span.Contains(node.Span) && loop switch
        {
            ForStatementSyntax forStatement => node.SpanStart > forStatement.FirstSemicolonToken.SpanStart,
            CommonForEachStatementSyntax forEach => forEach.Statement.Span.Contains(node.Span),
            _ => true,
        };
    }

    private static bool HasYieldedBefore(SyntaxNode yield, SyntaxNode node)
    {
        if (node.SpanStart < GetYieldPosition(yield) && !node.Span.Contains(yield.Span))
        {
            return false;
        }

        // Climb from the yield to the nearest node that holds both. The handler body does, so one always exists.
        SyntaxNode current = yield;
        while (!current.Span.Contains(node.Span))
        {
            SyntaxNode parent = current.Parent!;
            if (MaySkip(parent, current, node))
            {
                return false;
            }

            current = parent;
        }

        return true;
    }

    // Whether execution may reach the node without running this child of the parent.
    private static bool MaySkip(SyntaxNode parent, SyntaxNode child, SyntaxNode node)
    {
        return parent switch
        {
            IfStatementSyntax ifStatement => child != ifStatement.Condition,
            ConditionalExpressionSyntax conditional => child != conditional.Condition,
            SwitchStatementSyntax => child is SwitchSectionSyntax,
            SwitchExpressionSyntax => child is SwitchExpressionArmSyntax,
            BinaryExpressionSyntax binary => child == binary.Right && binary.Kind() is SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression or SyntaxKind.CoalesceExpression,
            AssignmentExpressionSyntax assignment => child == assignment.Right && assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression),
            ConditionalAccessExpressionSyntax conditionalAccess => child == conditionalAccess.WhenNotNull,
            WhileStatementSyntax whileStatement => child == whileStatement.Statement,
            ForStatementSyntax forStatement => child == forStatement.Statement || forStatement.Incrementors.Any(incrementor => incrementor == child),
            CommonForEachStatementSyntax forEach => child == forEach.Statement,

            // An exception thrown before the await reaches a catch clause, the finally clause, and, once caught,
            // the code after the statement.
            TryStatementSyntax tryStatement => child is CatchClauseSyntax
                || (child == tryStatement.Block && (tryStatement.Catches.Count > 0 || tryStatement.Span.Contains(node.Span))),
            _ => false,
        };
    }

    /// <summary>
    /// Determines whether an argument hands the driver to the constructor of a module.
    /// </summary>
    /// <param name="argument">The argument mentioning the driver.</param>
    /// <param name="semanticModel">The semantic model for the member.</param>
    /// <returns><see langword="true"/> if the argument constructs a module; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// The documented way to add a custom module is <c>driver.RegisterModule(new CustomModule(driver))</c>:
    /// the driver is passed to the module's constructor, which hands it to the <c>Module</c> base class
    /// so the module can issue commands through it later. A module holds the driver; it neither starts it nor
    /// disposes it. Treating that argument as a hand-off would switch the lifecycle rules off for every method
    /// that registers a custom module, which is precisely the set-up code they exist to check.
    /// </remarks>
    internal static bool IsModuleConstructionArgument(ArgumentSyntax argument, SemanticModel semanticModel)
    {
        return argument.Parent is ArgumentListSyntax { Parent: BaseObjectCreationExpressionSyntax creation }
            && semanticModel.GetTypeInfo(creation).Type is INamedTypeSymbol createdType
            && IsModuleSubclass(createdType);
    }

    /// <summary>
    /// Determines whether a node in a loop's body runs on every iteration that is entered, because no branch inside the
    /// body encloses it.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="loopBody">The body of the loop.</param>
    /// <returns><see langword="true"/> if the node runs on every iteration; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// Such a node runs on the first iteration, and if it throws there no later iteration is reached, so a rule judging
    /// it needs only the state the first iteration reaches it with. A node after a <c>continue</c> does not: the first
    /// iterations may skip it.
    /// </remarks>
    internal static bool RunsOnEveryIteration(SyntaxNode node, StatementSyntax loopBody)
    {
        // The body itself may be a branch: while (...) if (...) ... else ...;
        return !node.Ancestors().TakeWhile(ancestor => ancestor != loopBody.Parent).Any(IsBranchingConstruct)
            && !IsAfterContinue(node, loopBody);
    }

    // The increments of a for loop and the condition of a do...while loop run after a continue as well, but are outside the body.
    private static bool IsAfterContinue(SyntaxNode node, StatementSyntax loopBody)
    {
        return loopBody.Span.Contains(node.Span)
            && loopBody.DescendantNodes().OfType<ContinueStatementSyntax>().Any(jump =>
                jump.SpanStart < node.SpanStart && jump.Ancestors().First(IsLoop) == loopBody.Parent);
    }

    /// <summary>
    /// Determines whether a node is a <c>for</c>, <c>foreach</c>, <c>while</c> or <c>do</c> statement.
    /// </summary>
    /// <param name="node">The node to inspect.</param>
    /// <returns><see langword="true"/> if the node is a loop; otherwise <see langword="false"/>.</returns>
    internal static bool IsLoop(SyntaxNode node)
    {
        return Array.IndexOf(LoopKinds, node.Kind()) >= 0;
    }

    /// <summary>
    /// Determines whether a <c>switch</c> statement has a <c>default</c> section, so that one of its sections always runs.
    /// </summary>
    /// <param name="switchStatement">The <c>switch</c> statement to inspect.</param>
    /// <returns><see langword="true"/> if the statement has a <c>default</c> section; otherwise <see langword="false"/>.</returns>
    internal static bool HasDefaultSection(SwitchStatementSyntax switchStatement)
    {
        return switchStatement.Sections.Any(section => section.Labels.Any(label => label is DefaultSwitchLabelSyntax));
    }

    private static bool IsBranchingConstruct(SyntaxNode node)
    {
        return IsLoop(node) || Array.IndexOf(ConditionalConstructKinds, node.Kind()) >= 0 || IsShortCircuitOperation(node);
    }

    /// <summary>
    /// Gets the parts of a <c>for</c> statement that run once, before its condition is first tested: its declaration or
    /// initializers.
    /// </summary>
    /// <param name="forStatement">The <c>for</c> statement.</param>
    /// <returns>The nodes, in the order they run.</returns>
    internal static IEnumerable<SyntaxNode> GetForLoopPreamble(ForStatementSyntax forStatement)
    {
        return forStatement.ChildNodes().Where(child =>
            child != forStatement.Statement && child != forStatement.Condition && !forStatement.Incrementors.Contains(child));
    }

    /// <summary>
    /// Determines whether a mention of a variable reads a property of it: <c>driver.IsStarted</c>,
    /// <c>driver?.IsStarted</c>, or <c>driver is { IsStarted: true }</c>.
    /// </summary>
    /// <param name="identifier">The mention.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <returns><see langword="true"/> if the mention reads the property; otherwise <see langword="false"/>.</returns>
    internal static bool IsReadThrough(IdentifierNameSyntax identifier, string propertyName)
    {
        SyntaxNode mention = PeelExpressionWrappers(identifier);
        return mention.Parent switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Expression == mention && memberAccess.Name.Identifier.ValueText == propertyName,

            // An expression directly under a conditional access, or under an is pattern, is always its receiver.
            ConditionalAccessExpressionSyntax conditionalAccess => GetReceiverMemberBinding(conditionalAccess)?.Name.Identifier.ValueText == propertyName,
            IsPatternExpressionSyntax patternMatch => patternMatch.Pattern.DescendantNodesAndSelf().OfType<SubpatternSyntax>()
                .Any(subpattern => subpattern.ExpressionColon?.Expression is IdentifierNameSyntax name && name.Identifier.ValueText == propertyName),
            _ => false,
        };
    }

    /// <summary>
    /// Reorders nodes given in document order so that each call and each assignment comes after what is inside it: a
    /// call is made once its arguments have been evaluated, and a variable assigned once the new value has been.
    /// </summary>
    /// <param name="nodes">The nodes, in document order.</param>
    /// <returns>The same nodes, in the order they take effect.</returns>
    internal static IEnumerable<SyntaxNode> InEvaluationOrder(IEnumerable<SyntaxNode> nodes)
    {
        Stack<SyntaxNode> pending = new();
        foreach (SyntaxNode node in nodes)
        {
            while (pending.Count > 0 && pending.Peek().Span.End <= node.SpanStart)
            {
                yield return pending.Pop();
            }

            if (node is InvocationExpressionSyntax or AssignmentExpressionSyntax)
            {
                pending.Push(node);
            }
            else
            {
                yield return node;
            }
        }

        while (pending.Count > 0)
        {
            yield return pending.Pop();
        }
    }

    /// <summary>
    /// Stops tracking every name that at least one path through a branch no longer tracks.
    /// </summary>
    /// <param name="state">The state at the branch point, keyed by local variable name, updated in place.</param>
    /// <param name="pathStates">The state at the end of each path through the branch.</param>
    /// <remarks>
    /// A path that declared a variable reusing a sibling scope's name forgot that name, so after the branch the name
    /// may refer to either variable, and neither state applies.
    /// </remarks>
    internal static void ForgetNamesUntrackedOnAnyPath(Dictionary<string, bool> state, IEnumerable<Dictionary<string, bool>> pathStates)
    {
        foreach (Dictionary<string, bool> pathState in pathStates)
        {
            foreach (string name in state.Keys.Where(name => !pathState.ContainsKey(name)).ToList())
            {
                state.Remove(name);
            }
        }
    }

    /// <summary>
    /// Removes the loop variables a <c>foreach</c> statement declares from a walk's name-keyed state.
    /// </summary>
    /// <param name="forEachStatement">The <c>foreach</c> statement.</param>
    /// <param name="state">The state, keyed by local variable name.</param>
    /// <remarks>
    /// A local cannot share its name with a local of an enclosing scope, so a loop variable can only reuse the name
    /// of a sibling scope's variable, whose state says nothing about the loop variable.
    /// </remarks>
    internal static void ForgetForEachVariables(CommonForEachStatementSyntax forEachStatement, Dictionary<string, bool> state)
    {
        if (forEachStatement is ForEachStatementSyntax simpleForEach)
        {
            state.Remove(simpleForEach.Identifier.ValueText);
            return;
        }

        foreach (SingleVariableDesignationSyntax designation in ((ForEachVariableStatementSyntax)forEachStatement).Variable.DescendantNodes().OfType<SingleVariableDesignationSyntax>())
        {
            state.Remove(designation.Identifier.ValueText);
        }
    }

    /// <summary>
    /// Determines whether a node is an operation whose right operand is evaluated only on some paths: a conditional
    /// logical operator (<c>&amp;&amp;</c> or <c>||</c>), the null-coalescing operator (<c>??</c>), or a
    /// null-coalescing assignment (<c>??=</c>).
    /// </summary>
    /// <param name="node">The node to inspect.</param>
    /// <returns><see langword="true"/> if the node is such an operation; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// The rules that track a driver's state walk the right operand of these operations as a path that may not run,
    /// exactly as they walk the branch of an <c>if</c> statement without an <c>else</c>.
    /// </remarks>
    internal static bool IsShortCircuitOperation(SyntaxNode node)
    {
        return node.IsKind(SyntaxKind.LogicalAndExpression)
            || node.IsKind(SyntaxKind.LogicalOrExpression)
            || node.IsKind(SyntaxKind.CoalesceExpression)
            || node.IsKind(SyntaxKind.CoalesceAssignmentExpression);
    }

    /// <summary>
    /// Gets the operations of a chain such as <c>a || b || c</c>, which nests in its left operand.
    /// </summary>
    /// <param name="operation">The outermost operation.</param>
    /// <returns>The operations in the order their right operands are evaluated; the first one's left operand comes before them all.</returns>
    /// <remarks>
    /// Walking the chain in a loop rather than by recursion keeps a very long one from overflowing the compiler's stack.
    /// </remarks>
    internal static IReadOnlyCollection<BinaryExpressionSyntax> GetShortCircuitChain(BinaryExpressionSyntax operation)
    {
        Stack<BinaryExpressionSyntax> chain = new();
        for (BinaryExpressionSyntax? current = operation; current is not null && IsShortCircuitOperation(current); current = current.Left as BinaryExpressionSyntax)
        {
            chain.Push(current);
        }

        return chain;
    }

    /// <summary>
    /// Gets the operands of a chain of one logical operator, <c>a</c>, <c>b</c> and <c>c</c> for <c>a &amp;&amp; (b &amp;&amp; c)</c>.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="operatorKind">The kind of the operation.</param>
    /// <returns>The operands without the parentheses around them, or only the condition when it is not such an operation.</returns>
    /// <remarks>
    /// Reading the chain in a loop rather than by recursion keeps a very long one from overflowing the compiler's stack.
    /// </remarks>
    internal static IEnumerable<ExpressionSyntax> GetLogicalOperands(ExpressionSyntax condition, SyntaxKind operatorKind)
    {
        Stack<ExpressionSyntax> remaining = new([condition]);
        while (remaining.Count > 0)
        {
            ExpressionSyntax operand = Unwrap(remaining.Pop());
            if (operand is BinaryExpressionSyntax operation && operation.IsKind(operatorKind))
            {
                remaining.Push(operation.Right);
                remaining.Push(operation.Left);
            }
            else
            {
                yield return operand;
            }
        }
    }

    /// <summary>
    /// Gets the <c>if</c> statements of an <c>else if</c> chain, each of which nests in the one before it.
    /// </summary>
    /// <param name="ifStatement">The first <c>if</c> statement.</param>
    /// <returns>The statements in the order their conditions are evaluated; only the last one's <c>else</c> clause, if it has one, holds something else.</returns>
    /// <remarks>
    /// Walking the chain in a loop rather than by recursion keeps a very long one from overflowing the compiler's stack.
    /// </remarks>
    internal static IReadOnlyCollection<IfStatementSyntax> GetElseIfChain(IfStatementSyntax ifStatement)
    {
        List<IfStatementSyntax> chain = [];
        for (IfStatementSyntax? current = ifStatement; current is not null; current = current.Else?.Statement as IfStatementSyntax)
        {
            chain.Add(current);
        }

        return chain;
    }

    /// <summary>
    /// Gets the body syntax node for a handler expression passed to AddObserver.
    /// Returns the body of an anonymous function, or resolves a method reference to its body.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="expression">The handler expression.</param>
    /// <returns>The body syntax node, or <see langword="null"/> if it cannot be resolved.</returns>
    /// <remarks>
    /// Matching <see cref="AnonymousFunctionExpressionSyntax"/> covers all three spellings of an inline
    /// handler at once: a simple lambda, a parenthesized lambda, and an anonymous method written with the
    /// <c>delegate</c> keyword. All three declare their body on that base type. Matching the two lambda
    /// forms individually would silently exempt <c>delegate (…) { … }</c> handlers from every rule that
    /// inspects a handler body, which is a legal spelling with exactly the same hazards.
    /// </remarks>
    internal static SyntaxNode? GetHandlerBody(SyntaxNodeAnalysisContext context, ExpressionSyntax expression)
    {
        return expression switch
        {
            AnonymousFunctionExpressionSyntax anonymousFunction => anonymousFunction.Body,
            IdentifierNameSyntax identifierName => GetMethodBodyFromSymbol(context, identifierName),
            MemberAccessExpressionSyntax memberAccess => GetMethodBodyFromSymbol(context, memberAccess),
            _ => null,
        };
    }

    /// <summary>
    /// Gets the semantic model that can answer questions about a node, which is the context's own model
    /// when the node is in the tree being analyzed and the compilation's model for the node's tree
    /// otherwise.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="node">The node to be queried.</param>
    /// <returns>The semantic model for the node's syntax tree.</returns>
    /// <remarks>
    /// <see cref="GetHandlerBody"/> resolves a method-group handler to its declaration, which may live in
    /// another file: a partial-class part, a base class, or a static helper. A semantic model answers only
    /// for nodes of its own tree — asking it about a node from another tree throws — so a rule that walks
    /// a body obtained that way must query the model for the body's tree rather than its own.
    /// <para>
    /// <c>Compilation.GetSemanticModel</c> inside a syntax-node action is the pattern RS1030 warns about,
    /// because the model it returns is not the cached one the driver holds. It is used deliberately here.
    /// The alternative, a compilation-start dictionary of models, keeps a model alive for every tree that
    /// has a cross-file handler until the compilation ends, and nothing may hold a model for a tree the
    /// driver has finished with. The call happens only for an <c>AddObserver</c> whose method-group
    /// handler is declared in another file, which is rare, and the model it builds is discarded with the
    /// walk.
    /// </para>
    /// </remarks>
    internal static SemanticModel GetSemanticModelFor(SyntaxNodeAnalysisContext context, SyntaxNode node)
    {
        return ReferenceEquals(node.SyntaxTree, context.Node.SyntaxTree)
            ? context.SemanticModel
            : context.Compilation.GetSemanticModel(node.SyntaxTree);
    }

    /// <summary>
    /// Gets the identifier at the root of a member access chain, looking through the wrappers a receiver may
    /// carry: <c>driver</c> for <c>driver.StartAsync</c>, <c>driver!.StartAsync</c>, <c>(driver).StartAsync</c>,
    /// <c>((IBiDiDriverLifecycleManager)driver).StartAsync</c>, <c>driver?.StartAsync</c> and
    /// <c>driver?.Session.StatusAsync</c>.
    /// </summary>
    /// <param name="expression">
    /// The member access to resolve, typically an invocation's <see cref="InvocationExpressionSyntax.Expression"/>.
    /// </param>
    /// <param name="memberDepth">
    /// When this method returns, the number of member accesses between the root identifier and the end of the chain:
    /// 1 for <c>driver.StartAsync</c>, 2 for <c>driver.Session.StatusAsync</c>.
    /// </param>
    /// <returns>
    /// The root identifier, or <see langword="null"/> when the expression is not a member access, or its chain does not
    /// root in a simple identifier.
    /// </returns>
    /// <remarks>
    /// Every wrapper names the same object as the bare identifier, so a rule that tracks a variable's state must
    /// read <c>driver!.StartAsync()</c> as it reads <c>driver.StartAsync()</c>. A call made through a null-conditional
    /// access happens only when the receiver is not null, which is also the only case in which a later call on it
    /// can succeed, so it is read as happening. A member binding (<c>.StartAsync</c> in <c>driver?.StartAsync</c>)
    /// takes its receiver from the nearest enclosing conditional access whose non-null branch contains it. The driver's
    /// <c>GetModule&lt;T&gt;</c>, which is how a custom module is reached, counts as one member access, as reading a
    /// module property does: <c>driver.GetModule&lt;CustomModule&gt;("custom").SendAsync</c> is two from
    /// <c>driver</c>.
    /// </remarks>
    internal static IdentifierNameSyntax? GetMemberChainRoot(ExpressionSyntax expression, out int memberDepth)
    {
        memberDepth = 0;
        ExpressionSyntax current = expression;
        while (true)
        {
            switch (current)
            {
                case MemberAccessExpressionSyntax memberAccess:
                    memberDepth++;
                    current = memberAccess.Expression;
                    break;
                case MemberBindingExpressionSyntax memberBinding:
                    memberDepth++;
                    current = memberBinding.Ancestors()
                        .OfType<ConditionalAccessExpressionSyntax>()
                        .First(conditionalAccess => conditionalAccess.WhenNotNull.Span.Contains(memberBinding.Span))
                        .Expression;
                    break;
                case ParenthesizedExpressionSyntax parenthesized:
                    current = parenthesized.Expression;
                    break;
                case CastExpressionSyntax cast:
                    current = cast.Expression;
                    break;
                case PostfixUnaryExpressionSyntax postfix:
                    current = postfix.Operand;
                    break;
                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: GenericNameSyntax { Identifier.ValueText: "GetModule" } } or MemberBindingExpressionSyntax { Name: GenericNameSyntax { Identifier.ValueText: "GetModule" } } } getModule:
                    current = getModule.Expression;
                    break;
                case IdentifierNameSyntax identifier when memberDepth > 0:
                    return identifier;
                default:
                    return null;
            }
        }
    }

    /// <summary>
    /// Gets the name an invocation calls, however its receiver is written: <c>Method</c> in <c>receiver.Method()</c>,
    /// <c>receiver?.Method()</c>, and <c>Method()</c> on the implicit <c>this</c>.
    /// </summary>
    /// <param name="invocation">The invocation.</param>
    /// <returns>The invoked name, or <see langword="null"/> when the invocation calls something else, such as a delegate returned by a call.</returns>
    internal static SimpleNameSyntax? GetInvokedName(InvocationExpressionSyntax invocation)
    {
        // holder.Callback!() calls the delegate that holder.Callback holds.
        return Unwrap(invocation.Expression) switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name,
            MemberBindingExpressionSyntax memberBinding => memberBinding.Name,
            SimpleNameSyntax name => name,
            _ => null,
        };
    }

    /// <summary>
    /// Gets the text of the name an invocation calls.
    /// </summary>
    /// <param name="invocation">The invocation.</param>
    /// <returns>The text of the name <see cref="GetInvokedName"/> gets, or an empty string when there is none.</returns>
    internal static string GetInvokedMethodName(InvocationExpressionSyntax invocation)
    {
        return GetInvokedName(invocation)?.Identifier.ValueText ?? string.Empty;
    }

    /// <summary>
    /// Gets the member binding a conditional access applies directly to its receiver: <c>.StartAsync</c> in
    /// <c>driver?.StartAsync(url)</c> and in <c>driver?.StartAsync(url).ConfigureAwait(false)</c>.
    /// </summary>
    /// <param name="conditionalAccess">The conditional access.</param>
    /// <returns>
    /// The member binding on the conditional access's receiver, or <see langword="null"/> when the receiver is
    /// indexed instead (<c>items?[0]</c>).
    /// </returns>
    /// <remarks>
    /// The non-null branch always begins with the binding on the receiver, so the branch's first token, the
    /// <c>.</c> of a member binding or the <c>[</c> of an element binding, identifies it. A later binding in the
    /// branch belongs to a conditional access nested inside it.
    /// </remarks>
    internal static MemberBindingExpressionSyntax? GetReceiverMemberBinding(ConditionalAccessExpressionSyntax conditionalAccess)
    {
        return conditionalAccess.WhenNotNull.GetFirstToken().Parent as MemberBindingExpressionSyntax;
    }

    /// <summary>
    /// Gets the expression inside the parentheses, casts and null-forgiving operators it is written under:
    /// <c>e =&gt; { }</c> for <c>(Action&lt;EntryAddedEventArgs&gt;)(e =&gt; { })</c>, <c>driver</c> for <c>(driver!)</c>.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The innermost expression, or <paramref name="expression"/> itself when it is not wrapped.</returns>
    internal static ExpressionSyntax Unwrap(ExpressionSyntax expression)
    {
        while (true)
        {
            switch (expression)
            {
                case ParenthesizedExpressionSyntax parenthesized:
                    expression = parenthesized.Expression;
                    break;
                case CastExpressionSyntax cast:
                    expression = cast.Expression;
                    break;
                case PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression):
                    expression = postfix.Operand;
                    break;
                default:
                    return expression;
            }
        }
    }

    /// <summary>
    /// Gets an expression's source text on one line, as a diagnostic message prints it.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The text, with each run of white space collapsed to a space.</returns>
    internal static string ToSingleLine(ExpressionSyntax expression)
    {
        return Regex.Replace(expression.ToString(), @"\s+", " ");
    }

    /// <summary>
    /// Gets the expression a trailing <c>ConfigureAwait</c> is called on: <c>driver</c> for
    /// <c>driver.ConfigureAwait(false)</c>.
    /// </summary>
    /// <param name="expression">The expression, such as the resource of an <c>await using</c>.</param>
    /// <returns>The configured expression, or <paramref name="expression"/> itself when nothing configures it.</returns>
    internal static ExpressionSyntax UnwrapConfigureAwait(ExpressionSyntax expression)
    {
        return Unwrap(expression) is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax configured } && configured.Name.Identifier.ValueText == "ConfigureAwait"
            ? configured.Expression
            : expression;
    }

    /// <summary>
    /// Gets the handler an expression passes as a delegate, inside the wrappers <see cref="Unwrap"/> removes and any
    /// delegate construction: <c>e =&gt; { }</c> for <c>new Action&lt;EntryAddedEventArgs&gt;(e =&gt; { })</c>.
    /// </summary>
    /// <param name="expression">An expression whose type is a delegate.</param>
    /// <returns>The innermost expression.</returns>
    internal static ExpressionSyntax UnwrapHandler(ExpressionSyntax expression)
    {
        ExpressionSyntax handler = Unwrap(expression);
        while (handler is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: { Count: 1 } arguments })
        {
            handler = Unwrap(arguments[0].Expression);
        }

        return handler;
    }

    /// <summary>
    /// Gets the expression inside the parentheses and null-forgiving operators it is written under, which leave its type
    /// as it is; a cast, which does not, is kept.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The innermost expression, or <paramref name="expression"/> itself when it is not wrapped.</returns>
    internal static ExpressionSyntax UnwrapKeepingType(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax)
        {
            expression = expression is ParenthesizedExpressionSyntax parenthesized
                ? parenthesized.Expression
                : ((PostfixUnaryExpressionSyntax)expression).Operand;
        }

        return expression;
    }

    /// <summary>
    /// Peels the wrappers a mention of a variable may carry before it reaches the construct that decides
    /// what happens to it: parentheses, a cast, a conditional expression, and the null-forgiving operator.
    /// </summary>
    /// <param name="expression">The mention of the variable.</param>
    /// <returns>The outermost wrapper, or <paramref name="expression"/> itself when it is not wrapped.</returns>
    /// <remarks>
    /// <c>Helper((driver))</c>, <c>Helper(driver!)</c>, <c>Helper((IBiDiDriverLifecycleManager)driver)</c> and
    /// <c>Helper(flag ? driver : other)</c> all hand the driver to the helper exactly as <c>Helper(driver)</c>
    /// does. A classification that looked only at the identifier's immediate parent would read each of them
    /// as a mere use. Any postfix operator qualifies: the null-forgiving operator is the only one a driver
    /// or an observer can carry, since neither has an increment or decrement.
    /// </remarks>
    internal static SyntaxNode PeelExpressionWrappers(SyntaxNode expression)
    {
        SyntaxNode current = expression;
        while (current.Parent is ParenthesizedExpressionSyntax
            or CastExpressionSyntax
            or ConditionalExpressionSyntax
            or PostfixUnaryExpressionSyntax)
        {
            current = current.Parent;
        }

        return current;
    }

    /// <summary>
    /// Determines whether a type is or names a type parameter (<c>T</c>, <c>T[]</c>, <c>Envelope&lt;T&gt;</c>), so that
    /// what it stands for is not known here.
    /// </summary>
    /// <param name="type">The type to inspect.</param>
    /// <returns><see langword="true"/> if the type depends on a type parameter; otherwise <see langword="false"/>.</returns>
    internal static bool ContainsTypeParameter(ITypeSymbol type)
    {
        return type is ITypeParameterSymbol
            || (type is IArrayTypeSymbol array && ContainsTypeParameter(array.ElementType))
            || (type is INamedTypeSymbol named && (named.TypeArguments.Any(ContainsTypeParameter) || (named.ContainingType is not null && ContainsTypeParameter(named.ContainingType))));
    }

    /// <summary>
    /// Determines whether a type is a library module: it derives from the abstract <c>Module</c> base
    /// class, whatever it is named — a custom <c>class GoogleCdp : Module</c> is registered and used
    /// exactly as one named <c>GoogleCdpModule</c> would be — or it is a <c>"*Module"</c> type
    /// declared within the <c>WebDriverBiDi</c> namespace. Unrelated user types that merely end in
    /// <c>"Module"</c> neither derive from <c>Module</c> nor live in the library's namespace, and are
    /// not matched.
    /// </summary>
    /// <param name="type">The type to inspect.</param>
    /// <returns><see langword="true"/> if the type is a library module; otherwise <see langword="false"/>.</returns>
    internal static bool IsLibraryModuleType(ITypeSymbol? type)
    {
        return type is INamedTypeSymbol named
            && (IsModuleSubclass(named) || (named.Name.EndsWith("Module", System.StringComparison.Ordinal) && IsInWebDriverBiDiNamespace(named)));
    }

    /// <summary>
    /// Determines whether a type belongs to the WebDriverBiDi library (declared within the
    /// <c>WebDriverBiDi</c> namespace). Used both to recognize library modules and to avoid matching a
    /// user's own type that happens to share a member name or shape with a library type.
    /// </summary>
    /// <param name="type">The type to inspect.</param>
    /// <returns><see langword="true"/> if the type is declared in the WebDriverBiDi namespace; otherwise <see langword="false"/>.</returns>
    internal static bool IsInWebDriverBiDiNamespace(INamedTypeSymbol type)
    {
        // The library's root namespace exactly, or one of its sub-namespaces. A bare prefix match
        // would also claim a user's own namespace that merely begins with the same characters
        // (WebDriverBiDiExtensions, for example), branding the user's types with this library's
        // diagnostics; asking whether the outermost enclosing namespace *is* WebDriverBiDi draws
        // that distinction exactly, and does so without formatting the fully qualified name.
        // Composing the name (ContainingNamespace.ToString()) allocates a string on every call, and
        // this runs once per base type and per implemented interface of every symbol the analyzers
        // inspect, so the walk is the cheaper of the two identical tests.
        //
        // A named type always has a containing namespace (the global namespace at worst), and only
        // the global namespace has no container, so the loop always terminates.
        INamespaceSymbol containingNamespace = type.ContainingNamespace!;
        if (containingNamespace.IsGlobalNamespace)
        {
            return false;
        }

        while (!containingNamespace.ContainingNamespace.IsGlobalNamespace)
        {
            containingNamespace = containingNamespace.ContainingNamespace;
        }

        return containingNamespace.Name == "WebDriverBiDi" && IsLibraryAssembly(type.ContainingAssembly);
    }

    /// <summary>
    /// Determines whether an assembly is the library's: one of its shipped assemblies, or one that declares the
    /// library's driver itself, as a compilation standing in for the library does.
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns><see langword="true"/> if the assembly is the library's; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// A consumer's own types in a namespace under <c>WebDriverBiDi</c> are not the library's. A name that does not
    /// resolve is in the namespace it is written with, but in no assembly.
    /// </remarks>
    private static bool IsLibraryAssembly(IAssemblySymbol? assembly)
    {
        return assembly is not null
            && (LibraryAssemblyNames.Contains(assembly.Name) || assembly.GetTypeByMetadataName("WebDriverBiDi.BiDiDriver") is not null);
    }

    /// <summary>
    /// Determines whether a type is the library's type of the given simple name, rather than an
    /// unrelated type that merely shares the name.
    /// </summary>
    /// <param name="type">The type to inspect.</param>
    /// <param name="name">The simple name of the library type.</param>
    /// <returns><see langword="true"/> if the type is the library's; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// Matching on the simple name alone claims types this library has nothing to do with: a user class
    /// deriving from <c>Autofac.Module</c>, for example, would be treated as a WebDriver BiDi module and
    /// reported by BIDI010 at Error severity. Requiring the WebDriverBiDi namespace as well is the same
    /// guard <see cref="IsInWebDriverBiDiNamespace"/> already applies to <c>BiDiDriver</c> and
    /// its driver interfaces.
    /// </remarks>
    internal static bool IsLibraryTypeNamed(ITypeSymbol? type, string name)
    {
        return type is INamedTypeSymbol named
            && named.Name == name
            && IsInWebDriverBiDiNamespace(named);
    }

    /// <summary>
    /// Determines whether a method is declared by the library, or overrides a method the library declares.
    /// </summary>
    /// <param name="method">The method to inspect.</param>
    /// <returns><see langword="true"/> if the method or a method it overrides is the library's; otherwise <see langword="false"/>.</returns>
    internal static bool IsDeclaredOrOverriddenFromLibrary(IMethodSymbol method)
    {
        // A generic method knows what it overrides only as it was declared, without its type arguments.
        for (IMethodSymbol? current = method.OriginalDefinition; current is not null; current = current.OverriddenMethod)
        {
            if (IsInWebDriverBiDiNamespace(current.ContainingType))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether a method is one of the library's operations: one it declares, an override of one, or an
    /// implementation of a member of one of its interfaces. A method a consumer's type merely declares under the same
    /// name (<c>StopAsync(int attempts)</c> on a derived driver) is not.
    /// </summary>
    /// <param name="method">The method to inspect.</param>
    /// <returns><see langword="true"/> if the method is the library's operation; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// Disposal, which the library's types take from <see cref="IDisposable"/> and <c>IAsyncDisposable</c>, counts too.
    /// </remarks>
    internal static bool IsLibraryOperation(IMethodSymbol method)
    {
        return IsDeclaredOrOverriddenFromLibrary(method)
            || IsLibraryOrDisposalInterface(method.ContainingType)
            || method.ContainingType.AllInterfaces
                .Where(IsLibraryOrDisposalInterface)
                .SelectMany(implemented => implemented.GetMembers(method.Name))
                .Any(member => SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(member), method.OriginalDefinition));
    }

    private static readonly string[] DisposalInterfaceNames = ["IDisposable", "IAsyncDisposable"];

    private static bool IsLibraryOrDisposalInterface(INamedTypeSymbol type)
    {
        return IsInWebDriverBiDiNamespace(type) || (DisposalInterfaceNames.Contains(type.Name) && type.ContainingNamespace.Name == "System");
    }

    /// <summary>
    /// Determines whether a method is one the library's <c>ObservableEvent&lt;T&gt;</c> declares, such as its
    /// <c>AddObserver</c> and <c>AddDataCollector</c>, rather than a consumer's extension method of the same name.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> if <c>ObservableEvent&lt;T&gt;</c> declares the method; otherwise <see langword="false"/>.</returns>
    internal static bool IsObservableEventMethod(IMethodSymbol method)
    {
        return IsLibraryTypeNamed(method.ContainingType, "ObservableEvent");
    }

    /// <summary>
    /// Determines whether an invocation could be a call to one of the named methods, judged from
    /// syntax alone. Used as a pre-filter ahead of the semantic model, whose <c>GetSymbolInfo</c> is
    /// far more expensive than a name comparison and would otherwise be run for every invocation in
    /// every compiled file.
    /// </summary>
    /// <param name="invocation">The invocation to inspect.</param>
    /// <param name="methodNames">The method names of interest.</param>
    /// <returns><see langword="false"/> only when the invocation definitely names none of the methods; otherwise <see langword="true"/>.</returns>
    /// <remarks>
    /// This is a conservative filter, never an answer: it returns <see langword="true"/> whenever the
    /// invoked name is not syntactically evident (a delegate produced by another expression, say), so
    /// the caller still resolves the symbol and applies its own authoritative name test. Names are
    /// compared by <c>ValueText</c> rather than <c>Text</c> so that a verbatim identifier
    /// (<c>@ExecuteCommandAsync</c>) is not filtered out here and silently robbed of its diagnostic.
    /// </remarks>
    internal static bool CouldInvokeAnyOf(InvocationExpressionSyntax invocation, string[] methodNames)
    {
        SimpleNameSyntax? invokedName = invocation.Expression switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name,
            MemberBindingExpressionSyntax memberBinding => memberBinding.Name,
            SimpleNameSyntax simpleName => simpleName,
            _ => null,
        };

        return invokedName is null || methodNames.Contains(invokedName.Identifier.ValueText);
    }

    /// <summary>
    /// Determines whether an invocation could name a method whose name ends with <c>Async</c>.
    /// </summary>
    /// <param name="invocation">The invocation.</param>
    /// <param name="suffix">The suffix the written name must end with.</param>
    /// <returns><see langword="true"/> unless the written name rules it out.</returns>
    /// <remarks>
    /// The syntactic counterpart of <see cref="CouldInvokeAnyOf"/> for a rule whose subject is a family
    /// of methods rather than a list of names. A shape whose name cannot be read syntactically -- an
    /// invocation of a delegate a call returns, say -- is left to the bind, as there.
    /// </remarks>
    internal static bool CouldInvokeNameEndingWith(InvocationExpressionSyntax invocation, string suffix)
    {
        SimpleNameSyntax? invokedName = invocation.Expression switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name,
            MemberBindingExpressionSyntax memberBinding => memberBinding.Name,
            SimpleNameSyntax simpleName => simpleName,
            _ => null,
        };

        return invokedName is null || invokedName.Identifier.ValueText.EndsWith(suffix, StringComparison.Ordinal);
    }

    /// <summary>
    /// The syntax kinds that carry an executable body the intra-procedural analyzers examine: a method
    /// declaration, a constructor declaration, and a compilation unit (whose global statements form the
    /// body of a top-level program). Registering an analyzer for all three lets it fire in constructors
    /// and top-level programs, not only in methods.
    /// </summary>
    internal static readonly SyntaxKind[] ExecutableBodyKinds =
    [
        SyntaxKind.MethodDeclaration,
        SyntaxKind.ConstructorDeclaration,
        SyntaxKind.CompilationUnit,
    ];

    /// <summary>
    /// Gets the block containing a member's executable statements: a method's or constructor's body.
    /// Returns <see langword="null"/> for a compilation unit (its statements are global statements) or
    /// a body-less member.
    /// </summary>
    /// <param name="node">The declaration node.</param>
    /// <returns>The body block, or <see langword="null"/>.</returns>
    internal static BlockSyntax? GetBodyBlock(SyntaxNode node)
    {
        return node switch
        {
            MethodDeclarationSyntax method => method.Body,
            ConstructorDeclarationSyntax constructor => constructor.Body,
            _ => null,
        };
    }

    /// <summary>
    /// Gets the top-level executable statements of a method or constructor body, or the global
    /// statements of a top-level program, in source order.
    /// </summary>
    /// <param name="node">The declaration or compilation-unit node.</param>
    /// <returns>The top-level statements.</returns>
    internal static IReadOnlyList<StatementSyntax> GetTopLevelStatements(SyntaxNode node)
    {
        if (GetBodyBlock(node) is { } body)
        {
            return body.Statements;
        }

        if (node is CompilationUnitSyntax compilationUnit)
        {
            return compilationUnit.Members.OfType<GlobalStatementSyntax>().Select(globalStatement => globalStatement.Statement).ToArray();
        }

        return [];
    }

    /// <summary>
    /// Gets the statements a node holds directly, in source order.
    /// </summary>
    /// <param name="container">The node.</param>
    /// <returns>The statements of a block, a <c>switch</c> section or a top-level program; none for any other node.</returns>
    internal static IReadOnlyList<StatementSyntax> GetStatements(SyntaxNode container)
    {
        return container switch
        {
            BlockSyntax block => block.Statements,
            SwitchSectionSyntax section => section.Statements,
            CompilationUnitSyntax => GetTopLevelStatements(container),
            _ => [],
        };
    }

    /// <summary>
    /// Determines whether code written after a node can run after it in the same pass through the function.
    /// </summary>
    /// <param name="earlier">The node written first.</param>
    /// <param name="later">The node written second, outside the first.</param>
    /// <returns><see langword="false"/> when the two are on paths that exclude each other; otherwise <see langword="true"/>.</returns>
    internal static bool MayRunAfter(SyntaxNode earlier, SyntaxNode later)
    {
        SyntaxNode child = earlier.AncestorsAndSelf().First(ancestor => ancestor.Parent!.Span.Contains(later.Span));

        // However a try block is left, its finally block runs.
        if (child.Parent is TryStatementSyntax { Finally: { } finallyClause } && finallyClause.Span.Contains(later.Span))
        {
            return true;
        }

        if (AlwaysLeaves(earlier, child, later))
        {
            return false;
        }

        // The arms of a branching construct exclude each other; its condition runs before either.
        return child.Parent switch
        {
            IfStatementSyntax ifStatement => child == ifStatement.Condition,
            ConditionalExpressionSyntax conditional => child == conditional.Condition,
            SwitchStatementSyntax => child is not SwitchSectionSyntax,
            SwitchExpressionSyntax => child is not SwitchExpressionArmSyntax,

            // Only one catch runs.
            TryStatementSyntax => child is not CatchClauseSyntax,
            _ => true,
        };
    }

    // Whether a return or a throw that holds the node, or follows it in its block or switch section, always takes
    // execution out of an enclosing node. So does a break that follows it and leaves a loop or a switch statement
    // holding the target. A continue does not: the next iteration can reach the target.
    private static bool AlwaysLeaves(SyntaxNode node, SyntaxNode container, SyntaxNode target)
    {
        return node.AncestorsAndSelf().TakeWhile(ancestor => ancestor != container).Any(ancestor => ancestor is ReturnStatementSyntax or ThrowStatementSyntax
            || GetStatements(ancestor.Parent!).Any(statement => statement.SpanStart > node.SpanStart
                && (statement is ReturnStatementSyntax or ThrowStatementSyntax || (statement is BreakStatementSyntax && BreaksOutOf(statement, target)))));
    }

    private static bool BreaksOutOf(StatementSyntax breakStatement, SyntaxNode target)
    {
        return breakStatement.Ancestors()
            .Where(ancestor => IsLoop(ancestor) || ancestor is SwitchStatementSyntax)
            .Take(1)
            .Any(left => left.Span.Contains(target.Span));
    }

    /// <summary>
    /// Gets every executable statement (including nested statements) of a method or constructor body,
    /// or of a top-level program's global statements, in source order.
    /// </summary>
    /// <param name="node">The declaration or compilation-unit node.</param>
    /// <returns>The statements.</returns>
    internal static IEnumerable<StatementSyntax> GetAllStatements(SyntaxNode node)
    {
        if (GetBodyBlock(node) is { } body)
        {
            return body.DescendantNodes().OfType<StatementSyntax>();
        }

        if (node is CompilationUnitSyntax compilationUnit)
        {
            return compilationUnit.Members
                .OfType<GlobalStatementSyntax>()
                .SelectMany(globalStatement => globalStatement.Statement.DescendantNodesAndSelf().OfType<StatementSyntax>());
        }

        return [];
    }

    /// <summary>
    /// Determines whether descending into the children of the given node stays within the code that
    /// executes at the node's textual position; returns <see langword="false"/> for nodes that begin
    /// a nested function (lambdas, anonymous methods, and local functions), whose bodies run only
    /// when the delegate is invoked, and for the body of a LINQ query, which the compiler turns into
    /// lambdas. The first source of a query is outside its body, and runs where it is written.
    /// </summary>
    /// <param name="node">The node being considered for descent.</param>
    /// <returns><see langword="true"/> to descend into the node's children; otherwise, <see langword="false"/>.</returns>
    internal static bool DoesNotBeginNestedFunction(SyntaxNode node)
    {
        return node is not (
            SimpleLambdaExpressionSyntax or
            ParenthesizedLambdaExpressionSyntax or
            AnonymousMethodExpressionSyntax or
            LocalFunctionStatementSyntax or
            QueryBodySyntax);
    }

    /// <summary>
    /// Gets every descendant node of a method or constructor body, or of a top-level program's global
    /// statements, in source order. Used by analyzers that search the whole body for specific node
    /// kinds (invocations, declarations, and so on) rather than iterating statements.
    /// </summary>
    /// <param name="node">The declaration or compilation-unit node.</param>
    /// <returns>The descendant nodes.</returns>
    internal static IEnumerable<SyntaxNode> GetBodyDescendantNodes(SyntaxNode node)
    {
        if (GetBodyBlock(node) is { } body)
        {
            return body.DescendantNodes();
        }

        // Expression-bodied members: the single arrow expression is the executable body.
        ArrowExpressionClauseSyntax? expressionBody = node switch
        {
            MethodDeclarationSyntax method => method.ExpressionBody,
            ConstructorDeclarationSyntax constructor => constructor.ExpressionBody,
            _ => null,
        };

        if (expressionBody is not null)
        {
            return expressionBody.Expression.DescendantNodesAndSelf();
        }

        if (node is CompilationUnitSyntax compilationUnit)
        {
            return compilationUnit.Members
                .OfType<GlobalStatementSyntax>()
                .SelectMany(globalStatement => globalStatement.Statement.DescendantNodesAndSelf());
        }

        return [];
    }

    /// <summary>
    /// Resolves a local that holds one of a driver's modules back to that driver's variable name, so
    /// that a command called through the alias is judged against the driver it belongs to.
    /// </summary>
    /// <param name="receiver">The identifier the command was invoked on.</param>
    /// <param name="body">The member body being analyzed.</param>
    /// <param name="semanticModel">The semantic model for the body.</param>
    /// <returns>The driver variable's name, or <see langword="null"/> when the identifier is not an alias of a module of a local driver.</returns>
    /// <remarks>
    /// Only an alias whose value is fixed is resolved: a local declared as
    /// <c>BrowsingContextModule context = driver.BrowsingContext;</c> and never assigned again. An
    /// alias that is rebound may hold a different driver's module by the time it is used, and the
    /// rules that call this report at Error severity, so an alias that is ever assigned is left
    /// unresolved rather than guessed at, as is one whose driver variable is ever assigned, since the
    /// alias keeps the module of the driver it was read from. The driver name this returns is looked up in the caller's
    /// own per-position state, so the alias decides <em>which</em> driver a call belongs to while that
    /// driver's lifecycle state is still judged where the call appears.
    /// </remarks>
    internal static string? GetDriverOfModuleAlias(IdentifierNameSyntax receiver, SyntaxNode body, SemanticModel semanticModel)
    {
        // Only a local declared with an initializer can be an alias. A field, a parameter, or a
        // foreach variable is declared by syntax this cannot read a module expression out of.
        if (semanticModel.GetSymbolInfo(receiver).Symbol is not ILocalSymbol local
            || local.DeclaringSyntaxReferences[0].GetSyntax() is not VariableDeclaratorSyntax { Initializer: not null } declarator)
        {
            return null;
        }

        // The initializer has to read a member of a local driver: `driver.BrowsingContext`, or
        // `driver!.BrowsingContext` through a wrapped receiver, or `driver.GetModule<CustomModule>("custom")`. A field's driver may share a tracked local's name.
        if (GetMemberChainRoot(declarator.Initializer.Value, out int memberDepth) is not IdentifierNameSyntax driverIdentifier
            || memberDepth != 1
            || semanticModel.GetSymbolInfo(driverIdentifier).Symbol is not ILocalSymbol driver
            || !IsCommandExecutorType(driver.Type))
        {
            return null;
        }

        // Rebinding either the alias or the driver variable separates the two.
        bool isRebound = GetBodyDescendantNodes(body)
            .Any(node => MayRebind(node, local, semanticModel) || MayRebind(node, driver, semanticModel));

        return isRebound ? null : driver.Name;
    }

    /// <summary>
    /// Determines whether an identifier names the given local, rather than another variable of the same name.
    /// </summary>
    /// <param name="identifier">The identifier.</param>
    /// <param name="local">The local.</param>
    /// <param name="semanticModel">The semantic model for the identifier.</param>
    /// <returns><see langword="true"/> if the identifier names the local; otherwise <see langword="false"/>.</returns>
    internal static bool IsMentionOf(IdentifierNameSyntax identifier, ISymbol local, SemanticModel semanticModel)
    {
        // The names are compared first because binding costs far more.
        return identifier.Identifier.ValueText == local.Name
            && SymbolEqualityComparer.Default.Equals(semanticModel.GetSymbolInfo(identifier).Symbol, local);
    }

    /// <summary>
    /// Collects the local variables that the given body hands to other code, so that a rule which
    /// tracks a variable's state across a single member can stop tracking them.
    /// </summary>
    /// <param name="body">The member body being analyzed.</param>
    /// <param name="semanticModel">The semantic model for the body.</param>
    /// <param name="includeArguments">
    /// Whether passing a variable as an argument counts as handing it on. A rule that judges each call it is passed to
    /// on its own terms (the command that sends it, say) passes <see langword="false"/>.
    /// </param>
    /// <returns>The locals whose state cannot be known from this member alone.</returns>
    /// <remarks>
    /// A variable passed to a method, returned, stored elsewhere, or used to initialize another
    /// variable can be operated on by code the analyzer cannot see, so its state after that point is
    /// unknown. Rules that walk a member textually collect these variables up front rather than at the
    /// point of escape, because the other code may run before or after the tracked call textually.
    /// Being on the left of an assignment is not an escape: that rebinds the name rather than handing
    /// the object out, and a rule that tracks assignments handles it directly.
    /// </remarks>
    internal static HashSet<ISymbol?> FindVariablesHandedToOtherCode(SyntaxNode body, SemanticModel semanticModel, bool includeArguments = true)
    {
        HashSet<ISymbol?> escapedVariables = new(SymbolEqualityComparer.Default);
        foreach (IdentifierNameSyntax identifier in GetBodyDescendantNodes(body).OfType<IdentifierNameSyntax>())
        {
            if (IsHandedToOtherCode(identifier, includeArguments))
            {
                escapedVariables.UnionWith(GetNamedLocals([identifier], semanticModel));
            }
        }

        return escapedVariables;
    }

    /// <summary>
    /// Gets the locals that identifiers name. A set of variables holds these rather than names, so that a variable in
    /// one scope says nothing about a variable of the same name in another.
    /// </summary>
    /// <param name="identifiers">The identifiers.</param>
    /// <param name="semanticModel">The semantic model for the identifiers.</param>
    /// <returns>The locals among what the identifiers name.</returns>
    internal static IEnumerable<ILocalSymbol> GetNamedLocals(IEnumerable<IdentifierNameSyntax> identifiers, SemanticModel semanticModel)
    {
        return identifiers.Select(identifier => semanticModel.GetSymbolInfo(identifier).Symbol).OfType<ILocalSymbol>();
    }

    /// <summary>
    /// Collects the local observer variables that the given body hands to other code or gives another name:
    /// every variable mentioned where <see cref="IsHandedOffOrAliased"/> finds it, and an observer that receives a
    /// method the library does not declare on it (a consumer's extension method), or whose capture method is taken
    /// as a method group.
    /// </summary>
    /// <param name="body">The member body being analyzed.</param>
    /// <param name="semanticModel">The semantic model for the body.</param>
    /// <returns>The locals whose capture session cannot be known from this member alone.</returns>
    /// <remarks>
    /// The method is judged by name, so that it needs no bind: one named as none of the observer's own members is one the
    /// library does not declare on it.
    /// </remarks>
    internal static HashSet<ISymbol?> FindObserversHandedToOtherCode(SyntaxNode body, SemanticModel semanticModel)
    {
        HashSet<ISymbol?> escapedVariables = new(SymbolEqualityComparer.Default);
        foreach (IdentifierNameSyntax identifier in GetBodyDescendantNodes(body).OfType<IdentifierNameSyntax>())
        {
            SyntaxNode mention = PeelExpressionWrappers(identifier);
            if (IsObserverHandedOn(mention))
            {
                escapedVariables.UnionWith(GetNamedLocals([identifier], semanticModel));
                escapedVariables.UnionWith(GetLocalsGivenValueOf(mention, semanticModel));
            }
        }

        return escapedVariables;
    }

    private static bool IsObserverHandedOn(SyntaxNode mention)
    {
        return mention.Parent switch
        {
            MemberAccessExpressionSyntax or ConditionalAccessExpressionSyntax when IsChosenByCondition(mention) => true,

            // observer.BeginCapture(), or Prepare(observer.StartCapturingTasks).
            MemberAccessExpressionSyntax memberAccess when memberAccess.Expression == mention => memberAccess.Parent is InvocationExpressionSyntax
                ? !ObserverMemberNames.Contains(memberAccess.Name.Identifier.ValueText)
                : CaptureMethodNames.Contains(memberAccess.Name.Identifier.ValueText),

            // observer?.BeginCapture()
            ConditionalAccessExpressionSyntax conditionalAccess => GetReceiverMemberBinding(conditionalAccess) is { Parent: InvocationExpressionSyntax } binding
                && !ObserverMemberNames.Contains(binding.Name.Identifier.ValueText),

            _ => IsHandedOffOrAliased(mention),
        };
    }

    /// <summary>
    /// Determines whether a mention of a local variable stands where the enclosing member can no longer follow the
    /// object it names: anywhere but as a receiver, an assignment target, an operand of a comparison or a type test,
    /// the input of a pattern that declares no variable, or the resource of a <c>using</c> statement.
    /// </summary>
    /// <param name="mention">The mention of the variable, with the wrappers <see cref="PeelExpressionWrappers"/> peels.</param>
    /// <returns><see langword="true"/> if the object may be operated on under another name or by other code; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// A rule that tracks a local's state by its name is wrong about an object that is also reached any other way:
    /// returned, stored, passed on, captured by a lambda that returns it, or given a second name by <c>as</c>,
    /// <c>??</c>, a pattern or an anonymous object. Listing those ways always leaves one out, so the places where
    /// the object stays in sight are listed instead. A receiver is one of them; a caller that judges what is done
    /// through the receiver does so before asking.
    /// </remarks>
    internal static bool IsHandedOffOrAliased(SyntaxNode mention)
    {
        return mention.Parent switch
        {
            // A receiver (driver.Session, driver?.Session), or the name of a member of something else (other.driver).
            MemberAccessExpressionSyntax or MemberBindingExpressionSyntax or ConditionalAccessExpressionSyntax => false,

            // The name of a named argument, of a property in a pattern, or of an anonymous object's member.
            BaseExpressionColonSyntax or NameEqualsSyntax => false,

            // Rebound, which a rule that tracks assignments handles: driver = new BiDiDriver();
            AssignmentExpressionSyntax assignment => assignment.Right == mention,

            // driver == null, driver != other, driver is IBiDiModuleHost
            BinaryExpressionSyntax comparison => !comparison.IsKind(SyntaxKind.EqualsExpression) && !comparison.IsKind(SyntaxKind.NotEqualsExpression) && !comparison.IsKind(SyntaxKind.IsExpression),

            // driver is null, but not driver is IBiDiDriverLifecycleManager manager
            IsPatternExpressionSyntax patternMatch => patternMatch.Pattern.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>().Any(),

            // await using (driver) { ... }
            UsingStatementSyntax => false,

            _ => true,
        };
    }

    /// <summary>
    /// Determines whether a mention is one arm of a conditional expression, so that what is done to the whole may or
    /// may not be done to the variable: <c>(useFirst ? driver : other).StartAsync(url)</c>.
    /// </summary>
    /// <param name="mention">The mention of the variable, with the wrappers <see cref="PeelExpressionWrappers"/> peels.</param>
    /// <returns><see langword="true"/> if a condition decides whether the variable is meant; otherwise <see langword="false"/>.</returns>
    internal static bool IsChosenByCondition(SyntaxNode mention)
    {
        return Unwrap((ExpressionSyntax)mention) is ConditionalExpressionSyntax;
    }

    /// <summary>
    /// Gets the locals a mention's value is given to where it stands: the local a declaration
    /// initializes with it, or the targets of an assignment, directly or through <c>as</c> or <c>??</c>.
    /// </summary>
    /// <param name="mention">The mention of a variable, with the wrappers <see cref="PeelExpressionWrappers"/> peels.</param>
    /// <param name="semanticModel">The semantic model for the mention.</param>
    /// <returns>The locals that become other names for the same object.</returns>
    /// <remarks>
    /// An alias is no easier to follow than the variable it aliases: what is done through either name happens to
    /// both, so a rule that stops tracking the one stops tracking the other.
    /// </remarks>
    internal static IEnumerable<ISymbol?> GetLocalsGivenValueOf(SyntaxNode mention, SemanticModel semanticModel)
    {
        SyntaxNode value = mention;
        while (value.Parent is BinaryExpressionSyntax binary && (binary.IsKind(SyntaxKind.AsExpression) || binary.IsKind(SyntaxKind.CoalesceExpression)))
        {
            value = PeelExpressionWrappers(binary);
        }

        return value.Parent switch
        {
            EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator } => [semanticModel.GetDeclaredSymbol(declarator)],
            AssignmentExpressionSyntax assignment when assignment.Right == value => GetNamedLocals(GetAssignedIdentifiers(assignment), semanticModel),
            _ => [],
        };
    }

    /// <summary>
    /// Determines whether a cancellation token can be added to a call as it is written: the method it binds to
    /// declares a token parameter, or an overload that does also accepts the arguments the call already passes.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the call.</param>
    /// <param name="invocation">The call.</param>
    /// <param name="method">The method the call binds to.</param>
    /// <returns><see langword="true"/> if the call could pass a token; otherwise <see langword="false"/>.</returns>
    /// <remarks>
    /// A user-written module may pair <c>SendAsync(int value)</c> with <c>SendAsync(string value, CancellationToken token)</c>:
    /// the second takes a token, but not for this call. The call is bound again with a token argument added, by
    /// each name an overload gives its token parameter. A call made through a conditional access cannot be bound
    /// on its own, so it is bound on a receiver of the method's type instead.
    /// </remarks>
    internal static bool CanPassCancellationToken(SemanticModel semanticModel, InvocationExpressionSyntax invocation, IMethodSymbol method)
    {
        if (method.Parameters.Any(IsCancellationTokenParameter))
        {
            return true;
        }

        ExpressionSyntax callee = invocation.Expression.DescendantNodesAndSelf().OfType<MemberBindingExpressionSyntax>().Any()
            ? SyntaxFactory.MemberAccessExpression(
                SyntaxKind.SimpleMemberAccessExpression,
                SyntaxFactory.ParseExpression($"(({method.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)})null!)"),
                SyntaxFactory.IdentifierName(method.Name))
            : invocation.Expression;

        return method.ContainingType.GetMembers(method.Name)
            .OfType<IMethodSymbol>()
            .SelectMany(overload => overload.Parameters.Where(IsCancellationTokenParameter))
            .Select(parameter => parameter.Name)
            .Distinct()
            .Any(tokenParameterName =>
            {
                ArgumentSyntax tokenArgument = SyntaxFactory.Argument(SyntaxFactory.LiteralExpression(SyntaxKind.DefaultLiteralExpression))
                    .WithNameColon(SyntaxFactory.NameColon(tokenParameterName));
                InvocationExpressionSyntax withToken = SyntaxFactory.InvocationExpression(callee, invocation.ArgumentList.AddArguments(tokenArgument));
                return semanticModel.GetSpeculativeSymbolInfo(invocation.SpanStart, withToken, SpeculativeBindingOption.BindAsExpression).Symbol is IMethodSymbol;
            });
    }

    private static bool IsCancellationTokenParameter(IParameterSymbol parameter)
    {
        return parameter.Type.Name == "CancellationToken";
    }

    /// <summary>
    /// Gets the identifier an invocation is made directly on, through whatever wrappers the receiver carries:
    /// <c>observer</c> for <c>observer.Dispose()</c>, <c>observer!.Dispose()</c>, <c>(observer).Dispose()</c> and
    /// <c>observer?.Dispose()</c>.
    /// </summary>
    /// <param name="invocation">The invocation.</param>
    /// <returns>The receiver, or <see langword="null"/> when the invocation is not made directly on an identifier.</returns>
    internal static IdentifierNameSyntax? GetDirectReceiver(InvocationExpressionSyntax invocation)
    {
        IdentifierNameSyntax? receiver = GetMemberChainRoot(invocation.Expression, out int memberDepth);
        return memberDepth == 1 ? receiver : null;
    }

    /// <summary>
    /// Peels every wrapper an expression's value may pass through before it reaches the construct that decides what
    /// happens to it: those <see cref="PeelExpressionWrappers"/> peels, <c>as</c>, <c>??</c>, an arm of a
    /// <c>switch</c> expression, and a tuple.
    /// </summary>
    /// <param name="expression">The expression.</param>
    /// <param name="isRenamed">
    /// When this method returns, whether the value may have become reachable under another type or name, or is only one
    /// of the values a condition chooses from, so that what is called on the result is not evidently called on it.
    /// </param>
    /// <returns>The outermost wrapper, or <paramref name="expression"/> itself when it is not wrapped.</returns>
    internal static SyntaxNode PeelValueWrappers(SyntaxNode expression, out bool isRenamed)
    {
        SyntaxNode current = PeelExpressionWrappers(expression);
        isRenamed = IsChosenByCondition(current);
        while (true)
        {
            SyntaxNode? wrapper = current.Parent switch
            {
                BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AsExpression) || binary.IsKind(SyntaxKind.CoalesceExpression) => binary,
                SwitchExpressionArmSyntax arm when arm.Expression == current => arm.Parent,
                ArgumentSyntax { Parent: TupleExpressionSyntax tuple } => tuple,
                _ => null,
            };
            if (wrapper is null)
            {
                return current;
            }

            isRenamed = true;
            current = PeelExpressionWrappers(wrapper);
        }
    }

    /// <summary>
    /// Determines whether the value of an expression is handed to code the enclosing member cannot see:
    /// returned, stored, passed as an argument, placed in a collection or initializer, or used to initialize
    /// another variable.
    /// </summary>
    /// <param name="expression">The expression whose value is examined.</param>
    /// <param name="includeArguments">Whether passing the value as an argument counts as handing it on.</param>
    /// <returns><see langword="true"/> if the value is handed to other code; otherwise <see langword="false"/>.</returns>
    internal static bool IsHandedToOtherCode(SyntaxNode expression, bool includeArguments = true)
    {
        return IsHandedToOtherCode(expression, _ => includeArguments);
    }

    /// <summary>
    /// Determines whether the value of an expression is handed to code the enclosing member cannot see, judging each
    /// argument it is passed as.
    /// </summary>
    /// <param name="expression">The expression whose value is examined.</param>
    /// <param name="isHandedOnAsArgument">Determines whether passing the value as an argument counts as handing it on.</param>
    /// <returns><see langword="true"/> if the value is handed to other code; otherwise <see langword="false"/>.</returns>
    internal static bool IsHandedToOtherCode(SyntaxNode expression, Func<ArgumentSyntax, bool> isHandedOnAsArgument)
    {
        SyntaxNode mention = PeelValueWrappers(expression, out bool isRenamed);
        return mention.Parent switch
        {
            // What is called through the other type or name is not followed: (local as IDisposable)?.Dispose().
            MemberAccessExpressionSyntax or ConditionalAccessExpressionSyntax => isRenamed,

            // Given another name by a pattern: local is IDisposable disposable, or a case or an arm of a switch on it.
            IsPatternExpressionSyntax patternMatch => DeclaresVariable(patternMatch.Pattern),
            SwitchStatementSyntax switchStatement => switchStatement.Sections.SelectMany(section => section.Labels).Any(DeclaresVariable),
            SwitchExpressionSyntax switchExpression => switchExpression.Arms.Any(arm => DeclaresVariable(arm.Pattern)),

            // Given another name by a reference: ref IDisposable alias = ref local;
            RefExpressionSyntax => true,

            // Returned to the caller: return observer; or yield return observer;
            ReturnStatementSyntax or YieldStatementSyntax => true,

            // Returned by a lambda: () => observer.
            AnonymousFunctionExpressionSyntax function => function.ExpressionBody == mention,

            // Yielded or named by a query: from item in items let kept = observer select observer.
            SelectClauseSyntax or LetClauseSyntax or GroupClauseSyntax => true,

            // Returned by an expression-bodied local function, or placed in an anonymous object: new { observer }.
            ArrowExpressionClauseSyntax or AnonymousObjectMemberDeclaratorSyntax => true,

            // Stored somewhere this member does not own: this.observer = observer;
            AssignmentExpressionSyntax assignment => assignment.Right == mention,

            // Passed to a method or constructor that may operate on it: BeginCapture(observer);
            ArgumentSyntax argument => isHandedOnAsArgument(argument),

            // Placed in a collection expression or an initializer, or used to initialize another
            // variable that may be operated on under its own name.
            ExpressionElementSyntax or InitializerExpressionSyntax or EqualsValueClauseSyntax => true,

            _ => false,
        };
    }

    private static bool DeclaresVariable(SyntaxNode pattern)
    {
        return pattern.DescendantNodesAndSelf().OfType<SingleVariableDesignationSyntax>().Any();
    }

    /// <summary>
    /// Collects the local variables that a nested function (a lambda, an anonymous method, or a local
    /// function) assigns to, or calls one of the given methods on.
    /// </summary>
    /// <param name="body">The member body being analyzed.</param>
    /// <param name="semanticModel">The semantic model for the body.</param>
    /// <param name="methodNames">The names of the methods that change the state being tracked.</param>
    /// <returns>The locals whose state a nested function can change.</returns>
    /// <remarks>
    /// A nested function runs when its delegate is invoked, not where it is written, so a call or a rebinding
    /// inside one changes the variable's state at a point a textual walk cannot place. Only those count:
    /// treating every capture as unknown would stop a rule reporting a genuine problem elsewhere in the same
    /// member.
    /// </remarks>
    internal static HashSet<ISymbol?> FindVariablesChangedInsideNestedFunctions(SyntaxNode body, SemanticModel semanticModel, string[] methodNames)
    {
        HashSet<ISymbol?> changedVariables = new(SymbolEqualityComparer.Default);
        foreach (SyntaxNode node in GetBodyDescendantNodes(body))
        {
            // The receiver may be wrapped: observer!.StartCapturingTasks() or observer?.StartCapturingTasks().
            IEnumerable<IdentifierNameSyntax> changed = node switch
            {
                InvocationExpressionSyntax invocation when GetDirectReceiver(invocation) is { } receiver
                    && methodNames.Contains(GetInvokedMethodName(invocation)) => [receiver],
                AssignmentExpressionSyntax assignment => GetAssignedIdentifiers(assignment),
                _ => [],
            };

            // The node came from the body's descendants, so the body is always an ancestor and always stops
            // the walk.
            if (changed.Any() && node.Ancestors().TakeWhile(ancestor => ancestor != body).Any(ancestor => !DoesNotBeginNestedFunction(ancestor)))
            {
                changedVariables.UnionWith(GetNamedLocals(changed, semanticModel));
            }
        }

        return changedVariables;
    }

    /// <summary>
    /// The names of the methods that hand back a disposable handle for an event subscription.
    /// </summary>
    internal static readonly string[] EventSubscriptionHandleMethodNames = ["AddObserver", "AddDataCollector", "Subscribe"];

    /// <summary>
    /// The names the library's <c>[JsonExtensionData]</c> properties are declared under.
    /// </summary>
    /// <remarks>
    /// A purely syntactic filter shared by BIDI022 and BIDI033, so that a receiver can be rejected without
    /// binding it; the attribute still decides whether a property matches. A member name cannot be aliased,
    /// so the written name settles the question for nearly every receiver in a file.
    /// <c>ExtensionDataPropertyNamesCoverTheLibrary</c> in the analyzer convention tests fails if the library
    /// ever declares such a property under a name not listed here.
    /// </remarks>
    internal static readonly HashSet<string> ExtensionDataPropertyNames = new(StringComparer.Ordinal)
    {
        "AdditionalData",
        "AdditionalCapabilities",
        "AdditionalCommandProperties",
    };

    /// <summary>
    /// Gets the name of the disposable handle type an invocation returns, for the three calls that
    /// hand one back.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="invocation">The invocation to inspect.</param>
    /// <returns>The handle type's name and the name of the method that returned it, or <see langword="null"/> when the call returns no handle.</returns>
    /// <remarks>
    /// <c>AddObserver</c> and <c>AddDataCollector</c> are recognised by their return types.
    /// <c>Subscribe</c> is not: <see cref="IObservable{T}"/> declares it as returning
    /// <see cref="IDisposable"/>, so the receiver is what identifies the call — an
    /// <see cref="IObservable{T}"/> of a library event-args type can only have come from this
    /// library's <c>ToObservable</c>.
    /// </remarks>
    internal static EventSubscriptionHandle? GetEventSubscriptionHandle(SemanticModel semanticModel, InvocationExpressionSyntax invocation)
    {
        // Callers ask this of every invocation that initializes a local or is assigned to one, nearly none of which
        // name one of these methods; the syntactic check spares the semantic bind for all of them.
        if (!CouldInvokeAnyOf(invocation, EventSubscriptionHandleMethodNames)
            || semanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
        {
            return null;
        }

        if (method.Name == "AddObserver" && IsObservableEventMethod(method) && IsLibraryTypeNamed(method.ReturnType, "EventObserver"))
        {
            return new EventSubscriptionHandle("EventObserver", method.Name);
        }

        if (method.Name == "AddDataCollector" && IsObservableEventMethod(method) && IsLibraryTypeNamed(method.ReturnType, "EventDataCollector"))
        {
            return new EventSubscriptionHandle("EventDataCollector", method.Name);
        }

        return method.Name == "Subscribe" && IsLibraryEventObservable(semanticModel, invocation)
            ? new EventSubscriptionHandle("ObservableEventSubscription", method.Name)
            : null;
    }

    /// <summary>
    /// Determines whether an invocation's receiver is an observable over this library's event
    /// arguments.
    /// </summary>
    /// <param name="semanticModel">The semantic model for the document.</param>
    /// <param name="invocation">The invocation to inspect.</param>
    /// <returns><see langword="true"/> if the receiver is such an observable; otherwise <see langword="false"/>.</returns>
    private static bool IsLibraryEventObservable(SemanticModel semanticModel, InvocationExpressionSyntax invocation)
    {
        // The receiver of observable.Subscribe(observer), or of observable?.Subscribe(observer).
        ExpressionSyntax? receiver = invocation.Expression switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Expression,
            MemberBindingExpressionSyntax memberBinding => memberBinding.Ancestors().OfType<ConditionalAccessExpressionSyntax>().First(conditionalAccess => conditionalAccess.WhenNotNull.Span.Contains(memberBinding.Span)).Expression,
            _ => null,
        };

        return receiver is not null
            && semanticModel.GetTypeInfo(receiver).Type is INamedTypeSymbol { Name: "IObservable", TypeArguments.Length: 1 } observable
            && observable.TypeArguments[0] is INamedTypeSymbol eventArgsType
            && IsInWebDriverBiDiNamespace(eventArgsType);
    }

    /// <summary>
    /// Determines whether a Module type has <c>Module</c> anywhere in its base-type chain.
    /// </summary>
    /// <param name="type">The type to inspect.</param>
    /// <returns><see langword="true"/> if the type inherits from <c>Module</c>; otherwise <see langword="false"/>.</returns>
    internal static bool IsModuleSubclass(INamedTypeSymbol? type)
    {
        INamedTypeSymbol? current = type!.BaseType;
        while (current != null)
        {
            if (IsLibraryTypeNamed(current, "Module"))
            {
                return true;
            }

            current = current.BaseType;
        }

        return false;
    }

    private static SyntaxNode? GetMethodBodyFromSymbol(SyntaxNodeAnalysisContext context, ExpressionSyntax expression)
    {
        ISymbol? symbol = context.SemanticModel.GetSymbolInfo(expression).Symbol;
        if (symbol is ILocalSymbol local)
        {
            return GetLambdaHeldInLocal(local, context.SemanticModel)?.Body;
        }

        if (symbol is not IMethodSymbol methodSymbol)
        {
            return null;
        }

        // A method group naming a partial method binds to its defining declaration, which has no body. The
        // implementation part carries the body, and may be declared in another part of the type, even in another
        // file or a source-generated one.
        methodSymbol = methodSymbol.PartialImplementationPart ?? methodSymbol;

        // In an IDE, a method of a referenced project has a declaration too, but this compilation cannot analyze it.
        SyntaxReference? syntaxReference = methodSymbol.DeclaringSyntaxReferences.FirstOrDefault();
        if (syntaxReference == null || !context.Compilation.ContainsSyntaxTree(syntaxReference.SyntaxTree))
        {
            return null;
        }

        // A method group can bind to a symbol whose declaring syntax is neither an ordinary method nor a
        // local function. The clearest case is a delegate type declared in the same compilation: its
        // implicit Invoke member reports the DelegateDeclarationSyntax as its declaration, so
        // `handler.Invoke` passed to AddObserver arrives here as a delegate declaration. There is no
        // body to inspect in that case, and saying so lets the caller decline to analyze the handler
        // rather than the analyzer throwing and suppressing itself for the whole file.
        SyntaxNode methodDeclaration = syntaxReference.GetSyntax();
        return methodDeclaration switch
        {
            MethodDeclarationSyntax method => method.Body ?? (SyntaxNode?)method.ExpressionBody?.Expression,
            LocalFunctionStatementSyntax localFunction => localFunction.Body ?? (SyntaxNode?)localFunction.ExpressionBody?.Expression,
            _ => null,
        };
    }

    /// <summary>
    /// Determines whether a type, one of its base types, or an interface one of them implements is a library type with
    /// one of the given names.
    /// </summary>
    /// <param name="type">The type to inspect.</param>
    /// <param name="typeNames">The names of the library types to look for.</param>
    /// <returns><see langword="true"/> if a library type with one of the names is found; otherwise <see langword="false"/>.</returns>
    internal static bool HasTypeOrBaseOrInterface(ITypeSymbol? type, params string[] typeNames)
    {
        for (ITypeSymbol? current = type; current != null; current = current.BaseType)
        {
            // Require the matched type to be declared in the WebDriverBiDi namespace so a user's own
            // type that merely shares a name (for example a class named BiDiDriver, or an interface
            // named IBiDiModuleHost, in another namespace) is not treated as the library type.
            if (current is not INamedTypeSymbol namedCurrent)
            {
                continue;
            }

            if (typeNames.Contains(namedCurrent.Name) && IsInWebDriverBiDiNamespace(namedCurrent))
            {
                return true;
            }

            if (namedCurrent.AllInterfaces.Any(interfaceType => typeNames.Contains(interfaceType.Name) && IsInWebDriverBiDiNamespace(interfaceType)))
            {
                return true;
            }
        }

        return false;
    }
}
