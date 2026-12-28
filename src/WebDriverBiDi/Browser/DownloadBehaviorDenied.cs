// <copyright file="DownloadBehaviorDenied.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Browser;

using System.Text.Json.Serialization;

/// <summary>
/// Class describing the settings for denying download in the browser.
/// </summary>
public class DownloadBehaviorDenied : DownloadBehavior
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DownloadBehaviorDenied"/> class.
    /// </summary>
    public DownloadBehaviorDenied()
    {
    }

    /// <summary>
    /// Gets the type of download behavior, allowed or denied.
    /// </summary>
    [JsonPropertyName("type")]
    public override string Type => "denied";
}
