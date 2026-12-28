// <copyright file="UserPromptHandlerResult.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Session;

using System.Text.Json.Serialization;

/// <summary>
/// Describes a set of settings for handling user prompts during test execution.
/// </summary>
public record UserPromptHandlerResult
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UserPromptHandlerResult"/> class.
    /// </summary>
    [JsonConstructor]
    internal UserPromptHandlerResult()
    {
    }

    /// <summary>
    /// Gets the type of prompt handler for user prompts for which a handler type has not been explicitly set.
    /// </summary>
    [JsonPropertyName("default")]
    [JsonInclude]
    public UserPromptHandlerType? Default { get; internal set; }

    /// <summary>
    /// Gets the type of prompt handler for alert user prompts.
    /// </summary>
    [JsonPropertyName("alert")]
    [JsonInclude]
    public UserPromptHandlerType? Alert { get; internal set; }

    /// <summary>
    /// Gets the type of prompt handler for confirm user prompts.
    /// </summary>
    [JsonPropertyName("confirm")]
    [JsonInclude]
    public UserPromptHandlerType? Confirm { get; internal set; }

    /// <summary>
    /// Gets the type of prompt handler for prompt user prompts.
    /// </summary>
    [JsonPropertyName("prompt")]
    [JsonInclude]
    public UserPromptHandlerType? Prompt { get; internal set; }

    /// <summary>
    /// Gets the type of prompt handler for beforeUnload user prompts.
    /// </summary>
    [JsonPropertyName("beforeUnload")]
    [JsonInclude]
    public UserPromptHandlerType? BeforeUnload { get; internal set; }

    /// <summary>
    /// Gets the type of prompt handler for file user prompts.
    /// </summary>
    [JsonPropertyName("file")]
    [JsonInclude]
    public UserPromptHandlerType? File { get; internal set; }
}
