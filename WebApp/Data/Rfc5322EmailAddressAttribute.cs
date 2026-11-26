using System.ComponentModel.DataAnnotations;
using System.Net.Mail;

namespace URLShortener.WebApp.Data;

/// <summary>Validates an email address using .NET's RFC-compatible mail-address parser.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class Rfc5322EmailAddressAttribute : ValidationAttribute
{
    /// <inheritdoc />
    public override bool IsValid(object? value)
    {
        if (value is not string email || !MailAddress.TryCreate(email, out var parsed))
        {
            return false;
        }

        return string.Equals(parsed.Address, email, StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public override string FormatErrorMessage(string name) => $"{name} must be a valid email address.";
}
