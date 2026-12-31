// <copyright file="SetViewportCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.BrowsingContext;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Provides parameters for the browsingContext.setViewport command.
/// </summary>
public class SetViewportCommandParameters : CommandParameters<SetViewportCommandResult>
{
    // The value ResetToDefaultDevicePixelRatio returns. It is declared as a constant because an
    // attribute argument must be one, and shared with that property so the two cannot drift apart.
    private const double ResetDevicePixelRatioSentinel = -1;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetViewportCommandParameters"/> class.
    /// </summary>
    public SetViewportCommandParameters()
    {
    }

    /// <summary>
    /// Gets a sentinel value for the <see cref="Viewport"/> property that signals the remote
    /// end to reset the viewport to its default dimensions. Assign this to the
    /// <see cref="Viewport"/> property; do not use it as a command-level reset.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is a <em>property-level sentinel</em>, not a command-level reset. It must be
    /// assigned to the <see cref="Viewport"/> property of a
    /// <see cref="SetViewportCommandParameters"/> instance:
    /// </para>
    /// <code>
    /// await driver.BrowsingContext.SetViewportAsync(
    ///     new SetViewportCommandParameters
    ///     {
    ///         BrowsingContextId = contextId,
    ///         Viewport = SetViewportCommandParameters.ResetToDefaultViewport
    ///     });
    /// </code>
    /// <para>
    /// When serialized, the sentinel causes the <c>viewport</c> field to be written as
    /// JSON <c>null</c>, instructing the remote end to restore the default viewport.
    /// Assigning a C# <see langword="null"/> to <see cref="Viewport"/> omits the field
    /// entirely, leaving the viewport of existing browsing contexts unchanged. See
    /// <see cref="UserContextIds"/> for the effect on new ones.
    /// </para>
    /// </remarks>
    public static Viewport ResetToDefaultViewport => Viewport.ResetToDefaultViewport;

    /// <summary>
    /// Gets a sentinel value for the <see cref="DevicePixelRatio"/> property that signals
    /// the remote end to reset the device pixel ratio to its default value. Assign this to
    /// the <see cref="DevicePixelRatio"/> property; do not use it as a command-level reset.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is a <em>property-level sentinel</em>, not a command-level reset. It must be
    /// assigned to the <see cref="DevicePixelRatio"/> property of a
    /// <see cref="SetViewportCommandParameters"/> instance:
    /// </para>
    /// <code>
    /// await driver.BrowsingContext.SetViewportAsync(
    ///     new SetViewportCommandParameters
    ///     {
    ///         BrowsingContextId = contextId,
    ///         DevicePixelRatio = SetViewportCommandParameters.ResetToDefaultDevicePixelRatio
    ///     });
    /// </code>
    /// <para>
    /// When serialized, the sentinel (any negative value) causes the
    /// <c>devicePixelRatio</c> field to be written as JSON <c>null</c>, instructing the
    /// remote end to restore the default pixel ratio. Assigning a C# <see langword="null"/>
    /// to <see cref="DevicePixelRatio"/> omits the field entirely, leaving the pixel ratio
    /// of existing browsing contexts unchanged. See <see cref="UserContextIds"/> for the
    /// effect on new ones.
    /// </para>
    /// </remarks>
    public static double ResetToDefaultDevicePixelRatio => ResetDevicePixelRatioSentinel;

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "browsingContext.setViewport";

    /// <summary>
    /// Gets or sets the ID of the browsing context for which to set the viewport.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The ID must be that of a top-level browsing context. The remote end rejects any other with an
    /// <c>invalid argument</c> error.
    /// </para>
    /// <para>
    /// A command must name either a browsing context or user contexts. One that names both this and
    /// <see cref="UserContextIds"/>, or neither, is rejected by the remote end with an <c>invalid argument</c> error.
    /// </para>
    /// </remarks>
    [JsonPropertyName("context")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? BrowsingContextId { get; set; }

    /// <summary>
    /// Gets or sets the viewport dimensions to set. A <see langword="null"/> value omits the field,
    /// leaving the viewport of existing browsing contexts unchanged; assign
    /// <see cref="ResetToDefaultViewport"/> to restore the default dimensions.
    /// </summary>
    /// <remarks>
    /// See <see cref="UserContextIds"/> for the effect of omitting the field on new browsing contexts.
    /// </remarks>
    [JsonPropertyName("viewport")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(SentinelNullJsonConverter<Viewport, ViewportSentinelChecker>))]
    public Viewport? Viewport { get; set; }

    /// <summary>
    /// Gets or sets the device pixel ratio of the viewport.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Valid values for this property are greater than 0.0 (or <see cref="ResetToDefaultDevicePixelRatio"/>
    /// to reset the device pixel ratio to its default). This property does not validate its value. A value of
    /// zero is sent as-is, and a conforming remote end rejects it when the command is executed; any negative
    /// value is sent as JSON <c>null</c>, which resets the ratio, so a negative value other than the sentinel
    /// does the same thing rather than being rejected.
    /// </para>
    /// <para>
    /// Any negative value resets, but only <see cref="ResetToDefaultDevicePixelRatio"/> is declared as the
    /// reset sentinel of the <see cref="SpecRangeAttribute"/>, so tooling reports another negative value as
    /// out of range. That is deliberate, and matches how every other resettable numeric property in the
    /// library is declared: the named sentinel is the supported way to ask for a reset.
    /// </para>
    /// </remarks>
    [JsonPropertyName("devicePixelRatio")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(SentinelNullJsonConverter<double, NegativeDoubleSentinelChecker, FixedDoubleJsonConverter>))]
    [SpecRange(0.0, double.PositiveInfinity, MinimumExclusive = true, HasSentinel = true, SentinelValue = ResetDevicePixelRatioSentinel)]
    public double? DevicePixelRatio { get; set; }

    /// <summary>
    /// Gets the user context IDs for which to set the viewport.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The protocol requires this property, when present, to contain at least one entry.
    /// An empty list therefore means "not specified": the property is omitted from the JSON
    /// payload entirely, and an empty array is never sent. Add entries to the list to scope
    /// the command.
    /// </para>
    /// <para>
    /// The remote end also stores the settings for browsing contexts created later in these user contexts. Each
    /// command replaces all of the settings stored by an earlier one, so omitting <see cref="Viewport"/> or
    /// <see cref="DevicePixelRatio"/> discards the value stored for it.
    /// </para>
    /// <para>
    /// A command must name either a browsing context or user contexts. One that names both this and
    /// <see cref="BrowsingContextId"/>, or neither, is rejected by the remote end with an <c>invalid argument</c> error.
    /// </para>
    /// </remarks>
    [JsonIgnore]
    public List<string> UserContextIds { get; } = [];

    /// <summary>
    /// Gets the user context IDs for which to set the viewport, for serialization purposes.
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
