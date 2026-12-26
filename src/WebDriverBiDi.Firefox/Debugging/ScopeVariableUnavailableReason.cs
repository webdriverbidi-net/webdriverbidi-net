// <copyright file="ScopeVariableUnavailableReason.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

/// <summary>
/// Enumeration of the reasons that the debugger cannot give the value of a variable.
/// </summary>
public enum ScopeVariableUnavailableReason
{
    /// <summary>
    /// The variable is the <c>arguments</c> object of a function, which was not created.
    /// </summary>
    MissingArguments,

    /// <summary>
    /// The JavaScript engine optimized the variable out.
    /// </summary>
    OptimizedOut,

    /// <summary>
    /// The script has not yet reached the declaration of the variable.
    /// </summary>
    Uninitialized,
}
