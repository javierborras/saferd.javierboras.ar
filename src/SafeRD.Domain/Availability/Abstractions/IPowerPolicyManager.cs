namespace DetectorIot.Service.Domain.Abstractions;

public sealed record PowerPolicyActionResult(
    bool Succeeded,
    bool Changed,
    string? PreviousSchemeGuid,
    string? ActiveSchemeGuid,
    string Detail);

public interface IPowerPolicyManager
{
    bool IsEnabled { get; }
    Task<(string? SchemeGuid, string? SchemeName)> GetActiveSchemeAsync(CancellationToken cancellationToken);
    Task<PowerPolicyActionResult> SwitchToPowerSaverAsync(CancellationToken cancellationToken);
    Task<PowerPolicyActionResult> RestorePreviousSchemeAsync(string? previousSchemeGuid, CancellationToken cancellationToken);
}
