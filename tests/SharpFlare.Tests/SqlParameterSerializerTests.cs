using System.Text;
using SharpFlare.Internal;
using Xunit;

namespace SharpFlare.Tests;

public class SqlParameterSerializerTests
{
    private sealed class CustomUnsupportedType;

    [Fact]
    public void SerializeParameters_BasicPrimitives_ProducesExpectedJson()
    {
        var guid = Guid.Parse("11223344-5566-7788-99aa-bbccddeeff00");
        var dt = new DateTimeOffset(2026, 5, 1, 12, 30, 45, TimeSpan.Zero);
        var uri = new Uri("https://example.com/path?q=1");

        var json = SqlParameterSerializer.SerializeParameters([
            null,
            "hello",
            true,
            false,
            (sbyte)-5,
            (byte)255,
            (short)-123,
            (ushort)456,
            42,
            (uint)99,
            1.5f,
            2.25d,
            guid,
            dt,
            uri,
        ]);

        Assert.Equal(
            """[null,"hello",1,0,-5,255,-123,456,42,99,1.5,2.25,"11223344-5566-7788-99aa-bbccddeeff00","2026-05-01T12:30:45.0000000\u002B00:00","https://example.com/path?q=1"]""",
            json);
    }

    [Fact]
    public void SerializeParameters_SafeVsUnsafeIntegers_Preserves64BitPrecision()
    {
        var json = SqlParameterSerializer.SerializeParameters([
            SqlParameterSerializer.MaxJsSafeInteger,
            SqlParameterSerializer.MinJsSafeInteger,
            SqlParameterSerializer.MaxJsSafeInteger + 1,
            long.MaxValue,
            long.MinValue,
            SqlParameterSerializer.MaxJsSafeUnsignedInteger,
            ulong.MaxValue,
        ]);

        Assert.Equal(
            """[9007199254740991,-9007199254740991,"9007199254740992","9223372036854775807","-9223372036854775808",9007199254740991,"18446744073709551615"]""",
            json);
    }

    [Fact]
    public void SerializeParameters_Decimal_PreservesExactInvariantString()
    {
        var amount = 1234567890123456789.0123456789m;
        var json = SqlParameterSerializer.SerializeParameters([amount]);

        Assert.Equal("""["1234567890123456789.0123456789"]""", json);
    }

    [Fact]
    public void SerializeParameters_ByteArrayAndReadOnlyMemory_EncodesSharpFlareBytesEnvelope()
    {
        var data = Encoding.UTF8.GetBytes("abc");
        ReadOnlyMemory<byte> mem = Encoding.UTF8.GetBytes("xyz");

        var json = SqlParameterSerializer.SerializeParameters([data, mem]);

        Assert.Equal("""[{"__sharpflare_bytes":"YWJj"},{"__sharpflare_bytes":"eHl6"}]""", json);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void SerializeParameters_NonFiniteFloat_ThrowsArgumentOutOfRange(float bad)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SqlParameterSerializer.SerializeParameters([bad]));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void SerializeParameters_NonFiniteDouble_ThrowsArgumentOutOfRange(double bad)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SqlParameterSerializer.SerializeParameters([bad]));
    }

    [Fact]
    public void SerializeParameters_UnsupportedObject_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => SqlParameterSerializer.SerializeParameters([new CustomUnsupportedType()]));
    }
}
