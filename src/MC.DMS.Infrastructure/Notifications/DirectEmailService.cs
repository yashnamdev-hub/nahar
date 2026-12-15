using System.Net;
using System.Net.Mail;
using MC.DMS.SharedKernel.Result;
using Microsoft.Extensions.Configuration;

namespace MC.DMS.Infrastructure.Notifications;

/// <summary>
/// Direct email sending service using EmailSettings from appsettings.json.
/// Provides a simple SendEmailAsync method for ad-hoc email delivery.
/// </summary>
public sealed class DirectEmailService
{
    private readonly IConfiguration _configuration;

    public DirectEmailService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <summary>
    /// Sends an HTML email to the specified recipient.
    /// Reads SMTP configuration from EmailSettings section in appsettings.json.
    /// </summary>
    public async Task<Response> SendEmailAsync(string toEmail, string subject, string body)
    {
        try
        {
            var smtpServer = _configuration["EmailSettings:SmtpServer"];
            var smtpPort = int.Parse(_configuration["EmailSettings:SmtpPort"] ?? "587");
            var smtpUser = _configuration["EmailSettings:SmtpUser"];
            var smtpPass = _configuration["EmailSettings:SmtpPass"];
            var fromEmail = _configuration["EmailSettings:FromEmail"];

            if (string.IsNullOrEmpty(smtpServer) ||
                string.IsNullOrEmpty(smtpUser) ||
                string.IsNullOrEmpty(smtpPass))
            {
                return new Response
                {
                    Status = 500,
                    Message = "Email configuration missing in appsettings.json"
                };
            }

            using (var client = new SmtpClient(smtpServer, smtpPort))
            {
                client.Credentials = new NetworkCredential(smtpUser, smtpPass);
                client.EnableSsl = true;
                client.Timeout = 10000; // 10 second timeout

                var mailMessage = new MailMessage
                {
                    From = new MailAddress(fromEmail ?? smtpUser),
                    Subject = subject,
                    Body = body,
                    IsBodyHtml = true
                };

                mailMessage.To.Add(toEmail);

                await client.SendMailAsync(mailMessage);

                return new Response
                {
                    Status = 200,
                    Message = "Email sent successfully"
                };
            }
        }
        catch (Exception ex)
        {
            return new Response
            {
                Status = 500,
                Message = ex.ToString() // IMPORTANT: full error
            };
        }
    }
}
