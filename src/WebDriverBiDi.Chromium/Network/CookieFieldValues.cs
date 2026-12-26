// <copyright file="CookieFieldValues.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Network;

/// <summary>
/// Converts the values of Chromium's cookie fields from the values the protocol uses.
/// </summary>
internal static class CookieFieldValues
{
    /// <summary>
    /// Gets the priority that a protocol value names, or <see langword="null"/> if it names none.
    /// </summary>
    /// <param name="value">The protocol value.</param>
    /// <returns>The priority.</returns>
    public static CookiePriority? ParsePriority(object? value)
    {
        return value switch
        {
            "Low" => CookiePriority.Low,
            "Medium" => CookiePriority.Medium,
            "High" => CookiePriority.High,
            _ => null,
        };
    }

    /// <summary>
    /// Gets the source scheme that a protocol value names, or <see langword="null"/> if it names none.
    /// </summary>
    /// <param name="value">The protocol value.</param>
    /// <returns>The source scheme.</returns>
    public static CookieSourceScheme? ParseSourceScheme(object? value)
    {
        return value switch
        {
            "Unset" => CookieSourceScheme.Unset,
            "NonSecure" => CookieSourceScheme.NonSecure,
            "Secure" => CookieSourceScheme.Secure,
            _ => null,
        };
    }
}
