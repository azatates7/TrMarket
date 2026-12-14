using System.Net;
using System.Net.Mail;
using System.Text;
using Microsoft.Extensions.Options;

namespace TrMarket.Logger.Email;

/// <summary>
/// Sends plain-text e-mail with System.Net.Mail; no extra NuGet package.
/// </summary>
/// <remarks>
/// Same as MatchForecast's SmtpEmailSender.
/// Port 587 (STARTTLS) works with EnableSsl; port 465 (implicit TLS) is not supported by SmtpClient.
/// SmtpClient.Timeout does not apply to SendMailAsync, so the timeout is enforced with a cancellation token.
/// </remarks>
/// <param name="options">SMTP settings.</param>
public sealed class SmtpEmailSender(IOptions<SmtpOptions> options)
{
    /// <summary>
    /// Sends one message to every address.
    /// </summary>
    /// <param name="to">Recipients.</param>
    /// <param name="subject">Subject line.</param>
    /// <param name="body">Plain-text body.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the server accepted the message; throws TimeoutException after TimeoutSeconds.</returns>
    public async Task SendAsync(IEnumerable<string> to, string subject, string body, CancellationToken ct)
    {
        var o = options.Value;
        var from = string.IsNullOrWhiteSpace(o.FromAddress) ? o.Username : o.FromAddress;

        using var message = new MailMessage
        {
            From = new MailAddress(from, o.FromName),
            Subject = subject,
            Body = body,
            SubjectEncoding = Encoding.UTF8,
            BodyEncoding = Encoding.UTF8
        };
        foreach (var address in to.Where(a => !string.IsNullOrWhiteSpace(a)))
        {
            message.To.Add(address);
        }

        using var client = new SmtpClient(o.Host, o.Port)
        {
            EnableSsl = o.EnableSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(o.Username, o.Password)
        };

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(o.TimeoutSeconds));
        try
        {
            await client.SendMailAsync(message, timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"SMTP send did not finish within {o.TimeoutSeconds} s ({o.Host}:{o.Port}).");
        }
    }
}
