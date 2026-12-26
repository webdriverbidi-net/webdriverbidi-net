// <copyright file="BrowsingContextScopeValues.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.BrowsingContext;

/// <summary>
/// Converts <see cref="BrowsingContextScope"/> values to and from the values the protocol uses.
/// </summary>
internal static class BrowsingContextScopeValues
{
    /// <summary>
    /// Gets the scope that a protocol value names, or <see langword="null"/> if it names none.
    /// </summary>
    /// <param name="value">The protocol value.</param>
    /// <returns>The scope.</returns>
    public static BrowsingContextScope? Parse(object? value)
    {
        return value switch
        {
            "chrome" => BrowsingContextScope.Chrome,
            "content" => BrowsingContextScope.Content,
            _ => null,
        };
    }
}
