namespace DetectorIot.Service.Domain.Models;

public sealed record VapidKeyPair(
    string PublicKey,
    string PrivateKey,
    string Subject);

public sealed record PushSubscriptionRecord(
    string Endpoint,
    string P256dh,
    string Auth,
    string? DeviceLabel,
    DateTimeOffset CreatedUtc);
