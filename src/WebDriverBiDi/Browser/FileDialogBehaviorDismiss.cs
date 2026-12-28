// <copyright file="FileDialogBehaviorDismiss.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Browser;

using System.Text.Json.Serialization;

/// <summary>
/// Class describing the settings for dismissing file dialogs in the browser.
/// </summary>
public class FileDialogBehaviorDismiss : FileDialogBehavior
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FileDialogBehaviorDismiss"/> class.
    /// </summary>
    public FileDialogBehaviorDismiss()
    {
    }

    /// <summary>
    /// Gets the type of file dialog behavior, accept or dismiss.
    /// </summary>
    [JsonPropertyName("type")]
    public override string Type => "dismiss";
}
