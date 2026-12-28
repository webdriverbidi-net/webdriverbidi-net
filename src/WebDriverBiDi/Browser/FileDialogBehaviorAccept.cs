// <copyright file="FileDialogBehaviorAccept.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Browser;

using System.Text.Json.Serialization;

/// <summary>
/// Class describing the settings for accepting file dialogs in the browser.
/// </summary>
public class FileDialogBehaviorAccept : FileDialogBehavior
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FileDialogBehaviorAccept"/> class.
    /// </summary>
    /// <param name="path">The path to select in file dialogs.</param>
    /// <param name="additionalPaths">The additional paths to select in file dialogs.</param>
    public FileDialogBehaviorAccept(string path, params string[] additionalPaths)
    {
        this.Paths.Add(path);
        this.Paths.AddRange(additionalPaths);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="FileDialogBehaviorAccept"/> class.
    /// </summary>
    /// <param name="paths">The paths to select in file dialogs.</param>
    public FileDialogBehaviorAccept(IEnumerable<string> paths)
    {
        this.Paths.AddRange(paths);
    }

    /// <summary>
    /// Gets the type of file dialog behavior, accept or dismiss.
    /// </summary>
    [JsonPropertyName("type")]
    public override string Type => "accept";

    /// <summary>
    /// Gets the list of file or directory paths to select in file dialogs.
    /// </summary>
    /// <remarks>
    /// The paths are interpreted by the remote end, which might require them to be absolute.
    /// If the remote end cannot select the paths in a given dialog, such as when multiple paths
    /// are specified for a dialog that accepts only one, it dismisses the dialog without
    /// reporting an error.
    /// </remarks>
    [JsonPropertyName("paths")]
    public List<string> Paths { get; } = [];
}
