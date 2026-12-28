// <copyright file="MessageEventArgs.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Script;

using System.Text.Json.Serialization;

/// <summary>
/// Object containing event data for the event raised when a script sends a message to the client over a
/// channel. The script may be a preload script or one passed a channel as a <c>script.callFunction</c>
/// argument.
/// </summary>
public record MessageEventArgs : WebDriverBiDiEventArgs
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MessageEventArgs"/> class.
    /// </summary>
    [JsonConstructor]
    public MessageEventArgs()
        : base()
    {
    }

    /// <summary>
    /// Gets the ID of the channel used for this message.
    /// </summary>
    [JsonPropertyName("channel")]
    [JsonInclude]
    [JsonRequired]
    public string ChannelId { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the data for this message.
    /// </summary>
    [JsonPropertyName("data")]
    [JsonInclude]
    [JsonRequired]
    public RemoteValue Data { get; internal set; } = new NullRemoteValue();

    /// <summary>
    /// Gets the source for this message.
    /// </summary>
    [JsonPropertyName("source")]
    [JsonInclude]
    [JsonRequired]
    public Source Source { get; internal set; } = new();
}
