// <copyright file="CookieFieldValues.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Network;

/// <summary>
/// Converts the values of Chromium's cookie fields to and from the values the protocol uses.
/// </summary>
internal static class CookieFieldValues
{
    /// <summary>
    /// Gets the partition key that a protocol value holds, or <see langword="null"/> if it holds none.
    /// </summary>
    /// <param name="value">The protocol value.</param>
    /// <returns>The partition key.</returns>
    public static CookiePartitionKey? ParsePartitionKey(object? value)
    {
        if (value is IReadOnlyDictionary<string, object?> members
            && AdditionalDataValues.Get(members, "topLevelSite") is string topLevelSite
            && AdditionalDataValues.Get(members, "hasCrossSiteAncestor") is bool hasCrossSiteAncestor)
        {
            return new CookiePartitionKey(topLevelSite, hasCrossSiteAncestor);
        }

        return null;
    }

    /// <summary>
    /// Gets the protocol value of a partition key.
    /// </summary>
    /// <param name="value">The partition key.</param>
    /// <returns>The protocol value.</returns>
    public static Dictionary<string, object?>? FormatPartitionKey(CookiePartitionKey? value)
    {
        if (value is null)
        {
            return null;
        }

        return new Dictionary<string, object?>
        {
            ["topLevelSite"] = value.TopLevelSite,
            ["hasCrossSiteAncestor"] = value.HasCrossSiteAncestor,
        };
    }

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
