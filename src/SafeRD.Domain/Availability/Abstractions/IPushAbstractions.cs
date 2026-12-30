using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Service.Domain.Abstractions;

public interface IVapidKeyProvider
{
    Task<VapidKeyPair> GetOrCreateKeysAsync(CancellationToken cancellationToken);
}

public interface IPushSubscriptionRepository
{
    Task<IReadOnlyList<PushSubscriptionRecord>> GetAllAsync(CancellationToken cancellationToken);
    Task UpsertAsync(PushSubscriptionRecord subscription, CancellationToken cancellationToken);
    Task DeleteByEndpointAsync(string endpoint, CancellationToken cancellationToken);
}

public interface IApiTokenProvider
{
    Task<string> GetOrCreateTokenAsync(CancellationToken cancellationToken);
}
