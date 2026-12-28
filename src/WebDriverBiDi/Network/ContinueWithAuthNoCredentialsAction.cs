// <copyright file="ContinueWithAuthNoCredentialsAction.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Network;

using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

/// <summary>
/// The enumerated values of the actions with which the network.continueWithAuth command continues a request
/// without credentials.
/// </summary>
[JsonConverter(typeof(EnumValueJsonConverter<ContinueWithAuthNoCredentialsAction>))]
public enum ContinueWithAuthNoCredentialsAction
{
    /// <summary>
    /// The command will perform the default action.
    /// </summary>
    Default,

    /// <summary>
    /// The command will cancel the auth request.
    /// </summary>
    Cancel,
}
