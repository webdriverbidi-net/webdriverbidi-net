// <copyright file="FileDialogBehavior.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Browser;

using System.Text.Json.Serialization;

/// <summary>
/// Class describing the file dialog behavior, accept or dismiss, to be used for the browser.
/// </summary>
[JsonDerivedType(typeof(FileDialogBehaviorAccept))]
[JsonDerivedType(typeof(FileDialogBehaviorDismiss))]
public class FileDialogBehavior
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FileDialogBehavior"/> class.
    /// </summary>
    /// <param name="type">The <see cref="FileDialogBehaviorType"/> to which to set the file dialog behavior.</param>
    protected FileDialogBehavior(FileDialogBehaviorType type)
    {
        this.Type = type;
    }

    /// <summary>
    /// Gets the type of file dialog behavior, accept or dismiss.
    /// </summary>
    [JsonPropertyName("type")]
    public FileDialogBehaviorType Type { get; }
}
