// <copyright file="CommandParameters.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

/// <summary>
/// Abstract base class for a set of settings for a command.
/// </summary>
public abstract class CommandParameters
{
    /// <summary>
    /// Gets the method name of the command.
    /// </summary>
    [JsonIgnore]
    public abstract string MethodName { get; }

    /// <summary>
    /// Gets the type of the response for this command.
    /// </summary>
    [JsonIgnore]
    public abstract Type ResponseType { get; }

    /// <summary>
    /// Gets additional properties to be serialized with this command.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The WebDriver BiDi protocol allows for additional command properties that are not
    /// defined in the specification. This dictionary allows users to include those additional
    /// properties while maintaining the strongly-typed nature of the CommandParameters class.
    /// The entries in this dictionary are intentionally mutable, so that users can add additional
    /// properties as needed.
    /// </para>
    /// <para>
    /// Entries are serialized as additional properties inside the <c>params</c> object of the
    /// command message, alongside the typed parameter properties. They are not written at the
    /// envelope level next to <c>id</c>, <c>method</c>, and <c>params</c>; for envelope-level
    /// properties, override <see cref="Protocol.Transport.CreateCommand(CommandParameters)"/>
    /// and populate <see cref="Protocol.Command.AdditionalCommandProperties"/>.
    /// </para>
    /// <para>
    /// An entry may not reuse the name of a property this parameters type already serializes; doing so would
    /// write that name twice inside <c>params</c>, and a JSON object with a duplicate name has no defined
    /// meaning. Sending such a command throws <see cref="WebDriverBiDiSerializationException"/> rather than
    /// emitting the ambiguous payload. Set the typed property instead.
    /// </para>
    /// <para>
    /// Though the values of this dictionary are typed as <see cref="object"/>, they will be
    /// serialized to JSON using the same rules as other properties of the command. This means
    /// that values can be of any type that is serializable to JSON, including complex objects,
    /// arrays, and primitive types. However, custom types should be designed with JSON
    /// serialization in mind to ensure they are serialized correctly, including use of
    /// the appropriate attributes for JSON serialization by
    /// <see cref="System.Text.Json.JsonSerializer"/>.
    /// </para>
    /// <para>
    /// <strong>AOT / trimming note:</strong> because the entries are typed as
    /// <see cref="object"/>, each is serialized by its runtime type when the command is sent. The library's own
    /// serializer context registers <see cref="string"/>, <see cref="bool"/>, <see cref="int"/>, <see cref="long"/>,
    /// <see cref="uint"/>, <see cref="ulong"/>, <see cref="double"/>, <see cref="decimal"/>, <see cref="DateTime"/>,
    /// <see cref="object"/>, <c>List&lt;object?&gt;</c> and <c>Dictionary&lt;string, object?&gt;</c>, so values of
    /// those types need nothing under trimming or native AOT. A value of any other type must be discoverable by a
    /// registered <see cref="System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver"/>
    /// (see <see cref="BiDiDriver.RegisterTypeInfoResolverAsync(System.Text.Json.Serialization.Metadata.IJsonTypeInfoResolver, CancellationToken)"/>),
    /// or the command will fail at send time with a <see cref="WebDriverBiDiSerializationException"/> wrapping
    /// the <see cref="NotSupportedException"/> that names the type.
    /// </para>
    /// </remarks>
    [JsonExtensionData]
    public Dictionary<string, object?> AdditionalData { get; } = [];

    /// <summary>
    /// Creates the <see cref="JsonTypeInfo"/> used to deserialize responses to this command, or returns
    /// <see langword="null"/> to have <see cref="ResponseType"/> resolved through the serializer options.
    /// </summary>
    /// <param name="options">The serializer options in effect for the transport.</param>
    /// <returns>The type info, or <see langword="null"/>.</returns>
    internal virtual JsonTypeInfo? CreateResponseTypeInfo(JsonSerializerOptions options)
    {
        return null;
    }
}
