using Microsoft.Extensions.Options;
using PortWatch.Domain.Models;

namespace PortWatch.Application;

public sealed class BanDecisionPolicy(IOptionsMonitor<PortWatchOptions> options)
    : BanDecisionPolicyRules(() => options.CurrentValue);
