// <copyright file="StartCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the moz:profiler.start command. Use <see cref="StartPresetCommandParameters"/> to start
/// with a preset, or <see cref="StartOptionsCommandParameters"/> to give every option.
/// </summary>
public class StartCommandParameters : CommandParameters<StartCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StartCommandParameters"/> class.
    /// </summary>
    protected StartCommandParameters()
    {
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "moz:profiler.start";

    /// <summary>
    /// Gets or sets the ID of the top-level browsing context to mark as the active tab in the profile.
    /// </summary>
    /// <remarks>
    /// This does not restrict the recording to the tab; the profiler always records the whole browser.
    /// </remarks>
    [JsonPropertyName("activeContext")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ActiveBrowsingContextId { get; set; }
}
