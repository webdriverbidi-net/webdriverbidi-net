// <copyright file="SetScreenSettingsOverrideCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Emulation;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the emulation.setScreenSettingsOverride command.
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
public class SetScreenSettingsOverrideCommandParameters : CommandParameters<SetScreenSettingsOverrideCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetScreenSettingsOverrideCommandParameters"/> class.
    /// </summary>
    public SetScreenSettingsOverrideCommandParameters()
    {
    }

    /// <summary>
    /// Gets a pre-initialized instance of <see cref="SetScreenSettingsOverrideCommandParameters"/>
    /// with the <see cref="ScreenArea"/> property set to <see langword="null"/> to clear the screen settings override at whichever scope the instance
    /// targets; the remote end keeps the override of each scope separately, so one set at another scope stays in effect. Returns a new instance on each access to allow for modification of
    /// the properties without affecting other uses. Functionally equivalent to using the parameterless
    /// constructor, but provided as a named property to make the intent of clearing the override more
    /// explicit in code that uses this property.
    /// </summary>
    public static SetScreenSettingsOverrideCommandParameters ResetScreenSettingsOverride => new();

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "emulation.setScreenSettingsOverride";

    /// <summary>
    /// Gets or sets the area of the screen to emulate.
    /// When <see langword="null"/>, clears the override.
    /// </summary>
    [JsonPropertyName("screenArea")]
    public ScreenArea? ScreenArea { get; set; }

    /// <summary>
    /// Gets the browsing contexts for which to set the screen settings override.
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
    /// Gets the user contexts for which to set the screen settings override.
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
    /// Gets the browsing contexts for which to set the screen settings override, for serialization purposes.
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
    /// Gets the user contexts for which to set the screen settings override, for serialization purposes.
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
