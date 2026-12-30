// <copyright file="ActivateCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.BrowsingContext;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the browsingContext.activate command.
/// </summary>
public class ActivateCommandParameters : CommandParameters<ActivateCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ActivateCommandParameters"/> class.
    /// </summary>
    /// <param name="browsingContextId">The ID of the browsing context to activate.</param>
    public ActivateCommandParameters(string browsingContextId)
    {
        this.BrowsingContextId = browsingContextId;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "browsingContext.activate";

    /// <summary>
    /// Gets or sets the ID of the browsing context to activate.
    /// </summary>
    /// <remarks>
    /// The ID must be that of a top-level browsing context. The remote end rejects any other with an
    /// <c>invalid argument</c> error.
    /// </remarks>
    [JsonPropertyName("context")]
    public string BrowsingContextId { get; set; }
}
