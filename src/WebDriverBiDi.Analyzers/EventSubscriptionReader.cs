// <copyright file="EventSubscriptionReader.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

/// <summary>
/// Reads the two halves of an event subscription from syntax: the local registration on a module's observable
/// event, and the events a <c>session.subscribe</c> command names.
/// </summary>
internal static class EventSubscriptionReader
{
    /// <summary>
    /// Reads an invocation as a local subscription to a module's observable event: <c>AddObserver</c>,
    /// <c>AddDataCollector</c>, or <c>Subscribe</c> on the event's <c>ToObservable()</c> sequence.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="invocation">The invocation.</param>
    /// <param name="readModule">Resolves the expression the event is read from, when it may be a local that holds a module.</param>
    /// <returns>The subscription, or <see langword="null"/> when the invocation is not one.</returns>
    internal static LocalEventSubscription? ReadLocalSubscription(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation, Func<ExpressionSyntax, ExpressionSyntax>? readModule = null)
    {
        // The call may be made through a conditional access (observable?.AddObserver(...)), so its receiver is
        // read through one.
        if (GetReceiver(invocation.Expression) is not { } eventExpression)
        {
            return null;
        }

        // Cheap syntactic pre-filter before the expensive semantic bind.
        string methodName = AnalyzerSymbolHelpers.GetInvokedMethodName(invocation);
        if (methodName is not ("AddObserver" or "AddDataCollector" or "Subscribe")
            || context.SemanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol)
        {
            return null;
        }

        // Subscribe is reached through the IObservable<T> adapter, so the event is the receiver of that
        // ToObservable call.
        if (methodName == "Subscribe")
        {
            if (eventExpression is not InvocationExpressionSyntax adapterCall
                || AnalyzerSymbolHelpers.GetInvokedName(adapterCall)?.Identifier.ValueText != "ToObservable"
                || GetReceiver(adapterCall.Expression) is not { } adaptedEvent)
            {
                return null;
            }

            eventExpression = adaptedEvent;
        }

        return IsModuleObservableEvent(context, eventExpression, readModule, out string? eventName, out ExpressionSyntax? driverExpression)
            ? new LocalEventSubscription(invocation, eventName!, methodName, eventExpression, driverExpression!)
            : null;
    }

    /// <summary>
    /// Gets the parameters argument of an invocation that sends a subscription: <c>Session.SubscribeAsync</c>, or the
    /// driver's <c>ExecuteCommandAsync</c> given <c>SubscribeCommandParameters</c>, through a conditional access too.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="invocation">The invocation.</param>
    /// <returns>The parameters expression, or <see langword="null"/> when the invocation sends no subscription.</returns>
    internal static ExpressionSyntax? GetSubscriptionParameters(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        // Cheap syntactic pre-filter before the expensive semantic bind.
        string? memberName = AnalyzerSymbolHelpers.GetInvokedName(invocation)?.Identifier.ValueText;
        if ((memberName != "SubscribeAsync" && memberName != "ExecuteCommandAsync")
            || invocation.ArgumentList.Arguments.Count == 0
            || context.SemanticModel.GetSymbolInfo(invocation).Symbol is not IMethodSymbol methodSymbol)
        {
            return null;
        }

        // Found by parameter rather than position, so named and reordered arguments are read as the positional form is.
        return AnalyzerSymbolHelpers.GetArgumentForFirstParameter(invocation, methodSymbol) is { } parametersArgument
            && IsSubscription(context, memberName, methodSymbol, parametersArgument.Expression)
            ? AnalyzerSymbolHelpers.UnwrapKeepingType(parametersArgument.Expression)
            : null;
    }

    /// <summary>
    /// Determines whether a set of subscribed names covers an event, by its own name, by its module's, or, for an
    /// event that carries a whole module (<c>goog:cdp</c>), by the name of any event of that module.
    /// </summary>
    /// <param name="eventName">The event name.</param>
    /// <param name="subscribedEvents">The subscribed names.</param>
    /// <returns><see langword="true"/> if the event is covered; otherwise <see langword="false"/>.</returns>
    internal static bool IsEventSubscribed(string eventName, System.Collections.Generic.HashSet<string> subscribedEvents)
    {
        if (subscribedEvents.Contains(eventName))
        {
            return true;
        }

        // A subscription to a bare module name (for example "log") subscribes to every event in that
        // module, so it covers a fully-qualified event such as "log.entryAdded".
        int dotIndex = eventName.IndexOf('.');
        return dotIndex > 0
            ? subscribedEvents.Contains(eventName.Substring(0, dotIndex))
            : subscribedEvents.Any(subscribedEvent => subscribedEvent.StartsWith(eventName + ".", System.StringComparison.Ordinal));
    }

