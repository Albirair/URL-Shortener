using System.Net;
using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using URLShortener.WebApp.Data;

namespace URLShortener.WebApp.Components.Account;

internal sealed class SmtpIdentityEmailSender(IConfiguration configuration, IHostEnvironment environment) : IEmailSender<ApplicationUser>
{
    private readonly string host = configuration["Email:Smtp:Host"]
        ?? (environment.IsDevelopment()
            ? "localhost"
            : throw new InvalidOperationException("Email:Smtp:Host is required outside development."));
    private readonly int port = Math.Max(1, configuration.GetValue("Email:Smtp:Port", 1025));
    private readonly string from = configuration["Email:From"] ?? "noreply@urlshortener.local";
    private readonly string? username = configuration["Email:Smtp:Username"];
    private readonly string? password = configuration["Email:Smtp:Password"];
    private readonly bool enableSsl = configuration.GetValue("Email:Smtp:EnableSsl", false);

    public Task SendConfirmationLinkAsync(ApplicationUser user, string email, string confirmationLink) =>
        SendAsync(email, "Confirm your email", $"Please confirm your account by <a href='{confirmationLink}'>clicking here</a>.");

    public Task SendPasswordResetLinkAsync(ApplicationUser user, string email, string resetLink) =>
        SendAsync(email, "Reset your password", $"Please reset your password by <a href='{resetLink}'>clicking here</a>.");

    public Task SendPasswordResetCodeAsync(ApplicationUser user, string email, string resetCode) =>
        SendAsync(email, "Reset your password", $"Please reset your password using the following code: {WebUtility.HtmlEncode(resetCode)}");

    private async Task SendAsync(string recipient, string subject, string htmlBody)
    {
        using var message = new MailMessage(from, recipient, subject, htmlBody) { IsBodyHtml = true };
        using var client = new SmtpClient(host, port) { EnableSsl = enableSsl };
        if (!string.IsNullOrWhiteSpace(username))
        {
            client.Credentials = new NetworkCredential(username, password);
        }

        await client.SendMailAsync(message);
    }
}
