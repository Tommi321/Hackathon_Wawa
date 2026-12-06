using System.Net;
using System.Net.Mail;

namespace Hackathon_Wawa.Api.Services;

public class ConfirmationMail(IConfiguration config, IWebHostEnvironment environment, ILogger<ConfirmationMail> logger)
{
    public async Task<bool> SendAsync(string email, string code)
    {
        var host = config["Smtp:Host"];
        var from = config["Smtp:From"];
        using var smtp = new SmtpClient();

        var deliveryConfigured = !string.IsNullOrWhiteSpace(host) && !string.IsNullOrWhiteSpace(from);
        if (deliveryConfigured)
        {
            smtp.Host = host!;
            smtp.Port = config.GetValue("Smtp:Port", 587);
            smtp.EnableSsl = true;
            if (config["Smtp:Username"] is { Length: > 0 } username)
                smtp.Credentials = new NetworkCredential(username, config["Smtp:Password"]);
        }
        else if (environment.IsDevelopment())
        {
            var outbox = config["Smtp:PickupDirectory"] ?? Path.Combine(Path.GetTempPath(), "tarcza-mail");
            Directory.CreateDirectory(outbox);
            smtp.DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory;
            smtp.PickupDirectoryLocation = outbox;
            from = "tarcza@localhost";
            logger.LogInformation("Wiadomość testowa trafi do {Outbox}", outbox);
        }
        else
        {
            throw new SmtpException("Brak konfiguracji serwera SMTP.");
        }

        using var message = new MailMessage(from!, email, "Kod potwierdzający adres e-mail",
            $"Twój kod potwierdzający w aplikacji Tarcza: {code}\n\nKod jest ważny 30 minut. Wpisz go w aplikacji.");
        await smtp.SendMailAsync(message);
        return deliveryConfigured;
    }
}
