// <copyright file="CookiePartitionKey.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Network;

/// <summary>
/// The key of the partition that holds a partitioned cookie, one set with the <c>Partitioned</c> attribute.
/// </summary>
public sealed record CookiePartitionKey
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CookiePartitionKey"/> class.
    /// </summary>
    /// <param name="topLevelSite">The site of the top-level page, without a port, such as <c>https://example.com</c>.</param>
    /// <param name="hasCrossSiteAncestor">A value indicating whether the cookie belongs to a frame with an ancestor of another site.</param>
    public CookiePartitionKey(string topLevelSite, bool hasCrossSiteAncestor)
    {
        this.TopLevelSite = topLevelSite;
        this.HasCrossSiteAncestor = hasCrossSiteAncestor;
    }

    /// <summary>
    /// Gets the site of the top-level page.
    /// </summary>
    public string TopLevelSite { get; }

    /// <summary>
    /// Gets a value indicating whether the cookie belongs to a frame with an ancestor of another site.
    /// </summary>
    public bool HasCrossSiteAncestor { get; }
}
