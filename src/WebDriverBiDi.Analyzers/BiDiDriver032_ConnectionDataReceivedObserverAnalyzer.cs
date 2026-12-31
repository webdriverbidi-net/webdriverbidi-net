// <copyright file="BiDiDriver032_ConnectionDataReceivedObserverAnalyzer.cs" company="WebDriverBiDi.NET Committers">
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
/// Analyzer that detects an observer added to <c>Connection.OnDataReceived</c> on a connection that the same body wraps
/// in a <c>Transport</c>. The event hands over ownership of a pooled buffer rather than broadcasting a copy, so it admits
/// one observer, which the transport claims when it is constructed: adding another throws, and constructing a transport
/// over a connection that already has one throws an <c>ArgumentException</c>.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class BiDiDriver032_ConnectionDataReceivedObserverAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// The diagnostic ID for this analyzer.
    /// </summary>
    public const string DiagnosticId = "BIDI032";

    private const string Category = "Usage";

    private static readonly LocalizableString Title = "OnDataReceived observed on a connection a Transport owns";

    private static readonly LocalizableString MessageFormat = "'{0}' observes OnDataReceived on '{1}', which this code also wraps in a Transport. The event admits one observer, which the transport claims, so this throws at runtime. Observe OnLogMessage at Trace level to see protocol traffic, or the transport's own events to see messages.";

    private static readonly LocalizableString Description = "Connection.OnDataReceived hands the observer ownership of a pooled buffer instead of broadcasting a copy, so it admits exactly one observer. A Transport claims it when it is constructed over the connection: adding a second observer throws, and constructing a Transport over a connection that already has one throws an ArgumentException. To inspect traffic, observe the connection's OnLogMessage at Trace level; to inspect messages, observe the transport's events. Observing OnDataReceived is only valid on a connection that no Transport wraps.";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description,
        helpLinkUri: "https://webdriverbidi-net.github.io/webdriverbidi-net/articles/advanced/analyzers.html#bidi032");

    private static readonly string[] ObserverAddingMethodNames = ["AddObserver", "AddDataCollector", "ToObservable"];

    private static readonly string[] ObserverReleasingMethodNames = ["Dispose", "DisposeAsync", "Unobserve"];

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSyntaxNodeAction(AnalyzeBody, AnalyzerSymbolHelpers.ExecutableBodyKinds);
    }

    private static void AnalyzeBody(SyntaxNodeAnalysisContext context)
    {
        SemanticModel semanticModel = context.SemanticModel;

        // The names are matched from syntax alone first: finding the wrapped connections binds every object creation in
        // the body, which is wasted on the great majority of bodies that never mention the event.
        List<SimpleNameSyntax> eventNames = [.. AnalyzerSymbolHelpers.GetBodyDescendantNodes(context.Node).OfType<SimpleNameSyntax>().Where(name => name.Identifier.ValueText == "OnDataReceived")];
        if (eventNames.Count == 0)
        {
            return;
        }

        Dictionary<ISymbol, List<BaseObjectCreationExpressionSyntax>> wrappedConnections = FindConnectionsWrappedInTransport(context.Node, semanticModel);
        if (wrappedConnections.Count == 0)
        {
            return;
        }

        foreach (SimpleNameSyntax eventName in eventNames)
        {
            // The event read is `connection.OnDataReceived`, or `.OnDataReceived` bound through a null-conditional access.
            if (eventName.Parent is not (MemberAccessExpressionSyntax or MemberBindingExpressionSyntax))
            {
                continue;
            }

            // A bare `OnDataReceived` that is itself the receiver of a member access (inside a derived connection) reads
            // the event of `this`, which no transport in this body was given.
            ExpressionSyntax eventAccess = (ExpressionSyntax)eventName.Parent;
            if (eventAccess is MemberAccessExpressionSyntax memberAccess && memberAccess.Name != eventName)
            {
                continue;
            }

            if (AnalyzerSymbolHelpers.GetMemberChainRoot(eventAccess, out int memberDepth) is not { } connectionIdentifier
                || memberDepth != 1
                || semanticModel.GetSymbolInfo(connectionIdentifier).Symbol is not { } connection
                || !wrappedConnections.TryGetValue(connection, out List<BaseObjectCreationExpressionSyntax>? transportCreations)
                || semanticModel.GetSymbolInfo(eventAccess).Symbol is not IPropertySymbol eventProperty
                || !AnalyzerSymbolHelpers.HasTypeOrBaseOrInterface(eventProperty.ContainingType, "Connection"))
            {
                continue;
            }

            // Only a transport that can hold the connection while the observer does conflicts with it. A connection the
            // body reassigns may not be the one either was given.
            if (GetObserverAddingInvocation(eventAccess) is { } invocation
                && !IsReassigned(context.Node, connection, semanticModel)
                && transportCreations.Any(creation => !AreMutuallyExclusive(invocation, creation) && !IsReleasedBefore(invocation, creation, semanticModel)))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation(), AnalyzerSymbolHelpers.GetInvokedMethodName(invocation), connectionIdentifier.Identifier.ValueText));
            }
        }
    }

    /// <summary>
    /// Collects the locals and parameters this body passes to the constructor of a <c>Transport</c>.
    /// </summary>
    /// <param name="body">The body to search.</param>
    /// <param name="semanticModel">The semantic model.</param>
    /// <returns>The symbols of the connections wrapped in a transport, with the constructions that wrap each.</returns>
    private static Dictionary<ISymbol, List<BaseObjectCreationExpressionSyntax>> FindConnectionsWrappedInTransport(SyntaxNode body, SemanticModel semanticModel)
    {
        Dictionary<ISymbol, List<BaseObjectCreationExpressionSyntax>> wrapped = new(SymbolEqualityComparer.Default);
        foreach (BaseObjectCreationExpressionSyntax creation in AnalyzerSymbolHelpers.GetBodyDescendantNodes(body).OfType<BaseObjectCreationExpressionSyntax>())
        {
            if (creation.ArgumentList is not { Arguments.Count: > 0 } arguments
                || !AnalyzerSymbolHelpers.HasTypeOrBaseOrInterface(semanticModel.GetTypeInfo(creation).Type, "Transport"))
            {
                continue;
            }

            foreach (ArgumentSyntax argument in arguments.Arguments)
            {
                ExpressionSyntax value = AnalyzerSymbolHelpers.Unwrap(argument.Expression);
                ISymbol? symbol = value is IdentifierNameSyntax identifier ? semanticModel.GetSymbolInfo(identifier).Symbol : null;
                if (symbol is ILocalSymbol or IParameterSymbol)
                {
                    if (!wrapped.TryGetValue(symbol, out List<BaseObjectCreationExpressionSyntax>? creations))
                    {
                        creations = [];
                        wrapped[symbol] = creations;
                    }

                    creations.Add(creation);
                }
            }
        }

        return wrapped;
    }

    /// <summary>
    /// Gets the call that adds an observer to an event read: <c>AddObserver</c> or <c>AddDataCollector</c> on the event,
    /// or <c>Subscribe</c> on the event's <c>ToObservable()</c>.
    /// </summary>
    /// <param name="eventAccess">The read of the event.</param>
    /// <returns>The call, or <see langword="null"/> when the event is read for some other purpose.</returns>
    private static InvocationExpressionSyntax? GetObserverAddingInvocation(ExpressionSyntax eventAccess)
    {
        if (GetCallOn(eventAccess) is not { } invocation || !ObserverAddingMethodNames.Contains(AnalyzerSymbolHelpers.GetInvokedMethodName(invocation)))
        {
            return null;
        }

        if (AnalyzerSymbolHelpers.GetInvokedMethodName(invocation) != "ToObservable")
        {
            return invocation;
        }

        // An observable adds an observer only when something subscribes to it.
        return GetCallOn(invocation) is { } subscription && AnalyzerSymbolHelpers.GetInvokedMethodName(subscription) == "Subscribe" ? subscription : null;
    }

    /// <summary>
    /// Gets the call made on an expression, <c>receiver.Method()</c> or <c>receiver?.Method()</c>, through the
    /// parentheses and null-forgiving operators around the receiver.
    /// </summary>
    /// <param name="receiver">The expression, which is not itself the name of a member access.</param>
    /// <returns>The call, or <see langword="null"/> when the expression is not the receiver of one.</returns>
    private static InvocationExpressionSyntax? GetCallOn(ExpressionSyntax receiver)
    {
        SyntaxNode current = receiver;
        while (current.Parent is ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax)
        {
            current = current.Parent;
        }

        ExpressionSyntax? member = current.Parent is ConditionalAccessExpressionSyntax conditionalAccess
            ? AnalyzerSymbolHelpers.GetReceiverMemberBinding(conditionalAccess)
            : current.Parent as MemberAccessExpressionSyntax;
        return member?.Parent as InvocationExpressionSyntax;
    }

    private static bool IsReassigned(SyntaxNode body, ISymbol connection, SemanticModel semanticModel)
    {
        return AnalyzerSymbolHelpers.GetBodyDescendantNodes(body)
            .OfType<AssignmentExpressionSyntax>()
            .SelectMany(AnalyzerSymbolHelpers.GetAssignedIdentifiers)
            .Any(target => AnalyzerSymbolHelpers.IsMentionOf(target, connection, semanticModel));
    }

    /// <summary>
    /// Determines whether no pass through the body reaches both nodes.
    /// </summary>
    /// <param name="first">One node.</param>
    /// <param name="second">The other node.</param>
    /// <returns><see langword="true"/> if the nodes exclude each other; otherwise <see langword="false"/>.</returns>
    private static bool AreMutuallyExclusive(SyntaxNode first, SyntaxNode second)
    {
        // A construction that holds the call, as an argument or in its initializer, runs it, and a handler may construct
        // the transport.
        return !first.Span.OverlapsWith(second.Span)
            && !(first.SpanStart < second.SpanStart ? AnalyzerSymbolHelpers.MayRunAfter(first, second) : AnalyzerSymbolHelpers.MayRunAfter(second, first));
    }

    /// <summary>
    /// Determines whether whichever of the observer and the transport comes first has let go of the event by the time the
    /// other claims it.
    /// </summary>
    /// <param name="observerCall">The call that adds the observer.</param>
    /// <param name="transportCreation">The construction of the transport.</param>
    /// <param name="semanticModel">The semantic model.</param>
    /// <returns><see langword="true"/> if the two never hold the event together; otherwise <see langword="false"/>.</returns>
    private static bool IsReleasedBefore(InvocationExpressionSyntax observerCall, BaseObjectCreationExpressionSyntax transportCreation, SemanticModel semanticModel)
    {
        return observerCall.SpanStart > transportCreation.SpanStart
            ? IsTransportDisposedBefore(transportCreation, observerCall.SpanStart, semanticModel)
            : IsObserverReleasedBefore(observerCall, transportCreation.SpanStart, semanticModel);
    }

    private static bool IsTransportDisposedBefore(BaseObjectCreationExpressionSyntax transportCreation, int position, SemanticModel semanticModel)
    {
        if (GetEndOfUsing(transportCreation) is { } end)
        {
            return end <= position;
        }

        return GetHolder(transportCreation, semanticModel) is { } holder
            && GetMentionsBetween(transportCreation, position, holder, semanticModel).Any(mention => GetMemberUsed(mention)?.Identifier.ValueText == "DisposeAsync");
    }

    /// <summary>
    /// Determines whether an observer has been released before a position: by the end of the <c>using</c> statement or the
    /// block of the <c>using</c> declaration that holds it, or by a <c>Dispose</c>, <c>DisposeAsync</c> or
    /// <c>Unobserve</c> on the variable holding it. One given to something this rule does not follow may have been.
    /// </summary>
    private static bool IsObserverReleasedBefore(InvocationExpressionSyntax observerCall, int position, SemanticModel semanticModel)
    {
        if (GetEndOfUsing(observerCall) is { } end)
        {
            return end <= position;
        }

        // connection.OnDataReceived.AddObserver(...).Dispose() keeps no observer.
        if (GetCallOn(observerCall) is { } chainedCall && ObserverReleasingMethodNames.Contains(AnalyzerSymbolHelpers.GetInvokedMethodName(chainedCall)))
        {
            return true;
        }

        if (GetHolder(observerCall, semanticModel) is not { } holder)
        {
            return AnalyzerSymbolHelpers.IsHandedToOtherCode(observerCall);
        }

        return GetMentionsBetween(observerCall, position, holder, semanticModel).Any(mention => MayRelease(mention, semanticModel));
    }

    /// <summary>
    /// Gets where the <c>using</c> statement or declaration that a value is the resource of disposes it.
    /// </summary>
    private static int? GetEndOfUsing(ExpressionSyntax resource)
    {
        if (resource.Ancestors().OfType<UsingStatementSyntax>().FirstOrDefault(usingStatement => usingStatement.Declaration?.Span.Contains(resource.Span) == true || usingStatement.Expression?.Span.Contains(resource.Span) == true) is { } holdingUsing)
        {
            return holdingUsing.Span.End;
        }

        if (AnalyzerSymbolHelpers.PeelValueWrappers(resource, out _).Parent is EqualsValueClauseSyntax { Parent.Parent.Parent: LocalDeclarationStatementSyntax declaration } && declaration.UsingKeyword.IsKind(SyntaxKind.UsingKeyword))
        {
            // A top-level statement's scope is the whole program.
            SyntaxNode scope = declaration.Parent is GlobalStatementSyntax globalStatement ? globalStatement.Parent! : declaration.Parent!;
            return scope.Span.End;
        }

        return null;
    }

    /// <summary>
    /// Gets the variable, or the field of <c>this</c>, that a value initializes or is assigned to, if there is one.
    /// </summary>
    private static ISymbol? GetHolder(ExpressionSyntax value, SemanticModel semanticModel)
    {
        return AnalyzerSymbolHelpers.PeelValueWrappers(value, out _) is not TupleExpressionSyntax and { Parent: { } parent }
            ? parent switch
            {
                EqualsValueClauseSyntax initializer => semanticModel.GetDeclaredSymbol(initializer.Parent!),
                AssignmentExpressionSyntax assignment when AnalyzerSymbolHelpers.Unwrap(assignment.Left) is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } => semanticModel.GetSymbolInfo(assignment.Left).Symbol,
                _ => null,
            }
            : null;
    }

    /// <summary>
    /// Gets the mentions of a variable in the code that runs between a value being given to it and a later position: those
    /// written between the two, and those in a lambda or local function that something between the two may run.
    /// </summary>
    private static IEnumerable<ExpressionSyntax> GetMentionsBetween(ExpressionSyntax value, int position, ISymbol holder, SemanticModel semanticModel)
    {
        SyntaxNode function = value.Ancestors().TakeWhile(AnalyzerSymbolHelpers.DoesNotBeginNestedFunction).Last();
        bool IsBetween(SyntaxNode node) => node.SpanStart > value.SpanStart && node.SpanStart < position;
        foreach (IdentifierNameSyntax identifier in function.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (!AnalyzerSymbolHelpers.IsMentionOf(identifier, holder, semanticModel))
            {
                continue;
            }

            SyntaxNode? nestedFunction = identifier.Ancestors().TakeWhile(ancestor => ancestor != function).LastOrDefault(ancestor => !AnalyzerSymbolHelpers.DoesNotBeginNestedFunction(ancestor));
            if (nestedFunction is null ? IsBetween(identifier) : MayRunBetween(nestedFunction, function, IsBetween))
            {
                yield return identifier.Parent is MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } fieldAccess ? fieldAccess : identifier;
            }
        }
    }

    private static bool MayRunBetween(SyntaxNode nestedFunction, SyntaxNode function, Func<SyntaxNode, bool> isBetween)
    {
        string? name = nestedFunction is LocalFunctionStatementSyntax localFunction
            ? localFunction.Identifier.ValueText
            : AnalyzerSymbolHelpers.PeelValueWrappers(nestedFunction, out _).Parent switch
            {
                EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax variable } => variable.Identifier.ValueText,
                AssignmentExpressionSyntax assignment when AnalyzerSymbolHelpers.Unwrap(assignment.Left) is IdentifierNameSyntax target => target.Identifier.ValueText,
                _ => null,
            };

        // A lambda that is given no name is passed or called where it is written.
        return name is null
            ? isBetween(nestedFunction)
            : function.DescendantNodes().OfType<IdentifierNameSyntax>().Any(mention =>
                mention.Identifier.ValueText == name
                && isBetween(mention)
                && !AnalyzerSymbolHelpers.IsAssignedTo(mention));
    }

    /// <summary>
    /// Determines whether a mention of the variable holding an observer may release it: <c>observer.Dispose()</c>,
    /// <c>connection.OnDataReceived.RemoveObserver(observer.Id)</c>, or the observer handed to other code.
    /// </summary>
    private static bool MayRelease(ExpressionSyntax mention, SemanticModel semanticModel)
    {
        if (GetMemberUsed(mention) is not { } member)
        {
            return AnalyzerSymbolHelpers.IsHandedToOtherCode(mention);
        }

        return ObserverReleasingMethodNames.Contains(member.Identifier.ValueText)
            || (member.Identifier.ValueText == "Id" && AnalyzerSymbolHelpers.IsHandedToOtherCode((ExpressionSyntax)AnalyzerSymbolHelpers.PeelExpressionWrappers(mention).Parent!))
            || LocalOwnership.IsUnknownToLibrary(member.Parent!, semanticModel);
    }

    // The member an expression is the receiver of: Dispose for observer.Dispose() and observer?.Dispose().
    private static SimpleNameSyntax? GetMemberUsed(ExpressionSyntax expression)
    {
        SyntaxNode receiver = AnalyzerSymbolHelpers.PeelExpressionWrappers(expression);
        return receiver.Parent switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name,
            ConditionalAccessExpressionSyntax conditionalAccess => AnalyzerSymbolHelpers.GetReceiverMemberBinding(conditionalAccess)?.Name,
            _ => null,
        };
    }
}
