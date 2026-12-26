// <copyright file="CookiePriority.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Network;

/// <summary>
/// Enumeration of the priorities of a cookie, which decide which cookies a full cookie store removes first.
/// </summary>
public enum CookiePriority
{
    /// <summary>
    /// The cookie is removed first.
    /// </summary>
    Low,

    /// <summary>
    /// The cookie has the default priority.
    /// </summary>
    Medium,

    /// <summary>
    /// The cookie is removed last.
    /// </summary>
    High,
}
