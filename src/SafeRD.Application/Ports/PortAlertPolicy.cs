using Microsoft.Extensions.Options;
using PortWatch.Domain.Abstractions;
using PortWatch.Domain.Models;

namespace PortWatch.Application;

public sealed class PortAlertPolicy(IOptionsMonitor<PortWatchOptions> options)
    : PortAlertPolicyRules(() => options.CurrentValue);
