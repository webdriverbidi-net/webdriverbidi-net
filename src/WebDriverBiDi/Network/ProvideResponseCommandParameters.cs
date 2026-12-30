// <copyright file="ProvideResponseCommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi.Network;

using System.Text.Json.Serialization;

/// <summary>
/// Provides parameters for the network.provideResponse command.
/// </summary>
public class ProvideResponseCommandParameters : CommandParameters<ProvideResponseCommandResult>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProvideResponseCommandParameters" /> class.
    /// </summary>
    /// <param name="requestId">The ID of the request to continue.</param>
    public ProvideResponseCommandParameters(string requestId)
    {
        this.RequestId = requestId;
    }

    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public override string MethodName => "network.provideResponse";

    /// <summary>
    /// Gets or sets the ID of the request to continue.
    /// </summary>
    [JsonPropertyName("request")]
    public string RequestId { get; set; }

    /// <summary>
    /// Gets or sets the body of the response.
    /// </summary>
    [JsonPropertyName("body")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BytesValue? Body { get; set; }

    /// <summary>
    /// Gets or sets the cookies of the response.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is one of the few list properties on a <see cref="CommandParameters"/> type that is nullable and
    /// settable, because the protocol gives a present-but-empty array its own meaning. In the remote end steps
    /// for <c>network.provideResponse</c>, when the command contains "cookies" one <c>Set-Cookie</c> header is
    /// appended per supplied cookie to a header list that depends on whether the command also contains
    /// "headers": when it does not, the response's existing header list is rebuilt without its
    /// <c>Set-Cookie</c> headers first, so sending <c>[]</c> alone replaces the response cookies with none;
    /// when it does, the supplied <see cref="Headers"/> are kept as sent, including any <c>Set-Cookie</c>
    /// entries among them, and the cookies are appended to them. Omitting the field keeps the original
    /// cookies, unless <see cref="Headers"/> is set: it replaces the whole header list, including the original
    /// <c>Set-Cookie</c> headers. A request blocked before it was sent has no response yet, and so no original
    /// cookies.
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
    /// Gets or sets the headers of the response.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is one of the few list properties on a <see cref="CommandParameters"/> type that is nullable and
    /// settable, because the protocol gives a present-but-empty array its own meaning. When
    /// <c>network.provideResponse</c> is given a <c>headers</c> field, the remote end builds the response's
    /// header list from that field alone. Sending <c>[]</c> therefore produces a response with no headers,
    /// while omitting the field keeps the headers of the intercepted response. A request blocked before it was
    /// sent has no response yet, so omitting the field there also produces a response with no headers, except
    /// for those that <see cref="Cookies"/> adds.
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
