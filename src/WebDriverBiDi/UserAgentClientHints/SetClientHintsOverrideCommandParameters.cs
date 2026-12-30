// <copyright file="SetClientHintsOverrideCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.UserAgentClientHints;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the userAgentClientHints.setClientHintsOverride command.
/// </summary>
public class SetClientHintsOverrideCommandParameters : CommandParameters<SetClientHintsOverrideCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetClientHintsOverrideCommandParameters"/> class.
    /// </summary>
    public SetClientHintsOverrideCommandParameters()
    {
    }

    /// <summary>
    /// Gets a pre-initialized instance of <see cref="SetClientHintsOverrideCommandParameters"/>
    /// with the <see cref="ClientHints"/> property set to <see langword="null"/> to clear the client hints override at whichever scope the instance
    /// targets; the remote end keeps the override of each scope separately, so one set at another scope stays in effect. Returns a new instance on each access to allow for modification of
    /// the properties without affecting other uses. Functionally equivalent to using the parameterless
    /// constructor, but provided as a named property to make the intent of clearing the override more
    /// explicit in code that uses this property.
    /// </summary>
    public static SetClientHintsOverrideCommandParameters ResetClientHintsOverride => new();

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "userAgentClientHints.setClientHintsOverride";

    /// <summary>
    /// Gets or sets the client hints to override. When <see langword="null"/>, clears the override.
    /// </summary>
    [JsonPropertyName("clientHints")]
    public ClientHintsMetadata? ClientHints { get; set; }

    /// <summary>
    /// Gets the browsing contexts for which to set the client hints override.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The protocol requires this property, when present, to contain at least one entry.
    /// An empty list therefore means "not specified": the property is omitted from the JSON
    /// payload entirely, and an empty array is never sent. Add entries to the list to scope
    /// the command.
    /// </para>
    /// <para>
    /// Each ID must be that of a top-level browsing context. The remote end rejects any other with an
    /// <c>invalid argument</c> error.
    /// </para>
    /// <para>
    /// The two scopes are mutually exclusive: a command that names both browsing contexts and user contexts is
    /// rejected by the remote end with an <c>invalid argument</c> error. Scope the command one way or the other.
    /// </para>
    /// </remarks>
    [JsonIgnore]
    public List<string> BrowsingContextIds { get; } = [];

    /// <summary>
    /// Gets the user contexts for which to set the client hints override.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The protocol requires this property, when present, to contain at least one entry.
    /// An empty list therefore means "not specified": the property is omitted from the JSON
    /// payload entirely, and an empty array is never sent. Add entries to the list to scope
    /// the command.
    /// </para>
    /// <para>
    /// The two scopes are mutually exclusive: a command that names both browsing contexts and user contexts is
    /// rejected by the remote end with an <c>invalid argument</c> error. Scope the command one way or the other.
    /// </para>
    /// </remarks>
    [JsonIgnore]
    public List<string> UserContextIds { get; } = [];

    /// <summary>
    /// Gets the browsing contexts for which to set the client hints override, for serialization purposes.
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
    /// Gets the user contexts for which to set the client hints override, for serialization purposes.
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
