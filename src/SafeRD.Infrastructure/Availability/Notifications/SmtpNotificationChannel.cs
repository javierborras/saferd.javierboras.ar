using System.Net;
using System.Net.Mail;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Infrastructure.Notifications;

public sealed class SmtpNotificationChannel : INotificationChannel
{
    private readonly IOptionsMonitor<SmtpOptions> _options;
    private readonly ILogger<SmtpNotificationChannel> _logger;

    public SmtpNotificationChannel(IOptionsMonitor<SmtpOptions> options, ILogger<SmtpNotificationChannel> logger)
    {
        _options = options;
        _logger = logger;
    }

    public string ChannelName => "SMTP";

    public bool IsEnabled
    {
        get
        {
            var o = _options.CurrentValue;
            return o.Enabled &&
                   !string.IsNullOrWhiteSpace(o.Host) &&
                   !string.IsNullOrWhiteSpace(o.Username) &&
                   !string.IsNullOrWhiteSpace(o.Password) &&
                   !string.IsNullOrWhiteSpace(o.FromAddress) &&
                   !string.IsNullOrWhiteSpace(o.ToAddress);
        }
    }

    public async Task SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        var opts = _options.CurrentValue;
        if (!IsEnabled)
        {
            _logger.LogWarning("Canal SMTP deshabilitado o sin credenciales configuradas. Se omite envío: {Subject}", message.Subject);
            return;
        }

        using var client = new SmtpClient(opts.Host, opts.Port)
        {
            EnableSsl = opts.EnableSsl,
            Timeout = opts.TimeoutMs,
            Credentials = new NetworkCredential(opts.Username, opts.Password)
        };

        using var mail = new MailMessage(opts.FromAddress, opts.ToAddress, message.Subject, message.Body)
        {
            IsBodyHtml = false
        };

        await client.SendMailAsync(mail, cancellationToken);
        _logger.LogInformation("Correo SMTP enviado a {To} | Asunto: {Subject}", opts.ToAddress, message.Subject);
    }
}
