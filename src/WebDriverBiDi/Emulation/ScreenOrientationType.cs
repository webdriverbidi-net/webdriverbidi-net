// <copyright file="ScreenOrientationType.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Emulation;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// The enumerated values for the current screen orientation of the emulated display.
/// </summary>
[JsonConverter(typeof(EnumValueJsonConverter<ScreenOrientationType>))]
public enum ScreenOrientationType
{
    /// <summary>
    /// The screen is in its primary portrait orientation.
    /// </summary>
    [StringEnumValue("portrait-primary")]
    PortraitPrimary,

    /// <summary>
    /// The screen is in its secondary portrait orientation, upside down compared with the primary one.
    /// </summary>
    [StringEnumValue("portrait-secondary")]
    PortraitSecondary,

    /// <summary>
    /// The screen is in its primary landscape orientation.
    /// </summary>
    [StringEnumValue("landscape-primary")]
    LandscapePrimary,

    /// <summary>
    /// The screen is in its secondary landscape orientation, upside down compared with the primary one.
    /// </summary>
    [StringEnumValue("landscape-secondary")]
    LandscapeSecondary,
}
