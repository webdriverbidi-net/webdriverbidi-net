// <copyright file="SetTimeZoneOverrideCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Emulation;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the emulation.setTimezoneOverride command.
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
public class SetTimeZoneOverrideCommandParameters : CommandParameters<SetTimeZoneOverrideCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetTimeZoneOverrideCommandParameters"/> class.
    /// </summary>
    public SetTimeZoneOverrideCommandParameters()
    {
    }

    /// <summary>
    /// Gets a pre-initialized instance of <see cref="SetTimeZoneOverrideCommandParameters"/>
    /// with the <see cref="TimeZone"/> property set to <see langword="null"/> to clear the time zone override at whichever scope the instance
    /// targets; a call scoped to user contexts also clears the override of every existing top-level browsing context in those user contexts, while a call scoped to browsing contexts leaves a user context's override in effect. Returns a new instance on each access to allow for modification of the
    /// properties without affecting other uses. Functionally equivalent to using the parameterless
    /// constructor, but provided as a named property to make the intent of clearing the override
    /// more explicit in code that uses this property.
    /// </summary>
    public static SetTimeZoneOverrideCommandParameters ResetTimeZoneOverride => new();

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "emulation.setTimezoneOverride";

    /// <summary>
    /// Gets or sets the emulated time zone for the browser. The value should be a valid structurally correct
    /// named time zone identifier (e.g., "America/New_York", "Europe/London", "Asia/Tokyo", "Asia/Kolkata" etc.),
    /// or a UTC offset time zone identifier with a two-digit hour (e.g., "-05:00", "+05:30", etc.;
    /// a conforming remote end rejects single-digit hours such as "-5:00"). When <see langword="null"/>,
    /// clears the override.
    /// </summary>
    [JsonPropertyName("timezone")]
    public string? TimeZone { get; set; }

    /// <summary>
    /// Gets the browsing contexts for which to set the time zone override.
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
    /// Gets the user contexts for which to set the time zone override.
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
    /// Gets the browsing contexts for which to set the time zone override, for serialization purposes.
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
    /// Gets the user contexts for which to set the time zone override, for serialization purposes.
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
