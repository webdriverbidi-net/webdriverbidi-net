// <copyright file="SetViewportMetaOverrideCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Emulation;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the emulation.setViewportMetaOverride command.
/// </summary>
public class SetViewportMetaOverrideCommandParameters : CommandParameters<SetViewportMetaOverrideCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetViewportMetaOverrideCommandParameters"/> class.
    /// </summary>
    public SetViewportMetaOverrideCommandParameters()
    {
    }

    /// <summary>
    /// Gets a pre-initialized instance of <see cref="SetViewportMetaOverrideCommandParameters"/>
    /// with the <see cref="IsViewportMetaOverridden"/> property set to <see langword="null"/> to
    /// clear the viewport meta override at whichever scope the instance
    /// targets; the remote end keeps the override of each scope separately, so one set at another scope stays in effect. Returns a new instance on each access
    /// to allow for modification of the properties without affecting other uses. Functionally equivalent
    /// to using the parameterless constructor, but provided as a named property to make the intent
    /// of clearing the override more explicit in code that uses this property.
    /// </summary>
    public static SetViewportMetaOverrideCommandParameters ResetViewportMetaOverride => new();

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "emulation.setViewportMetaOverride";

    /// <summary>
    /// Gets or sets a value indicating whether the browser is required to honor the page's &lt;meta name=viewport&gt; tag,
    /// overriding its default handling of the tag.
    /// </summary>
    /// <remarks>
    /// The protocol only supports enabling the override: the valid values are <see langword="true"/>
    /// to require the browser to use the page's &lt;meta name=viewport&gt; tag, or <see langword="null"/> to clear the
    /// override and restore the browser's default handling.
    /// Sending <see langword="false"/> is not defined by the protocol, and the remote end is expected
    /// to reject it.
    /// </remarks>
    [JsonPropertyName("viewportMeta")]
    public bool? IsViewportMetaOverridden { get; set; }

    /// <summary>
    /// Gets the browsing contexts for which to set whether the browser honors the page's &lt;meta name=viewport&gt; tag.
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
    /// Gets the user contexts for which to set whether the browser honors the page's &lt;meta name=viewport&gt; tag.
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
    /// Gets the browsing contexts for which to set whether the browser honors the page's &lt;meta name=viewport&gt; tag, for serialization purposes.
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
    /// Gets the user contexts for which to set whether the browser honors the page's &lt;meta name=viewport&gt; tag, for serialization purposes.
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
