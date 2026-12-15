// <copyright file="FileDialogBehaviorType.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Browser;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// Values used for setting the file dialog behavior of a browser's user contexts.
/// </summary>
[JsonConverter(typeof(EnumValueJsonConverter<FileDialogBehaviorType>))]
public enum FileDialogBehaviorType
{
    /// <summary>
    /// Accept file dialogs, selecting preconfigured paths without displaying the dialog.
    /// </summary>
    Accept,

    /// <summary>
    /// Dismiss file dialogs without making a selection.
    /// </summary>
    Dismiss,
}
