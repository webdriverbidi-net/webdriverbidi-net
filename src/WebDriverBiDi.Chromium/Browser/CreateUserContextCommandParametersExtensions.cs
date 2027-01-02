// <copyright file="CreateUserContextCommandParametersExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Browser;

using WebDriverBiDi.Browser;

/// <summary>
/// Provides the properties that Chromium adds to <see cref="CreateUserContextCommandParameters"/>, which are kept in its additional data.
/// </summary>
/// <remarks>
/// Setting a property to <see langword="null"/> removes its value, so that it is not sent.
/// </remarks>
public static class CreateUserContextCommandParametersExtensions
{
    extension(CreateUserContextCommandParameters parameters)
    {
        /// <summary>
        /// Gets or sets the hosts to reach without the proxy that <c>ProxyServer</c> names. The list is copied when it is set.
        /// </summary>
        public IReadOnlyList<string>? ProxyBypassList
        {
            get
            {
                if (AdditionalDataValues.Get(parameters.AdditionalData, "goog:proxyBypassList") is not IEnumerable<object?> values)
                {
                    return null;
                }

                List<string> hosts = [];
                foreach (object? value in values)
                {
                    if (value is string host)
                    {
                        hosts.Add(host);
                    }
                }

                return hosts;
            }

            set
            {
                List<object?>? hosts = value is null ? null : [.. value];
                AdditionalDataValues.Set(parameters.AdditionalData, "goog:proxyBypassList", hosts);
            }
        }

        /// <summary>
        /// Gets or sets the proxy server of the user context, such as <c>http://localhost:8080</c>. Chromium ignores it
        /// when the standard <c>Proxy</c> property is set, which is preferable unless the bypass rules need Chromium's syntax.
        /// </summary>
        public string? ProxyServer
        {
            get => AdditionalDataValues.Get(parameters.AdditionalData, "goog:proxyServer") as string;
            set => AdditionalDataValues.Set(parameters.AdditionalData, "goog:proxyServer", value);
        }
    }
}
