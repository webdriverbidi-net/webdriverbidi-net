// <copyright file="BrowsingContextScope.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.BrowsingContext;

/// <summary>
/// Enumeration of the kinds of browsing contexts in Firefox.
/// </summary>
public enum BrowsingContextScope
{
    /// <summary>
    /// A window of the browser itself, such as one that holds its toolbars.
    /// </summary>
    Chrome,

    /// <summary>
    /// A context that shows a page.
    /// </summary>
    Content,
}
