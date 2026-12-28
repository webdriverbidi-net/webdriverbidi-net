// <copyright file="ContinueWithAuthNoCredentialsCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Network;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the network.continueWithAuth command that continue the request without credentials.
/// </summary>
public class ContinueWithAuthNoCredentialsCommandParameters : ContinueWithAuthCommandParameters
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ContinueWithAuthNoCredentialsCommandParameters"/> class.
    /// </summary>
    /// <param name="requestId">The ID of the request to continue.</param>
    /// <param name="action">The action with which to continue the request.</param>
    public ContinueWithAuthNoCredentialsCommandParameters(string requestId, ContinueWithAuthNoCredentialsAction action)
        : base(requestId)
    {
        this.Action = action;
    }

    /// <summary>
    /// Gets or sets the action with which to continue the request.
    /// </summary>
    [JsonPropertyName("action")]
    public ContinueWithAuthNoCredentialsAction Action { get; set; }
}