    /// <summary>
    /// Determines whether an expression reads an observable event from a module property of a driver.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="expression">The expression.</param>
    /// <param name="readModule">Resolves the expression the event is read from, or <see langword="null"/> to take it as written.</param>
    /// <param name="eventName">When this method returns <see langword="true"/>, the event's protocol name.</param>
    /// <param name="driverExpression">When this method returns <see langword="true"/>, the expression the module is read from.</param>
    /// <returns><see langword="true"/> if the expression reads such an event; otherwise <see langword="false"/>.</returns>
    internal static bool IsModuleObservableEvent(
        SyntaxNodeAnalysisContext context,
        ExpressionSyntax expression,
        Func<ExpressionSyntax, ExpressionSyntax>? readModule,
        out string? eventName,
        out ExpressionSyntax? driverExpression)
    {
        eventName = null;
        driverExpression = null;

        ITypeSymbol? typeSymbol = context.SemanticModel.GetTypeInfo(expression).Type;

        // Check if the type is ObservableEvent<T>
        if (typeSymbol is not INamedTypeSymbol namedType || namedType.Name != "ObservableEvent")
        {
            return false;
        }

        // The event must be reached through a module property of a driver: driver.Log.OnEntryAdded,
        // where Log is a module-typed property and its receiver has the driver type. The
        // driver may be spelled any way that has that type — a local, a parameter, a field reached
        // through `this`, a property of another object, or the result of a call — and the caller
        // decides which of those spellings this body can judge.
        // Either step may be a conditional access: driver?.Log.OnEntryAdded, driver.Log?.OnEntryAdded.
        ExpressionSyntax? moduleAccess = GetReceiver(expression);
        moduleAccess = moduleAccess is null || readModule is null ? moduleAccess : readModule(moduleAccess);
        ExpressionSyntax? moduleReceiver = moduleAccess is null ? null : GetReceiver(moduleAccess);
        if (moduleAccess is null || moduleReceiver is null)
        {
            return false;
        }

        if (context.SemanticModel.GetSymbolInfo(moduleAccess).Symbol is not IPropertySymbol moduleProperty || !IsModuleType(moduleProperty.Type))
        {
            return false;
        }

        if (!AnalyzerSymbolHelpers.IsCommandExecutorType(context.SemanticModel.GetTypeInfo(moduleReceiver).Type))
        {
            return false;
        }

        // Extract the EventName from the ObservableEvent property
        eventName = GetEventNameFromProperty(context, expression);
        driverExpression = moduleReceiver;
        return eventName != null;
    }

    /// <summary>
    /// Gets the expression a member is read from, whether it is written as a member access (<c>receiver.Member</c>)
    /// or as the member binding of a conditional access (<c>receiver?.Member</c>), without the parentheses and
    /// null-forgiving operators around it.
    /// </summary>
    /// <param name="member">The member expression.</param>
    /// <returns>The receiver, or <see langword="null"/> when the expression is neither shape.</returns>
    internal static ExpressionSyntax? GetReceiver(ExpressionSyntax member)
    {
        return member switch
        {
            MemberAccessExpressionSyntax memberAccess => AnalyzerSymbolHelpers.UnwrapKeepingType(memberAccess.Expression),

            // A member binding always sits in the non-null branch of the conditional access that supplies its receiver.
            MemberBindingExpressionSyntax memberBinding => AnalyzerSymbolHelpers.UnwrapKeepingType(memberBinding.Ancestors()
                .OfType<ConditionalAccessExpressionSyntax>()
                .First(conditionalAccess => conditionalAccess.WhenNotNull.Span.Contains(memberBinding.Span))
                .Expression),
            _ => null,
        };
    }

    /// <summary>
    /// Gets the protocol name of the observable event a property expression reads.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="expression">The property expression.</param>
    /// <returns>The event name, or <see langword="null"/> when the expression names no observable event property.</returns>
    internal static string? GetEventNameFromProperty(SyntaxNodeAnalysisContext context, ExpressionSyntax expression)
    {
        ISymbol? symbol = context.SemanticModel.GetSymbolInfo(expression).Symbol;
        if (symbol is not IPropertySymbol propertySymbol)
        {
            return null;
        }

        // Read the event name from [ObservableEventName("...")] — works for both source-backed
        // and metadata-backed symbols, so this analyzer functions when WebDriverBiDi is
        // referenced as a compiled assembly rather than compiled alongside user code.
        foreach (AttributeData attr in propertySymbol.GetAttributes())
        {
            if (attr.AttributeClass is { Name: "ObservableEventNameAttribute" } &&
                attr.ConstructorArguments.Length > 0 &&
                attr.ConstructorArguments[0].Value is string eventName)
            {
                return eventName;
            }
        }

        return null;
    }

