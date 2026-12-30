using System.Diagnostics.Eventing.Reader;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using PortWatch.Domain.Abstractions;
using PortWatch.Domain.Models;

namespace PortWatch.Infrastructure.Security;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class EventLogFailedLogonReader : IFailedLogonReader
{
    private readonly ILogger<EventLogFailedLogonReader> _logger;

    public EventLogFailedLogonReader(ILogger<EventLogFailedLogonReader> logger)
    {
        _logger = logger;
    }

    public IReadOnlyList<FailedLogonAttempt> ReadAfter(long lastRecordId, int maxEvents)
    {
        var attempts = new List<FailedLogonAttempt>();
        try
        {
            var query = new EventLogQuery("Security", PathType.LogName, "*[System[(EventID=4625)]]")
            {
                ReverseDirection = true
            };

            using var reader = new EventLogReader(query);
            for (var i = 0; i < maxEvents; i++)
            {
                using var record = reader.ReadEvent();
                if (record is null)
                {
                    break;
                }

                var recordId = record.RecordId ?? 0;
                if (recordId <= lastRecordId)
                {
                    break;
                }

                var parsed = TryParse(record, recordId);
                if (parsed is not null)
                {
                    attempts.Add(parsed);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "No se pudo leer el log Security para Event ID 4625.");
        }

        attempts.Reverse();
        return attempts;
    }

    private static FailedLogonAttempt? TryParse(EventRecord record, long recordId)
    {
        try
        {
            var xml = XDocument.Parse(record.ToXml());
            XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
            var data = xml.Descendants(ns + "Data")
                .ToDictionary(x => x.Attribute("Name")?.Value ?? string.Empty, x => x.Value);

            data.TryGetValue("IpAddress", out var ip);
            data.TryGetValue("TargetUserName", out var user);
            data.TryGetValue("LogonType", out var logonType);

            return new FailedLogonAttempt(
                recordId,
                record.TimeCreated?.ToUniversalTime() ?? DateTime.UtcNow,
                ip ?? string.Empty,
                user,
                logonType);
        }
        catch
        {
            return null;
        }
    }
}

