// <copyright file="SetScriptingEnabledCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Emulation;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the emulation.setScriptingEnabled command.
/// </summary>
/// <remarks>
/// Unlike most emulation commands, this one has no global form: the specification requires the command to
/// name a scope, so a call that leaves both <see cref="BrowsingContextIds"/> and <see cref="UserContextIds"/> empty is
/// rejected with <see cref="ErrorCode.InvalidArgument"/>. Add at least one browsing context or user context
/// before executing the command. <c>emulation.setNetworkConditions</c>, by contrast, does accept an
/// unscoped call, and applies the network conditions it was given as the session-wide default,
/// applied to every context that has no per-context or per-user-context override; this command has no
/// such default.
/// </remarks>
public class SetScriptingEnabledCommandParameters : CommandParameters<SetScriptingEnabledCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetScriptingEnabledCommandParameters"/> class.
    /// </summary>
    public SetScriptingEnabledCommandParameters()
    {
    }

    /// <summary>
    /// Gets a pre-initialized instance of <see cref="SetScriptingEnabledCommandParameters"/>
    /// with the <see cref="IsScriptingEnabled"/> property set to <see langword="null"/> to
    /// clear the scripting enabled override at whichever scope the instance
    /// targets; the remote end keeps the override of each scope separately, so one set at another scope stays in effect. Returns a new instance on each access
    /// to allow for modification of the properties without affecting other uses. Functionally equivalent
    /// to using the parameterless constructor, but provided as a named property to make the intent
    /// of clearing the override more explicit in code that uses this property.
    /// </summary>
    public static SetScriptingEnabledCommandParameters ResetScriptingEnabled => new();

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "emulation.setScriptingEnabled";

    /// <summary>
    /// Gets or sets a value indicating whether scripting is enabled or disabled for the specified contexts.
    /// Note carefully that only emulation of disabled JavaScript is supported.
    /// </summary>
    /// <remarks>
    /// The protocol only supports disabling scripting: the valid values are <see langword="false"/> to disable
    /// scripting, or <see langword="null"/> to clear the override. Sending <see langword="true"/> is not defined
    /// by the protocol, and the remote end is expected to reject it.
    /// </remarks>
    [JsonPropertyName("enabled")]
    public bool? IsScriptingEnabled { get; set; }

    /// <summary>
    /// Gets the browsing contexts for which to set whether scripting is enabled.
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
    /// Gets the user contexts for which to set whether scripting is enabled.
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
    /// Gets the browsing contexts for which to set whether scripting is enabled, for serialization purposes.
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
    /// Gets the user contexts for which to set whether scripting is enabled, for serialization purposes.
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
