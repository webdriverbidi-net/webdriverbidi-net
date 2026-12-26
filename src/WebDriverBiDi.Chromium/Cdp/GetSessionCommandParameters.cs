// <copyright file="GetSessionCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Cdp;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the goog:cdp.getSession command.
/// </summary>
public class GetSessionCommandParameters : CommandParameters<GetSessionCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GetSessionCommandParameters"/> class.
    /// </summary>
    /// <param name="browsingContextId">The ID of the browsing context whose CDP session to get.</param>
    public GetSessionCommandParameters(string browsingContextId)
    {
        this.BrowsingContextId = browsingContextId;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "goog:cdp.getSession";

    /// <summary>
    /// Gets or sets the ID of the browsing context whose CDP session to get.
    /// </summary>
    [JsonPropertyName("context")]
    public string BrowsingContextId { get; set; }
}
