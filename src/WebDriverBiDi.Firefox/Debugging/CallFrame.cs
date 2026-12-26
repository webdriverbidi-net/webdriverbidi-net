// <copyright file="CallFrame.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// A call frame of a script paused by the debugger.
/// </summary>
public record CallFrame
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CallFrame"/> class.
    /// </summary>
    [JsonConstructor]
    internal CallFrame()
    {
    }

    /// <summary>
    /// Gets the ID of the call frame.
    /// </summary>
    [JsonPropertyName("callFrameId")]
    [JsonRequired]
    [JsonInclude]
    public string CallFrameId { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the name of the function.
    /// </summary>
    [JsonPropertyName("functionName")]
    [JsonRequired]
    [JsonInclude]
    public string FunctionName { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the location at which the call frame is paused.
    /// </summary>
    [JsonPropertyName("location")]
    [JsonRequired]
    [JsonInclude]
    public CallFrameLocation Location { get; internal set; } = new();

    /// <summary>
    /// Gets the read-only list of scopes visible in the call frame, starting with the innermost.
    /// </summary>
    [JsonIgnore]
    public IList<CallFrameScope> ScopeChain => this.SerializableScopeChain.AsReadOnly();

    /// <summary>
    /// Gets or sets the list of scopes visible in the call frame, starting with the innermost for serialization purposes.
    /// </summary>
    [JsonPropertyName("scopeChain")]
    [JsonRequired]
    [JsonInclude]
    [JsonConverter(typeof(NonNullElementListJsonConverter<CallFrameScope>))]
    internal List<CallFrameScope> SerializableScopeChain { get; set; } = [];
}
