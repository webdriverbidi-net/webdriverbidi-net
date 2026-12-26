// <copyright file="StartPresetCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the moz:profiler.start command that start the profiler with a preset.
/// </summary>
public class StartPresetCommandParameters : StartCommandParameters
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StartPresetCommandParameters"/> class.
    /// </summary>
    /// <param name="preset">The name of the preset, such as <c>web-developer</c>.</param>
    public StartPresetCommandParameters(string preset)
    {
        this.Preset = preset;
    }

    /// <summary>
    /// Gets or sets the name of the preset, such as <c>web-developer</c>.
    /// </summary>
    [JsonPropertyName("preset")]
    public string Preset { get; set; }
}
