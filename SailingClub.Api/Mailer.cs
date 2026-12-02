using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;
namespace SailingClub.Api;

public class EmailOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    /// <summary>STARTTLS (normally port 587). Implicit TLS on port 465 is not supported by SmtpClient.</summary>
    public bool EnableSsl { get; set; } = true;
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromAddress { get; set; } = "";
    public string FromName { get; set; } = "Combs Sailing Club";
    /// <summary>Public address of this site, e.g. https://www.combssailingclub.co.uk. Required outside Development.</summary>
    public string BaseUrl { get; set; } = "";
    /// <summary>The boat park manager: told about requests for a space and about boats members remove.</summary>
    public string BoatParkAddress { get; set; } = "boatpark@combssailingclub.co.uk";
}

/// <summary>
/// Sends mail by SMTP. In Development with no SMTP host configured, the message is written to the log instead,
/// so the verification link can be copied from the console. Elsewhere, a missing host is an error.
/// </summary>
public class Mailer(IOptions<EmailOptions> options, IHostEnvironment env, ILogger<Mailer> log)
{
    private readonly EmailOptions o = options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(o.Host);

    public string BoatParkAddress => o.BoatParkAddress;

    public string? BaseUrl(HttpRequest request)
    {
        if (!string.IsNullOrWhiteSpace(o.BaseUrl)) return o.BaseUrl.TrimEnd('/');
        // Never trust the Host header for links in real emails.
        return env.IsDevelopment() ? $"{request.Scheme}://{request.Host}" : null;
    }

    public async Task SendAsync(string to, string subject, string body)
    {
        if (!IsConfigured)
        {
            if (env.IsDevelopment())
            {
                log.LogWarning("Email is not configured. Message to {To}\nSubject: {Subject}\n{Body}", to, subject, body);
                return;
            }
            throw new InvalidOperationException("Email is not configured (Email:Host).");
        }
        using var client = new SmtpClient(o.Host, o.Port) { EnableSsl = o.EnableSsl };
        if (!string.IsNullOrEmpty(o.User)) client.Credentials = new NetworkCredential(o.User, o.Password);
        using var msg = new MailMessage(new MailAddress(o.FromAddress, o.FromName), new MailAddress(to))
        {
            Subject = subject, Body = body, IsBodyHtml = false
        };
        await client.SendMailAsync(msg);
    }
}
