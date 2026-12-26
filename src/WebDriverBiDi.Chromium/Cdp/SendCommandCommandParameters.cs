// <copyright file="SendCommandCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Cdp;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the goog:cdp.sendCommand command.
/// </summary>
public class SendCommandCommandParameters : CommandParameters<SendCommandCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SendCommandCommandParameters"/> class.
    /// </summary>
    /// <param name="cdpMethodName">The name of the CDP method to call, such as <c>Browser.getVersion</c>.</param>
    public SendCommandCommandParameters(string cdpMethodName)
    {
        this.CdpMethodName = cdpMethodName;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "goog:cdp.sendCommand";

    /// <summary>
    /// Gets or sets the name of the CDP method to call, such as <c>Browser.getVersion</c>.
    /// </summary>
    [JsonPropertyName("method")]
    public string CdpMethodName { get; set; }

    /// <summary>
    /// Gets the parameters of the CDP method.
    /// </summary>
    /// <remarks>
    /// An empty dictionary is omitted from the JSON payload. The values follow the same serialization rules as
    /// those of <see cref="CommandParameters.AdditionalData"/>, including under trimming and native AOT.
    /// </remarks>
    [JsonIgnore]
    public Dictionary<string, object?> CdpParameters { get; } = [];

    /// <summary>
    /// Gets or sets the ID of the CDP session to which to send the command. When omitted, the command is sent to
    /// the browser rather than to a page.
    /// </summary>
    [JsonPropertyName("session")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SessionId { get; set; }

    /// <summary>
    /// Gets the parameters of the CDP method for serialization purposes.
    /// </summary>
    [JsonPropertyName("params")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonInclude]
    internal Dictionary<string, object?>? SerializableCdpParameters
    {
        get
        {
            if (this.CdpParameters.Count == 0)
            {
                return null;
            }

            return this.CdpParameters;
        }
    }
}
