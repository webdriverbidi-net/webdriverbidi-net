// <copyright file="PartialCookieExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Storage;

using WebDriverBiDi.Chromium.Network;
using WebDriverBiDi.Storage;

/// <summary>
/// Provides the properties that Chromium adds to <see cref="PartialCookie"/>, which are kept in its additional data.
/// </summary>
/// <remarks>
/// Setting a property to <see langword="null"/> removes its value, so that it is not sent.
/// </remarks>
public static class PartialCookieExtensions
{
    extension(PartialCookie cookie)
    {
        /// <summary>
        /// Gets or sets the key of the partition to put the cookie in, which takes precedence over the partition of
        /// the command. A partitioned cookie must also be secure.
        /// </summary>
        public CookiePartitionKey? PartitionKey
        {
            get => CookieFieldValues.ParsePartitionKey(AdditionalDataValues.Get(cookie.AdditionalData, "goog:partitionKey"));
            set => AdditionalDataValues.Set(cookie.AdditionalData, "goog:partitionKey", CookieFieldValues.FormatPartitionKey(value));
        }

        /// <summary>
        /// Gets or sets the priority of the cookie. When <see langword="null"/>, the browser uses its default.
        /// </summary>
        public CookiePriority? Priority
        {
            get => CookieFieldValues.ParsePriority(AdditionalDataValues.Get(cookie.AdditionalData, "goog:priority"));
            set => AdditionalDataValues.Set(cookie.AdditionalData, "goog:priority", value?.ToString());
        }

        /// <summary>
        /// Gets or sets the port of the URL that set the cookie, or -1 if it is not known. When <see langword="null"/>, the
        /// browser chooses it.
        /// </summary>
        public long? SourcePort
        {
            get => AdditionalDataValues.Get(cookie.AdditionalData, "goog:sourcePort") as long?;
            set => AdditionalDataValues.Set(cookie.AdditionalData, "goog:sourcePort", value);
        }

        /// <summary>
        /// Gets or sets the kind of URL that set the cookie. When <see langword="null"/>, the browser chooses it.
        /// </summary>
        public CookieSourceScheme? SourceScheme
        {
            get => CookieFieldValues.ParseSourceScheme(AdditionalDataValues.Get(cookie.AdditionalData, "goog:sourceScheme"));
            set => AdditionalDataValues.Set(cookie.AdditionalData, "goog:sourceScheme", value?.ToString());
        }

        /// <summary>
        /// Gets or sets the URL to associate with the cookie, from which the browser can take defaults for its other members.
        /// </summary>
        public string? Url
        {
            get => AdditionalDataValues.Get(cookie.AdditionalData, "goog:url") as string;
            set => AdditionalDataValues.Set(cookie.AdditionalData, "goog:url", value);
        }
    }
}
