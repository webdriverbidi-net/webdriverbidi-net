// <copyright file="GetSessionCommandResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Cdp;

using System.Text.Json.Serialization;

/// <summary>
/// Result for getting the CDP session of a browsing context using the goog:cdp.getSession command.
/// </summary>
public record GetSessionCommandResult : CommandResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GetSessionCommandResult"/> class.
    /// </summary>
    [JsonConstructor]
    internal GetSessionCommandResult()
    {
    }

    /// <summary>
    /// Gets the ID of the CDP session, or <see langword="null"/> if the browser reported none.
    /// </summary>
    [JsonPropertyName("session")]
    [JsonInclude]
    public string? SessionId { get; internal set; }
}
