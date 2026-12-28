// <copyright file="CookieExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Network;

/// <summary>
/// Extension methods for <see cref="Cookie"/>.
/// </summary>
public static class CookieExtensions
{
    /// <summary>
    /// Converts a cookie to a <see cref="SetCookieHeader"/>.
    /// </summary>
    /// <param name="cookie">The cookie to convert.</param>
    /// <returns>The <see cref="SetCookieHeader"/> representing the cookie.</returns>
    public static SetCookieHeader ToSetCookieHeader(this Cookie cookie)
    {
        return new SetCookieHeader(cookie.Name, cookie.Value)
        {
            Domain = cookie.Domain,
            Path = cookie.Path,
            HttpOnly = cookie.HttpOnly,
            Secure = cookie.Secure,
            SameSite = cookie.SameSite,
            Expires = cookie.Expires,
        };
    }
}
