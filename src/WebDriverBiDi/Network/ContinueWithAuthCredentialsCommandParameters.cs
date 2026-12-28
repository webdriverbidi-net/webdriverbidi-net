// <copyright file="ContinueWithAuthCredentialsCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Network;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the network.continueWithAuth command that continue the request with credentials.
/// </summary>
public class ContinueWithAuthCredentialsCommandParameters : ContinueWithAuthCommandParameters
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ContinueWithAuthCredentialsCommandParameters"/> class.
    /// </summary>
    /// <param name="requestId">The ID of the request to continue.</param>
    /// <param name="credentials">The credentials with which to continue the request.</param>
    public ContinueWithAuthCredentialsCommandParameters(string requestId, AuthCredentials credentials)
        : base(requestId)
    {
        this.Credentials = credentials;
    }

    /// <summary>
    /// Gets the action with which to continue the request, which is always "provideCredentials".
    /// </summary>
    [JsonPropertyName("action")]
    public string Action => "provideCredentials";

    /// <summary>
    /// Gets or sets the credentials with which to continue the request.
    /// </summary>
    [JsonPropertyName("credentials")]
    public AuthCredentials Credentials { get; set; }
}
