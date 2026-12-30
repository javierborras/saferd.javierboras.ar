using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Service.Domain.Abstractions;

public interface IPortWatchClient
{
    Task<PortWatchStatusDto> GetStatusAsync(CancellationToken cancellationToken);
}

public interface IPortWatchIntegrationService
{
    Task<PortWatchStatusDto> GetStatusAsync(CancellationToken cancellationToken);
    Task IngestAsync(PortWatchIngestRequest request, CancellationToken cancellationToken);
}
