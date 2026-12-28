// <copyright file="SetCookieHeader.Additions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Network;

/// <content>
/// Members that have no counterpart in the protocol.
/// </content>
public partial class SetCookieHeader
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SetCookieHeader"/> class with a string value.
    /// </summary>
    /// <param name="name">The name of the cookie.</param>
    /// <param name="value">The string value of the cookie.</param>
    public SetCookieHeader(string name, string value)
        : this(name, BytesValue.FromString(value))
    {
    }
}
