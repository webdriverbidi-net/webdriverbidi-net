// <copyright file="CookieSourceScheme.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Network;

/// <summary>
/// Enumeration of the kinds of URLs that can have set a cookie.
/// </summary>
public enum CookieSourceScheme
{
    /// <summary>
    /// The kind of URL is not known.
    /// </summary>
    Unset,

    /// <summary>
    /// The cookie was set from a URL that is not secure.
    /// </summary>
    NonSecure,

    /// <summary>
    /// The cookie was set from a secure URL.
    /// </summary>
    Secure,
}
