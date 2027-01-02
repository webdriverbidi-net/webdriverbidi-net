// <copyright file="StringEnumAttributeTests.cs" company="WebDriverBiDi.NET Committers">
// Copyright (c) WebDriverBiDi.NET Committers. All rights reserved.
// Licensed under the MIT license. See LICENSE file in the project root for full license information.
// </copyright>

namespace WebDriverBiDi;

using System.Text.Json;
using Newtonsoft.Json.Linq;
using WebDriverBiDi.Emulation;
using WebDriverBiDi.Log;

// The enum converter reads the unmatched-value and null-sentinel attributes by reflection, which .NET Framework
// performs differently from the modern runtimes, so these run the netstandard2.0 build's reads there.
public class StringEnumAttributeTests
{
    [Fact]
    public void TestErrorResultMapsKnownErrorType()
    {
        ErrorResult result = ErrorResult.FromErrorInformation("no such element", "message");
        Assert.Equal(ErrorCode.NoSuchElement, result.ErrorCode);
    }

    [Fact]
    public void TestErrorResultMapsUnknownErrorTypeToUnmatchedValue()
    {
        ErrorResult result = ErrorResult.FromErrorInformation("not a defined error", "message");
        Assert.Equal(ErrorCode.UnsetErrorCode, result.ErrorCode);
    }

    [Fact]
    public void TestNullSentinelValueSerializesAsNull()
    {
        JToken reset = JToken.Parse(JsonSerializer.Serialize(PrefersColorSchemeMediaFeatureValue.Reset));
        Assert.Equal(JTokenType.Null, reset.Type);

        JToken dark = JToken.Parse(JsonSerializer.Serialize(PrefersColorSchemeMediaFeatureValue.Dark));
        Assert.Equal(JTokenType.String, dark.Type);
        Assert.Equal("dark", dark.Value<string>());
    }

    [Fact]
    public void TestEnumWithoutGenericAttributesRoundTrips()
    {
        JToken serialized = JToken.Parse(JsonSerializer.Serialize(LogLevel.Warn));
        Assert.Equal(JTokenType.String, serialized.Type);
        Assert.Equal("warn", serialized.Value<string>());

        Assert.Equal(LogLevel.Warn, JsonSerializer.Deserialize<LogLevel>("\"warn\""));
    }
}
