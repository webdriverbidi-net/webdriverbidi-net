// <copyright file="StopCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the moz:profiler.stop command.
/// </summary>
public class StopCommandParameters : CommandParameters<StopCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StopCommandParameters"/> class.
    /// </summary>
    public StopCommandParameters()
    {
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "moz:profiler.stop";

    /// <summary>
    /// Gets or sets a value indicating whether to discard the recording. When <see langword="null"/> or
    /// <see langword="false"/>, Firefox saves it to a file in its downloads directory.
    /// </summary>
    [JsonPropertyName("discard")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? DiscardRecording { get; set; }
}
