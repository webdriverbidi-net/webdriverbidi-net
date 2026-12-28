// <copyright file="DownloadBehavior.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Browser;

using System.Text.Json.Serialization;

/// <summary>
/// Class describing the download behavior, allowed or denied, to be used for the browser.
/// </summary>
[JsonDerivedType(typeof(DownloadBehaviorAllowed))]
[JsonDerivedType(typeof(DownloadBehaviorDenied))]
public abstract class DownloadBehavior
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DownloadBehavior"/> class.
    /// </summary>
    protected DownloadBehavior()
    {
    }

    /// <summary>
    /// Gets the type of download behavior, allowed or denied.
    /// </summary>
    [JsonPropertyName("type")]
    public abstract string Type { get; }
}
