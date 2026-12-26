// <copyright file="InstallCommandParametersExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Firefox.WebExtension;

using WebDriverBiDi.WebExtension;

/// <summary>
/// Provides the properties that Firefox adds to <see cref="InstallCommandParameters"/>, which are kept in its additional data.
/// </summary>
/// <remarks>
/// Setting a property to <see langword="null"/> removes its value, so that it is not sent.
/// </remarks>
public static class InstallCommandParametersExtensions
{
    extension(InstallCommandParameters parameters)
    {
        /// <summary>
        /// Gets or sets a value indicating whether the extension may run in private windows. When <see langword="null"/>,
        /// Firefox does not allow it.
        /// </summary>
        public bool? AllowPrivateBrowsing
        {
            get => AdditionalDataValues.Get(parameters.AdditionalData, "moz:allowPrivateBrowsing") as bool?;
            set => AdditionalDataValues.Set(parameters.AdditionalData, "moz:allowPrivateBrowsing", value);
        }

        /// <summary>
        /// Gets or sets a value indicating whether the extension stays installed after Firefox restarts, which Firefox allows
        /// only for a signed extension. When <see langword="null"/>, the extension is installed temporarily.
        /// </summary>
        public bool? IsPermanent
        {
            get => AdditionalDataValues.Get(parameters.AdditionalData, "moz:permanent") as bool?;
            set => AdditionalDataValues.Set(parameters.AdditionalData, "moz:permanent", value);
        }
    }
}
