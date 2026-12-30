// <copyright file="StartOptionsCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Profiler;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Provides parameters for the moz:profiler.start command that start the profiler with explicit options.
/// </summary>
public class StartOptionsCommandParameters : StartCommandParameters
{
    /// <summary>
    /// Initializes a new instance of the <see cref="StartOptionsCommandParameters"/> class.
    /// </summary>
    /// <param name="entryCount">The number of entries to keep in the profiler's buffer.</param>
    /// <param name="samplingInterval">The interval between samples, in milliseconds. It can be a fraction, such as 0.5.</param>
    public StartOptionsCommandParameters(ulong entryCount, double samplingInterval)
    {
        this.EntryCount = entryCount;
        this.SamplingInterval = samplingInterval;
    }

    /// <summary>
    /// Gets or sets the number of entries to keep in the profiler's buffer.
    /// </summary>
    [JsonPropertyName("entries")]
    public ulong EntryCount { get; set; }

    /// <summary>
    /// Gets or sets the interval between samples, in milliseconds. It can be a fraction, such as 0.5.
    /// </summary>
    [JsonPropertyName("interval")]
    [JsonConverter(typeof(FixedDoubleJsonConverter))]
    public double SamplingInterval { get; set; }

    /// <summary>
    /// Gets the names of the profiler features to enable, such as <c>js</c>. The protocol requires the list, so it is sent even when it is empty.
    /// </summary>
    [JsonPropertyName("features")]
    public List<string> Features { get; } = [];

    /// <summary>
    /// Gets the names of the threads to record, such as <c>GeckoMain</c>. The protocol requires the list, so it is sent even when it is empty.
    /// </summary>
    [JsonPropertyName("threads")]
    public List<string> Threads { get; } = [];
}
