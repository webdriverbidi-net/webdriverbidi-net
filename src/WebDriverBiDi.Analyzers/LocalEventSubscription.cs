// <copyright file="LocalEventSubscription.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Analyzers;

using Microsoft.CodeAnalysis.CSharp.Syntax;

/// <summary>
/// A local subscription to a module's observable event.
/// </summary>
internal sealed class LocalEventSubscription
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LocalEventSubscription"/> class.
    /// </summary>
    /// <param name="invocation">The subscribing call.</param>
    /// <param name="eventName">The event's protocol name.</param>
    /// <param name="methodName">The name of the subscribing method.</param>
    /// <param name="eventExpression">The expression that reads the event.</param>
    /// <param name="driverExpression">The expression the event's module is read from.</param>
    public LocalEventSubscription(InvocationExpressionSyntax invocation, string eventName, string methodName, ExpressionSyntax eventExpression, ExpressionSyntax driverExpression)
    {
        this.EventExpression = eventExpression;
        this.Invocation = invocation;
        this.EventName = eventName;
        this.MethodName = methodName;
        this.DriverExpression = driverExpression;
    }

    /// <summary>
    /// Gets the subscribing call.
    /// </summary>
    public InvocationExpressionSyntax Invocation { get; }

    /// <summary>
    /// Gets the event's protocol name.
    /// </summary>
    public string EventName { get; }

    /// <summary>
    /// Gets the name of the subscribing method.
    /// </summary>
    public string MethodName { get; }

    /// <summary>
    /// Gets the expression that reads the event.
    /// </summary>
    public ExpressionSyntax EventExpression { get; }

    /// <summary>
    /// Gets the expression the event's module is read from.
    /// </summary>
    public ExpressionSyntax DriverExpression { get; }
}
