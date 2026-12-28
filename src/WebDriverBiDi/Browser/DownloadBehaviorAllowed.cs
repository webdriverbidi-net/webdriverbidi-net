// <copyright file="DownloadBehaviorAllowed.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Browser;

using System.Text.Json.Serialization;

/// <summary>
/// Class describing the settings for allowing download in the browser.
/// </summary>
public class DownloadBehaviorAllowed : DownloadBehavior
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DownloadBehaviorAllowed"/> class.
    /// </summary>
    /// <param name="destinationFolder">The destination folder to which to download files.</param>
    public DownloadBehaviorAllowed(string destinationFolder)
    {
        this.DestinationFolder = destinationFolder;
    }

    /// <summary>
    /// Gets the type of download behavior, allowed or denied.
    /// </summary>
    [JsonPropertyName("type")]
    public override string Type => "allowed";

    /// <summary>
    /// Gets or sets the destination folder for downloaded files.
    /// </summary>
    [JsonPropertyName("destinationFolder")]
    public string DestinationFolder { get; set; }
}
