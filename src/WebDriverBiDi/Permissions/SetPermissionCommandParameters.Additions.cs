// <copyright file="SetPermissionCommandParameters.Additions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Permissions;

/// <content>
/// Members that have no counterpart in the protocol.
/// </content>
public partial class SetPermissionCommandParameters
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetPermissionCommandParameters"/> class with the name of a permission.
    /// </summary>
    /// <param name="permissionName">The name of the permission to set.</param>
    /// <param name="state">The state of the permission to set.</param>
    /// <param name="origin">The origin, usually a URL, for which the permission will be set.</param>
    public SetPermissionCommandParameters(string permissionName, PermissionState state, string origin)
        : this(new PermissionDescriptor(permissionName), state, origin)
    {
    }
}
