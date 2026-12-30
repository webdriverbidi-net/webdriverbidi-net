// <copyright file="ContinueResponseCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Network;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the network.continueResponse command.
/// </summary>
public class ContinueResponseCommandParameters : CommandParameters<ContinueResponseCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ContinueResponseCommandParameters" /> class.
    /// </summary>
    /// <param name="requestId">The ID of the request to continue.</param>
    public ContinueResponseCommandParameters(string requestId)
    {
        this.RequestId = requestId;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "network.continueResponse";

    /// <summary>
    /// Gets or sets the ID of the request to continue.
    /// </summary>
    [JsonPropertyName("request")]
    public string RequestId { get; set; }

    /// <summary>
    /// Gets or sets the credentials to use with this response.
    /// </summary>
    [JsonPropertyName("credentials")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AuthCredentials? Credentials { get; set; }

    /// <summary>
    /// Gets or sets the headers of the response.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is one of the few list properties on a <see cref="CommandParameters"/> type that is nullable and
    /// settable, because the protocol gives a present-but-empty array its own meaning. When
    /// <c>network.continueResponse</c> is given a <c>headers</c> field, the remote end updates the response
    /// from that field alone rather than merging it with the intercepted response's headers. Sending
    /// <c>[]</c> therefore leaves the response with no headers, while omitting the field leaves the
    /// intercepted response's headers untouched.
    /// </para>
    /// <para>
    /// When <see langword="null"/>, the property is not included in the command; when an empty list, an
    /// empty array is sent to the remote end. Every other list property is read-only: a required one is always sent, as an empty array while empty, and an optional one is omitted while empty.
    /// </para>
    /// </remarks>
    [JsonPropertyName("headers")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<Header>? Headers { get; set; }

    /// <summary>
    /// Gets or sets the cookies of the response.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is one of the few list properties on a <see cref="CommandParameters"/> type that is nullable and
    /// settable, because the protocol gives a present-but-empty array its own meaning. In the remote end steps
    /// for <c>network.continueResponse</c>, when the command contains "cookies" one <c>Set-Cookie</c> header is
    /// appended per supplied cookie to a header list that depends on whether the command also contains
    /// "headers": when it does not, the response's existing header list is rebuilt without its
    /// <c>Set-Cookie</c> headers first, so sending <c>[]</c> alone replaces the response cookies with none;
    /// when it does, the supplied <see cref="Headers"/> are kept as sent, including any <c>Set-Cookie</c>
    /// entries among them, and the cookies are appended to them. Omitting the field keeps the original
    /// cookies, unless <see cref="Headers"/> is set: it replaces the whole header list, including the original
    /// <c>Set-Cookie</c> headers.
    /// </para>
    /// <para>
    /// When <see langword="null"/>, the property is not included in the command; when an empty list, an
    /// empty array is sent to the remote end. Every other list property is read-only: a required one is always sent, as an empty array while empty, and an optional one is omitted while empty.
    /// </para>
    /// </remarks>
    [JsonPropertyName("cookies")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SetCookieHeader>? Cookies { get; set; }

    /// <summary>
    /// Gets or sets the HTTP reason phrase ('OK', 'Not Found', etc.) of the response.
    /// </summary>
    [JsonPropertyName("reasonPhrase")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReasonPhrase { get; set; }

    /// <summary>
    /// Gets or sets the HTTP status code of the response.
    /// </summary>
    [JsonPropertyName("statusCode")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ulong? StatusCode { get; set; }
}
