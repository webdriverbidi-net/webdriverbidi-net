namespace WebDriverBiDi;

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using WebDriverBiDi.JsonConverters;

public class StringEnumValueConverterTests
{
    [Fact]
    public void NoEnumUsingLibraryConverterCarriesJsonStringEnumMemberName()
    {
        // The library's EnumValueJsonConverter honors [StringEnumValue], not System.Text.Json's
        // [JsonStringEnumMemberName], which it ignores. A member decorated with the latter would
        // serialize with the wrong (attribute-ignored) string, so no field of an enum that uses the
        // library converter may carry it.
        List<string> offenders = new();
        List<Type> scannedEnums = new();
        foreach (Type type in typeof(ErrorCode).Assembly.GetTypes())
        {
            if (!type.IsEnum)
            {
                continue;
            }

            Type? converterType = type.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType;
            if (converterType is null || !converterType.IsGenericType || converterType.GetGenericTypeDefinition() != typeof(EnumValueJsonConverter<>))
            {
                continue;
            }

            scannedEnums.Add(type);
            foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (field.GetCustomAttribute<JsonStringEnumMemberNameAttribute>() is not null)
                {
                    offenders.Add($"{type.Name}.{field.Name}");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            $"Enums using EnumValueJsonConverter must use [StringEnumValue], not [JsonStringEnumMemberName]. Offenders: {string.Join(", ", offenders)}");

        // Guard against the check passing vacuously: the enums whose members were previously
        // mis-attributed must actually be among those scanned.
        Assert.Contains(typeof(WebDriverBiDi.Emulation.OverflowBlockMediaFeatureValue), scannedEnums);
        Assert.Contains(typeof(WebDriverBiDi.Emulation.ScriptingMediaFeatureValue), scannedEnums);
        Assert.Contains(typeof(WebDriverBiDi.Emulation.PrefersReducedTransparencyMediaFeatureValue), scannedEnums);
    }

    [Fact]
    public void ShouldConvertEnumValue()
    {
        StringEnumValueConverter<BasicEnum> converter = new();
        Assert.Equal("firstvalue", converter.GetString(BasicEnum.FirstValue));
    }

    [Fact]
    public void ShouldConvertEnumValueWithCustomSerializedValue()
    {
        StringEnumValueConverter<BasicEnum> converter = new();
        Assert.Equal("second-value", converter.GetString(BasicEnum.SecondValue));
    }

    [Fact]
    public void ShouldConvertStringToBasicValue()
    {
        StringEnumValueConverter<BasicEnum> converter = new();
        Assert.Equal(BasicEnum.FirstValue, converter.GetValue("firstvalue"));
    }

    [Fact]
    public void ShouldConvertStringToCustomValue()
    {
        StringEnumValueConverter<BasicEnum> converter = new();
        Assert.Equal(BasicEnum.SecondValue, converter.GetValue("second-value"));
    }

    [Fact]
    public void ShouldConvertInvalidStringValueWhenDefaultAttributeSet()
    {
        StringEnumValueConverter<EnumWithDefault> converter = new();
        EnumWithDefault value = converter.GetValue("invalid");
        Assert.Equal(EnumWithDefault.DefaultValue, value);
    }

    [Fact]
    public void ShouldEnableNullSerializationForSentinelValue()
    {
        StringEnumValueConverter<EnumWithSentinelNullValue> converter = new();
        Assert.Equal(EnumWithSentinelNullValue.Reset, converter.NullSentinelValue);
    }

    [Fact]
    public void MembersSharingAValueAreAllReadAndTheFirstDeclaredIsWritten()
    {
        StringEnumValueConverter<EnumWithSharedValue> converter = new();
        Assert.Equal(EnumWithSharedValue.Preferred, converter.GetValue("preferred-name"));
        Assert.Equal(EnumWithSharedValue.Preferred, converter.GetValue("alternate-name"));
        Assert.Equal("preferred-name", converter.GetString(EnumWithSharedValue.Alternate));
    }

    [Fact]
    public void ConvertInvalidStringValueThrows()
    {
        StringEnumValueConverter<BasicEnum> converter = new();
        Assert.ThrowsAny<ArgumentException>(() => converter.GetValue("invalid"));
    }

    [Fact]
    public void TryConvertInvalidStringValueReturnsFalseWithNoDefaultSpecified()
    {
        StringEnumValueConverter<BasicEnum> converter = new();
        Assert.False(converter.TryGetValue("invalid", out _));
    }

    [Fact]
    public void TryConvertInvalidStringValueReturnsFalseWithDefaultSpecified()
    {
        StringEnumValueConverter<EnumWithDefault> converter = new();
        Assert.False(converter.TryGetValue("invalid", out _));
    }

    [Fact]
    public void ConvertInvalidEnumValueThrows()
    {
        StringEnumValueConverter<FlagEnum> converter = new();
        Assert.ThrowsAny<ArgumentException>(() => converter.GetString(FlagEnum.FirstValue | FlagEnum.SecondValue));
    }

    [Fact]
    public void MoreThanOneUnmatchedValueThrows()
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new StringEnumValueConverter<EnumWithTwoDefaults>());
        Assert.Contains("StringEnumUnmatchedValueAttribute", exception.Message);
        Assert.Contains("EnumWithTwoDefaults", exception.Message);
    }

    [Fact]
    public void MoreThanOneNullSentinelValueThrows()
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new StringEnumValueConverter<EnumWithTwoSentinelNullValues>());
        Assert.Contains("StringEnumNullSentinelValueAttribute", exception.Message);
        Assert.Contains("EnumWithTwoSentinelNullValues", exception.Message);
    }

    [Fact]
    public void SerializingEnumWithMoreThanOneUnmatchedValueThrowsInvalidOperationException()
    {
        // A converter reached through EnumValueJsonConverter, as every command reaches it, reports the misconfiguration
        // with the exception the attribute documents, not wrapped in a TargetInvocationException.
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(EnumWithTwoDefaults.First));
        Assert.Contains("StringEnumUnmatchedValueAttribute", exception.Message);
    }

    [Fact]
    public void DeserializingEnumWithMoreThanOneNullSentinelValueThrowsInvalidOperationException()
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Deserialize<EnumWithTwoSentinelNullValues>("\"first\""));
        Assert.Contains("StringEnumNullSentinelValueAttribute", exception.Message);
    }

    private enum BasicEnum
    {
        FirstValue,

        [StringEnumValue("second-value")]
        SecondValue
    }

    private enum EnumWithSharedValue
    {
        [StringEnumValue("preferred-name")]
        Preferred = 1,

        [StringEnumValue("alternate-name")]
        Alternate = 1
    }

    private enum EnumWithDefault
    {
        [StringEnumValue("default-value")]
        [StringEnumUnmatchedValue]
        DefaultValue,

        [StringEnumValue("non-default-value")]
        NonDefaultValue
    }

    private enum EnumWithSentinelNullValue
    {
        [StringEnumValue("non-null-value")]
        NonNull,

        [StringEnumNullSentinelValue]
        Reset
    }

    [JsonConverter(typeof(EnumValueJsonConverter<EnumWithTwoDefaults>))]
    private enum EnumWithTwoDefaults
    {
        [StringEnumUnmatchedValue]
        First,

        [StringEnumUnmatchedValue]
        Second
    }

    [JsonConverter(typeof(EnumValueJsonConverter<EnumWithTwoSentinelNullValues>))]
    private enum EnumWithTwoSentinelNullValues
    {
        [StringEnumNullSentinelValue]
        First,

        [StringEnumNullSentinelValue]
        Second
    }

    [Flags]
    private enum FlagEnum
    {
        FirstValue = 1,
        SecondValue = 2
    }
}
