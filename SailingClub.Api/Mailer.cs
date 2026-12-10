using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;
namespace SailingClub.Api;

public class EmailOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    /// <summary>Encrypt the connection: TLS from the start on port 465, STARTTLS on any other port (normally 587).</summary>
    public bool EnableSsl { get; set; } = true;
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    public string FromAddress { get; set; } = "";
    public string FromName { get; set; } = "Combs Sailing Club";
    /// <summary>Where replies go, when the sender cannot take them (e.g. a DoNotReply address). Empty: replies go to the sender.</summary>
    public string ReplyTo { get; set; } = "";
    /// <summary>Public address of this site, e.g. https://www.combssailingclub.co.uk. Required outside Development.</summary>
    public string BaseUrl { get; set; } = "";
    /// <summary>The boat park manager: told about requests for a space and about boats members remove.</summary>
    public string BoatParkAddress { get; set; } = "boatpark@combssailingclub.co.uk";
    /// <summary>
    /// For testing: when set, every email the app sends goes to this address instead of its real recipient (members, applicants
    /// and the boat park manager alike). The subject is marked [TEST] and the body starts with who it was meant for.
    /// Leave empty in live use.
    /// </summary>
    public string TestRecipient { get; set; } = "";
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

    /// <summary>The testing address every email is redirected to (Email:TestRecipient), or null in live use.</summary>
    public string? TestRecipient => string.IsNullOrWhiteSpace(o.TestRecipient) ? null : o.TestRecipient.Trim();

    // Domains reserved for examples and testing (RFC 2606, RFC 6761): no mail can be delivered to them.
    private static readonly string[] ReservedDomains = ["example.com", "example.org", "example.net"];
    private static readonly string[] ReservedEndings = [".test", ".example", ".invalid", ".localhost"];

    /// <summary>True for an address on a domain reserved for examples and testing, such as name@example.com.</summary>
    public static bool IsReservedTestAddress(string address)
    {
        var at = address.LastIndexOf('@');
        if (at < 0) return false;
        var domain = address[(at + 1)..].Trim().TrimEnd('.').ToLowerInvariant();
        return ReservedDomains.Any(d => domain == d || domain.EndsWith("." + d))
            || ReservedEndings.Any(e => domain.EndsWith(e)) || domain is "test" or "example" or "invalid" or "localhost";
    }

    public async Task SendAsync(string to, string subject, string body)
    {
        if (TestRecipient is { } tester)
        {
            log.LogInformation("Email:TestRecipient is set: email for {To} sent to {Tester} instead", to, tester);
            subject = $"[TEST for {to}] {subject}";
            body = $"TEST EMAIL. In live use this would have gone to {to}.\n\n{body}";
            to = tester;
        }
        // Reserved test addresses (the demo members are on example.com) can never receive mail: sending to them would only
        // bounce and harm the sender's standing with the mail service, so they are skipped. After the TestRecipient
        // redirect, so in testing they still reach the tester.
        if (IsReservedTestAddress(to))
        {
            log.LogInformation("Email to {To} not sent: it is a reserved test address. Subject: {Subject}", to, subject);
            return;
        }
        if (!IsConfigured)
        {
            if (env.IsDevelopment())
            {
                log.LogWarning("Email is not configured. Message to {To}\nSubject: {Subject}\n{Body}", to, subject, body);
                return;
            }
            throw new InvalidOperationException("Email is not configured (Email:Host).");
        }
        using var msg = new MimeMessage();
        msg.From.Add(new MailboxAddress(o.FromName, o.FromAddress));
        msg.To.Add(MailboxAddress.Parse(to));
        if (!string.IsNullOrWhiteSpace(o.ReplyTo)) msg.ReplyTo.Add(new MailboxAddress(o.FromName, o.ReplyTo));
        msg.Subject = subject;
        msg.Body = new TextPart("plain") { Text = body };

        // Never fall back to an unencrypted connection when encryption is on: StartTls fails if the server does not offer it.
        var security = !o.EnableSsl ? SecureSocketOptions.None
            : o.Port == 465 ? SecureSocketOptions.SslOnConnect
            : SecureSocketOptions.StartTls;
        using var client = new SmtpClient { Timeout = 30_000 };
        await client.ConnectAsync(o.Host, o.Port, security);
        if (!string.IsNullOrEmpty(o.User)) await client.AuthenticateAsync(o.User, o.Password);
        await client.SendAsync(msg);
        await client.DisconnectAsync(true);
    }
}
