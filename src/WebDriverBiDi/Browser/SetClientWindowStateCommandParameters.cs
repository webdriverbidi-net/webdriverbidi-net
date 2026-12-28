// <copyright file="SetClientWindowStateCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Browser;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the browser.setClientWindowState command.
/// </summary>
public class SetClientWindowStateCommandParameters : CommandParameters<SetClientWindowStateCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetClientWindowStateCommandParameters"/> class.
    /// </summary>
    /// <param name="clientWindowId">The ID of the client window for which to set the state.</param>
    protected SetClientWindowStateCommandParameters(string clientWindowId)
    {
        this.ClientWindowId = clientWindowId;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "browser.setClientWindowState";

    /// <summary>
    /// Gets or sets the ID of the client window for which to set the state.
    /// </summary>
    [JsonPropertyName("clientWindow")]
    public string ClientWindowId { get; set; }
}