    /// <summary>
    /// Determines whether an invocation sends a subscription: <c>Session.SubscribeAsync</c>, whose
    /// argument can only be subscription parameters, or the driver's <c>ExecuteCommandAsync</c> given a
    /// <c>SubscribeCommandParameters</c> argument, one that may hold it, or asked for a <c>SubscribeCommandResult</c>.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="memberName">The invoked member's name, already known to be one of the two.</param>
    /// <param name="methodSymbol">The bound method.</param>
    /// <param name="parametersArgument">The invocation's command parameters argument.</param>
    /// <returns><see langword="true"/> if the invocation sends a subscription; otherwise <see langword="false"/>.</returns>
    internal static bool IsSubscription(SyntaxNodeAnalysisContext context, string memberName, IMethodSymbol methodSymbol, ExpressionSyntax parametersArgument)
    {
        if (memberName == "SubscribeAsync")
        {
            return IsSessionModule(methodSymbol.ContainingType);
        }

        // ExecuteCommandAsync sends whatever parameters it is given, so only the argument's type, or, for an argument
        // typed as a base class, the result the call asks for, says whether this call is a subscription. The library's
        // own types are required, as for the session module, so a user's type of the same name is not mistaken for one.
        // An argument typed as the root of all parameters may be a subscription whatever result is asked for.
        ITypeSymbol? parametersType = context.SemanticModel.GetTypeInfo(parametersArgument).Type;
        return AnalyzerSymbolHelpers.IsCommandExecutorType(methodSymbol.ContainingType)
            && (AnalyzerSymbolHelpers.HasTypeOrBaseOrInterface(parametersType, "SubscribeCommandParameters")
                || (parametersType is INamedTypeSymbol { Arity: 0 } && AnalyzerSymbolHelpers.IsLibraryTypeNamed(parametersType, "CommandParameters"))
                || methodSymbol.TypeArguments.Any(resultType => AnalyzerSymbolHelpers.IsLibraryTypeNamed(resultType, "SubscribeCommandResult")));
    }

    /// <summary>
    /// Reads the event names a subscription parameters construction names.
    /// </summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="objectCreation">The parameters construction.</param>
    /// <param name="eventNames">The set the names are added to.</param>
    /// <returns><see langword="true"/> if every name was read; <see langword="false"/> if the set is incomplete.</returns>
    internal static bool ExtractEventNamesFromSubscribeParameters(
        SyntaxNodeAnalysisContext context,
        BaseObjectCreationExpressionSyntax objectCreation,
        System.Collections.Generic.HashSet<string> eventNames)
    {
        // A consumer's own parameters type names its events wherever it likes: class LogSubscription() : SubscribeCommandParameters("log.entryAdded").
        if (context.SemanticModel.GetTypeInfo(objectCreation).Type is not INamedTypeSymbol parametersType || !AnalyzerSymbolHelpers.IsInWebDriverBiDiNamespace(parametersType))
        {
            return false;
        }

        // Handle: new SubscribeCommandParameters(new[] { "log.entryAdded", "network.beforeRequest" }),
        // the constructor new SubscribeCommandParameters("log.entryAdded", "network.beforeRequest"), and their
        // target-typed new(...) equivalents.
        // Events is exposed as a mutable list, so an object initializer can add to the set the
        // constructor arguments established. An initializer leaves the event set intact only when
        // every one of its elements assigns some other member (BrowsingContextIds or UserContextIds); anything
        // else — an assignment to Events, or a collection-initializer element, which adds an event
        // directly — puts events into the set that are not written in the constructor arguments.
        if (objectCreation.Initializer != null && MayExtendEventList(objectCreation.Initializer))
        {
            return false;
        }

        if (objectCreation.ArgumentList == null || objectCreation.ArgumentList.Arguments.Count == 0)
        {
            // A construction that passes no events names none: nothing to add, and nothing unread.
            // The library's own parameters type has no such constructor, so this arises only for a
            // type of the same shape declared elsewhere.
            return true;
        }

        // A construction that binds to no constructor names its events nowhere this can read.
        if (AnalyzerSymbolHelpers.GetSubscribeEventsArguments(context.SemanticModel, objectCreation, objectCreation.ArgumentList) is not { } eventsArguments)
        {
            return false;
        }

        return eventsArguments.All(eventsArgument => ExtractEventNamesFromArrayExpression(context, eventsArgument, eventNames));
    }

