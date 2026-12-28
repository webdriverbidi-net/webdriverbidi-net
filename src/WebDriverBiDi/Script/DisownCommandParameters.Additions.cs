// <copyright file="DisownCommandParameters.Additions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Script;

/// <content>
/// Members that have no counterpart in the protocol.
/// </content>
public partial class DisownCommandParameters
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DisownCommandParameters"/> class with the handles to disown.
    /// </summary>
    /// <param name="target">The script target containing handles to disown.</param>
    /// <param name="handles">The handles to disown.</param>
    public DisownCommandParameters(Target target, params string[] handles)
        : this(target)
    {
        this.Handles.AddRange(handles);
    }
}
