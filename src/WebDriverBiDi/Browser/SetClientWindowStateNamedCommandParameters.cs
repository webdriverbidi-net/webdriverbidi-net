// <copyright file="SetClientWindowStateNamedCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Browser;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the browser.setClientWindowState command that put the client window in a named state,
/// such as maximized.
/// </summary>
public class SetClientWindowStateNamedCommandParameters : SetClientWindowStateCommandParameters
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetClientWindowStateNamedCommandParameters"/> class.
    /// </summary>
    /// <param name="clientWindowId">The ID of the client window for which to set the state.</param>
    /// <param name="state">The state in which to put the client window.</param>
    public SetClientWindowStateNamedCommandParameters(string clientWindowId, ClientWindowNamedState state)
        : base(clientWindowId)
    {
        this.State = state;
    }

    /// <summary>
    /// Gets or sets the state in which to put the client window.
    /// </summary>
    [JsonPropertyName("state")]
    public ClientWindowNamedState State { get; set; }
}