    private static bool MayExtendEventList(InitializerExpressionSyntax initializer)
    {
        return !initializer.Expressions.All(expression =>
            expression is AssignmentExpressionSyntax { Left: IdentifierNameSyntax identifier }
            && identifier.Identifier.ValueText != "Events");
    }

    private static bool ExtractEventNamesFromArrayExpression(
        SyntaxNodeAnalysisContext context,
        ExpressionSyntax expression,
        System.Collections.Generic.HashSet<string> eventNames)
    {
        // Handle array creation: new[] { "event1", "event2" } or new string[] { "event1", "event2" }
        if (expression is ImplicitArrayCreationExpressionSyntax implicitArray)
        {
            return ExtractStringLiterals(context, implicitArray.Initializer.Expressions, eventNames);
        }

        if (expression is ArrayCreationExpressionSyntax arrayCreation && arrayCreation.Initializer != null)
        {
            return ExtractStringLiterals(context, arrayCreation.Initializer.Expressions, eventNames);
        }

        if (expression is CollectionExpressionSyntax collectionExpression)
        {
            // Handle C# 12 collection expressions: ["event1", "event2"]
            foreach (CollectionElementSyntax element in collectionExpression.Elements)
            {
                // A spread element ([..events]) contributes a set of names that is not written out
                // here, so the subscription set cannot be determined.
                if (element is not ExpressionElementSyntax expressionElement)
                {
                    return false;
                }

                if (!ExtractStringLiteral(context, expressionElement.Expression, eventNames))
                {
                    return false;
                }
            }

            return true;
        }

        // Not an array: either one event name, for SubscribeCommandParameters(string eventName, params string[] ...),
        // which is a string literal, a constant, or an ObservableEvent.EventName access; or an
        // events list held in a variable, which ExtractStringLiteral reports as unknowable.
        return ExtractStringLiteral(context, expression, eventNames);
    }

    private static bool ExtractStringLiterals(
        SyntaxNodeAnalysisContext context,
        SeparatedSyntaxList<ExpressionSyntax> expressions,
        System.Collections.Generic.HashSet<string> eventNames)
    {
        foreach (ExpressionSyntax item in expressions)
        {
            if (!ExtractStringLiteral(context, item, eventNames))
            {
                return false;
            }
        }

        return true;
    }

    private static bool ExtractStringLiteral(
        SyntaxNodeAnalysisContext context,
        ExpressionSyntax expression,
        System.Collections.Generic.HashSet<string> eventNames)
    {
        Optional<object?> constantValue = context.SemanticModel.GetConstantValue(expression);
        if (constantValue.HasValue && constantValue.Value is string eventName)
        {
            eventNames.Add(eventName);
            return true;
        }

        // Handle .EventName property access: driver.Module.Event.EventName (as recommended by BIDI015).
        // GetConstantValue cannot resolve property accesses, so we extract the event name from
        // the [ObservableEventName] attribute on the ObservableEvent property instead.
        if (expression is MemberAccessExpressionSyntax memberAccess &&
            memberAccess.Name.Identifier.ValueText == "EventName")
        {
            string? resolvedName = GetEventNameFromProperty(context, memberAccess.Expression);
            if (resolvedName != null)
            {
                eventNames.Add(resolvedName);
                return true;
            }
        }

        // The name is not determinable at this call site — an events list held in a variable, a
        // non-constant element, or an unresolvable EventName access. The caller must treat the whole
        // subscription set as unknowable: a warning about a missing subscription has to prefer a
        // false negative over reporting an event that is in fact subscribed.
        return false;
    }

    private static bool IsModuleType(ITypeSymbol type)
    {
        return AnalyzerSymbolHelpers.IsLibraryModuleType(type);
    }

    private static bool IsSessionModule(INamedTypeSymbol type)
    {
        // Require the type to be declared in the WebDriverBiDi namespace so a user's own type named
        // SessionModule in another namespace is not treated as the library's session module.
        return type.Name == "SessionModule" && AnalyzerSymbolHelpers.IsInWebDriverBiDiNamespace(type);
    }
}
