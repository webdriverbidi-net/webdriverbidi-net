// <copyright file="ListExtensionsCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.WebExtension;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the webExtension.moz:listExtensions command, which lists the web extensions installed
/// in Firefox.
/// </summary>
public class ListExtensionsCommandParameters : CommandParameters<ListExtensionsCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ListExtensionsCommandParameters"/> class.
    /// </summary>
    public ListExtensionsCommandParameters()
    {
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "webExtension.moz:listExtensions";
}
