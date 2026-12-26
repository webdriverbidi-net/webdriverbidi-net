// <copyright file="CookieExtensions.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Chromium.Network;

using WebDriverBiDi.Network;

/// <summary>
/// Provides the properties that Chromium adds to <see cref="Cookie"/>, which are kept in its additional data.
/// </summary>
/// <remarks>
/// A property is <see langword="null"/> if the browser did not send the value, or sent one that this package does not
/// know. The additional data holds whatever was sent.
/// </remarks>
public static class CookieExtensions
{
    extension(Cookie cookie)
    {
        /// <summary>
        /// Gets a value indicating whether the cookie has an opaque partition key, which the browser does not send.
        /// </summary>
        public bool? IsPartitionKeyOpaque => AdditionalDataValues.Get(cookie.AdditionalData, "goog:partitionKeyOpaque") as bool?;

        /// <summary>
        /// Gets a value indicating whether the cookie lasts only until the browser closes.
        /// </summary>
        public bool? IsSession => AdditionalDataValues.Get(cookie.AdditionalData, "goog:session") as bool?;

        /// <summary>
        /// Gets the key of the partition that holds the cookie, or <see langword="null"/> if the cookie is not partitioned.
        /// </summary>
        public CookiePartitionKey? PartitionKey => CookieFieldValues.ParsePartitionKey(AdditionalDataValues.Get(cookie.AdditionalData, "goog:partitionKey"));

        /// <summary>
        /// Gets the priority of the cookie.
        /// </summary>
        public CookiePriority? Priority => CookieFieldValues.ParsePriority(AdditionalDataValues.Get(cookie.AdditionalData, "goog:priority"));

        /// <summary>
        /// Gets the port of the URL that set the cookie, or -1 if it is not known.
        /// </summary>
        public long? SourcePort => AdditionalDataValues.Get(cookie.AdditionalData, "goog:sourcePort") as long?;

        /// <summary>
        /// Gets the kind of URL that set the cookie.
        /// </summary>
        public CookieSourceScheme? SourceScheme => CookieFieldValues.ParseSourceScheme(AdditionalDataValues.Get(cookie.AdditionalData, "goog:sourceScheme"));
    }
}
