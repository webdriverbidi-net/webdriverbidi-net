// <copyright file="HandleRequestDevicePromptCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Bluetooth;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the bluetooth.handleRequestDevicePrompt command.
/// </summary>
public class HandleRequestDevicePromptCommandParameters : CommandParameters<HandleRequestDevicePromptCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HandleRequestDevicePromptCommandParameters"/> class.
    /// </summary>
    /// <param name="browsingContextId">The browsing context ID for which to handle the prompt.</param>
    /// <param name="promptId">The ID of the prompt to handle.</param>
    protected HandleRequestDevicePromptCommandParameters(string browsingContextId, string promptId)
    {
        this.BrowsingContextId = browsingContextId;
        this.PromptId = promptId;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "bluetooth.handleRequestDevicePrompt";

    /// <summary>
    /// Gets or sets the ID of the browsing context for which to handle the prompt.
    /// </summary>
    [JsonPropertyName("context")]
    public string BrowsingContextId { get; set; }

    /// <summary>
    /// Gets or sets the ID of the prompt to handle.
    /// </summary>
    [JsonPropertyName("prompt")]
    public string PromptId { get; set; }
}
