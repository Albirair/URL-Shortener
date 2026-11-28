using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace URLShortener.Contracts;

/// <summary>Request submitted to create a shortened URL.</summary>
public sealed record ShortenUrlRequest
{
    /// <summary>The absolute HTTP or HTTPS URL to shorten.</summary>
    [Required]
    [MaxLength(2048)]
    [ValidHttpUrl]
    public required string OriginalUrl { get; init; }
}

/// <summary>URL details returned by the management API.</summary>
public sealed record UrlDetailsResponse(
    long Id,
    string OriginalUrl,
    string ShortCode,
    string ShortUrl,
    long Visits,
    DateTimeOffset CreatedUtc);

/// <summary>Created URL integration event shared by the management and redirection services.</summary>
public sealed record UrlCreatedEvent(Guid EventId, long Id, string OriginalUrl, DateTimeOffset CreatedUtc);

/// <summary>Deleted URL integration event shared by the management and redirection services.</summary>
public sealed record UrlDeletedEvent(Guid EventId, long Id, DateTimeOffset DeletedUtc);

/// <summary>Visited short-code integration event shared by the redirection and management services.</summary>
public sealed record UrlVisitedEvent(Guid EventId, long Id, DateTimeOffset VisitedUtc);

/// <summary>Validates an absolute HTTP or HTTPS URL.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class ValidHttpUrlAttribute : ValidationAttribute
{
    /// <inheritdoc />
    public override bool IsValid(object? value)
    {
        if (value is not string text || string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (!Uri.IsWellFormedUriString(text, UriKind.Absolute))
        {
            return false;
        }

        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (character > 0x7f || character <= 0x20 || character == 0x7f)
            {
                return false;
            }

            if (character == '%')
            {
                if (index + 2 >= text.Length
                    || !Uri.IsHexDigit(text[index + 1])
                    || !Uri.IsHexDigit(text[index + 2]))
                {
                    return false;
                }

                index += 2;
                continue;
            }

            if (!IsRfc3986Character(character))
            {
                return false;
            }
        }

        return Uri.TryCreate(text, UriKind.Absolute, out var uri)
            && (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                || uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            && !string.IsNullOrWhiteSpace(uri.Host);
    }

    /// <inheritdoc />
    public override string FormatErrorMessage(string name) =>
        string.Format(CultureInfo.CurrentCulture, ErrorMessage ?? "{0} must be a valid RFC 3986 absolute HTTP or HTTPS URI.", name);

    private static bool IsRfc3986Character(char character) =>
        char.IsAsciiLetterOrDigit(character)
        || "-._~:/?#[]@!$&'()*+,;=".Contains(character);
}

/// <summary>Converts management database identifiers to and from fixed-width short codes.</summary>
public static class ShortCodeCodec
{
    /// <summary>The URL-safe alphabet used by short codes.</summary>
    internal const string Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz-_";
    /// <summary>The offset of the first digit in the alphabet.</summary>
    internal const int DigitsOffset = 0;
    /// <summary>The offset of the first uppercase letter in the alphabet.</summary>
    internal const int UppercaseOffset = 10;
    /// <summary>The offset of the first lowercase letter in the alphabet.</summary>
    internal const int LowercaseOffset = 36;
    /// <summary>The maximum number of characters in a short code.</summary>
    internal const int Capacity = 8;
    /// <summary>The number of representable short codes.</summary>
    internal const long CapacityLimit = 281_474_976_710_656;
    /// <summary>Encodes a non-negative URL identifier as an eight-character short code.</summary>
    public static string Encode(long id)
    {
        if (id < 0 || id >= CapacityLimit)
        {
            throw new ArgumentOutOfRangeException(nameof(id), id, "The identifier cannot be represented by an eight-character code.");
        }
        Span<char> code = stackalloc char[Capacity];
        for (var index = Capacity - 1; index >= 0; index--)
        {
            code[index] = Alphabet[(int)(id & 63)];
            id >>>= 6;
        }
        return new string(code);
    }
    /// <summary>Decodes a valid eight-character short code to its management identifier.</summary>
    public static bool TryDecode(ReadOnlySpan<char> code, out long id)
    {
        if (code.Length != Capacity)
        {
            id = -1;
            return false;
        }
        id = 0;
        foreach (var character in code)
        {
            int digit = character switch
            {
                >= '0' and <= '9' => DigitsOffset + (character - '0'),
                >= 'A' and <= 'Z' => UppercaseOffset + (character - 'A'),
                >= 'a' and <= 'z' => LowercaseOffset + (character - 'a'),
                '-' => 62,
                '_' => 63,
                _ => -1
            };
            if (digit < 0)
            {
                id = -1;
                return false;
            }
            id = (id << 6) | (long)digit;
        }
        return true;
    }
}
