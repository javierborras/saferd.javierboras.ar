using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Application;

public sealed class OutageStateMachine(IOptionsMonitor<MonitorOptions> options)
    : OutageStateMachineRules(() => options.CurrentValue);
