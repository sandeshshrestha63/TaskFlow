using System.Net;
using System.Net.Mail;
using Microsoft.AspNetCore.Identity.UI.Services;

namespace TaskFlow.Services
{
    // Sends email through whichever SMTP server the "Email" configuration names: Gmail, your hosting provider's server, etc.
    // Host, port, user and sender come from appsettings/environment; the password from user-secrets or an environment variable.
    public class SmtpEmailSender : IEmailSender
    {
        private readonly IConfigurationSection _settings;

        public SmtpEmailSender(IConfiguration configuration)
        {
            _settings = configuration.GetSection("Email");
        }

        // Email features (e.g. "Forgot password?") are hidden until a host is set.
        public static bool IsConfigured(IConfiguration configuration) =>
            !string.IsNullOrWhiteSpace(configuration["Email:Host"]);

        public async Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            // SmtpClient supports STARTTLS (port 587), not implicit SSL (port 465).
            using var client = new SmtpClient(_settings["Host"], _settings.GetValue("Port", 587))
            {
                EnableSsl = _settings.GetValue("EnableSsl", true),
                Credentials = new NetworkCredential(_settings["UserName"], _settings["Password"])
            };
            using var message = new MailMessage(
                new MailAddress(_settings["FromAddress"] ?? _settings["UserName"]!, _settings["FromName"] ?? "TaskFlow"),
                new MailAddress(email))
            {
                Subject = subject,
                Body = htmlMessage,
                IsBodyHtml = true
            };
            await client.SendMailAsync(message);
        }
    }
}
