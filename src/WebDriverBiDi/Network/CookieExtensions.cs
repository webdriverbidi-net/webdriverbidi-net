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
    /// <remarks>
    /// The header always names the cookie's domain, and a <see cref="Cookie"/> does not say whether it was set
    /// with one. A cookie that was sent only to the host that set it is therefore also sent to that host's
    /// subdomains once it is set from the header. Set <see cref="SetCookieHeader.Domain"/> to
    /// <see langword="null"/> to keep it to the host.
    /// </remarks>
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
