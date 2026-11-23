using URLShortener.Contracts;

namespace URLShortener.Contracts.Tests;

public sealed class ShortCodeCodecTests
{
    [Theory]
    [InlineData(0L, "00000000")]
    [InlineData(1L, "00000001")]
    [InlineData(63L, "0000000_")]
    [InlineData(64L, "00000010")]
    [InlineData(281474976710655L, "________")]
    public void EncodeAndDecodeRoundTrip(long id, string expected)
    {
        var shortCode = ShortCodeCodec.Encode(id);

        Assert.Equal(expected, shortCode);
        Assert.True(ShortCodeCodec.TryDecode(shortCode, out var decodedId));
        Assert.Equal(id, decodedId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1234567")]
    [InlineData("123456789")]
    [InlineData("0000000/")]
    [InlineData("0000000 ")]
    public void TryDecodeRejectsInvalidCodes(string shortCode)
    {
        Assert.False(ShortCodeCodec.TryDecode(shortCode, out _));
    }

    [Fact]
    public void EncodeRejectsIdentifiersOutsideTheAlphabetCapacity()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ShortCodeCodec.Encode(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShortCodeCodec.Encode(ShortCodeCodec.CapacityLimit));
    }

    [Theory]
    [InlineData("http://example.com")]
    [InlineData("https://example.com/path?query=value#fragment")]
    [InlineData("https://example.com/a%20b")]
    public void UrlValidationAcceptsAbsoluteRfc3986HttpUris(string value)
    {
        Assert.True(new ValidHttpUrlAttribute().IsValid(value));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("//example.com/path")]
    [InlineData("https://example.com/a b")]
    [InlineData("https://example.com/%GG")]
    [InlineData("https://exämple.com/")]
    public void UrlValidationRejectsInvalidOrNonHttpUris(string value)
    {
        Assert.False(new ValidHttpUrlAttribute().IsValid(value));
    }
}
