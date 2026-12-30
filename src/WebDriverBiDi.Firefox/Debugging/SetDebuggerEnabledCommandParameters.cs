// <copyright file="SetDebuggerEnabledCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.Debugging;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the moz:debugging.setDebuggerEnabled command.
/// </summary>
/// <remarks>
/// Setting neither <see cref="BrowsingContextIds"/> nor <see cref="UserContextIds"/> applies the setting to the whole session.
/// </remarks>
public class SetDebuggerEnabledCommandParameters : CommandParameters<SetDebuggerEnabledCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetDebuggerEnabledCommandParameters"/> class.
    /// </summary>
    public SetDebuggerEnabledCommandParameters()
    {
    }

    /// <summary>
    /// Gets a new instance of <see cref="SetDebuggerEnabledCommandParameters"/> whose <see cref="IsDebuggerEnabled"/>
    /// property is <see langword="null"/>, which clears an earlier setting at the scope the instance names. A setting
    /// made at another scope stays in effect, so add the same <see cref="BrowsingContextIds"/> or
    /// <see cref="UserContextIds"/> that enabled the debugger. It is equivalent to the constructor, and makes the intent
    /// explicit.
    /// </summary>
    public static SetDebuggerEnabledCommandParameters ResetDebuggerEnabled => new();

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "moz:debugging.setDebuggerEnabled";

    /// <summary>
    /// Gets or sets a value indicating whether the debugger is enabled.
    /// </summary>
    /// <remarks>
    /// Firefox accepts <see langword="true"/> to enable the debugger, and <see langword="null"/> to clear an earlier
    /// setting made at the same scope. It rejects <see langword="false"/>.
    /// </remarks>
    [JsonPropertyName("enabled")]
    public bool? IsDebuggerEnabled { get; set; }

    /// <summary>
    /// Gets the top-level browsing contexts for which to set whether the debugger is enabled.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Firefox rejects an empty list, so an empty list is omitted from the JSON payload.
    /// </para>
    /// <para>
    /// The two scopes are mutually exclusive: Firefox rejects a command that names both browsing contexts and user
    /// contexts. Scope the command one way or the other.
    /// </para>
    /// </remarks>
    [JsonIgnore]
    public List<string> BrowsingContextIds { get; } = [];

    /// <summary>
    /// Gets the user contexts for which to set whether the debugger is enabled.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Firefox rejects an empty list, so an empty list is omitted from the JSON payload.
    /// </para>
    /// <para>
    /// The two scopes are mutually exclusive: Firefox rejects a command that names both browsing contexts and user
    /// contexts. Scope the command one way or the other.
    /// </para>
    /// </remarks>
    [JsonIgnore]
    public List<string> UserContextIds { get; } = [];

    /// <summary>
    /// Gets the top-level browsing contexts for which to set whether the debugger is enabled, for serialization purposes.
    /// </summary>
    [JsonPropertyName("contexts")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonInclude]
    internal List<string>? SerializableBrowsingContextIds
    {
        get
        {
            if (this.BrowsingContextIds.Count == 0)
            {
                return null;
            }

            return this.BrowsingContextIds;
        }
    }

    /// <summary>
    /// Gets the user contexts for which to set whether the debugger is enabled, for serialization purposes.
    /// </summary>
    [JsonPropertyName("userContexts")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonInclude]
    internal List<string>? SerializableUserContextIds
    {
        get
        {
            if (this.UserContextIds.Count == 0)
            {
                return null;
            }

            return this.UserContextIds;
        }
    }
}
