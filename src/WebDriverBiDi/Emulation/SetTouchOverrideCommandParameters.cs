// <copyright file="SetTouchOverrideCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Emulation;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the emulation.setTouchOverride command.
/// </summary>
public class SetTouchOverrideCommandParameters : CommandParameters<SetTouchOverrideCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetTouchOverrideCommandParameters"/> class.
    /// </summary>
    public SetTouchOverrideCommandParameters()
    {
    }

    /// <summary>
    /// Gets a pre-initialized instance of <see cref="SetTouchOverrideCommandParameters"/>
    /// with the <see cref="MaxTouchPoints"/> property set to <see langword="null"/> to
    /// clear the touch override at whichever scope the instance
    /// targets; the remote end keeps the override of each scope separately, so one set at another scope stays in effect. Returns a new instance on each access to allow
    /// for modification of the properties without affecting other uses. Functionally
    /// equivalent to using the parameterless constructor, but provided as a named property
    /// to make the intent of clearing the override more explicit in code that uses this
    /// property.
    /// </summary>
    public static SetTouchOverrideCommandParameters ResetTouchOverride => new();

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "emulation.setTouchOverride";

    /// <summary>
    /// Gets or sets the emulated maximum number of touch points for the browser.
    /// When <see langword="null"/>, clears the override.
    /// </summary>
    /// <remarks>
    /// Valid values for this property are greater than or equal to 1. This property does not
    /// validate its value; a value outside this range is sent as-is, and a conforming remote end
    /// rejects it when the command is executed.
    /// </remarks>
    [JsonPropertyName("maxTouchPoints")]
    [SpecRange(1.0, double.PositiveInfinity)]
    public ulong? MaxTouchPoints { get; set; }

    /// <summary>
    /// Gets the browsing contexts for which to set the touch override.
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
    /// Gets the user contexts for which to set the touch override.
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
    /// Gets the browsing contexts for which to set the touch override, for serialization purposes.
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
    /// Gets the user contexts for which to set the touch override, for serialization purposes.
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
