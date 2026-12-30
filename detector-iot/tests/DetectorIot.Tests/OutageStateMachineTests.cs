using DetectorIot.Service.Application;
using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Models;

namespace DetectorIot.Tests;

public sealed class OutageStateMachineTests
{
    private static OutageStateMachine CreateMachine(int minCanaries = 2, int recoveryRequired = 2) =>
        new(new StaticOptionsMonitor<MonitorOptions>(new MonitorOptions
        {
            MinimumCanariesForOutage = minCanaries,
            RecoveryCanariesRequired = recoveryRequired,
            FailureThresholdK = 5
        }));

    [Fact]
    public void GatewayDown_TransitionsToNetworkDownWithoutOutageAlert()
    {
        var sm = CreateMachine();
        var result = sm.EvaluateCascadeResult(MonitorState.Online, gatewayUp: false, activeQueueCount: 5, thresholdK: 5, upCount: 0, downCount: 5, fastConfirmFailed: false);

        Assert.Equal(MonitorState.NetworkDown, result.NextState);
        Assert.False(result.ShouldTriggerOutageAlert);
    }

    [Fact]
    public void AllKFailedAndFastConfirmFailed_TriggersOutageAlert()
    {
        var sm = CreateMachine();
        var result = sm.EvaluateCascadeResult(MonitorState.Online, gatewayUp: true, activeQueueCount: 6, thresholdK: 5, upCount: 0, downCount: 5, fastConfirmFailed: true);

        Assert.Equal(MonitorState.Outage, result.NextState);
        Assert.True(result.StateChanged);
        Assert.True(result.ShouldTriggerOutageAlert);
    }

    [Fact]
    public void OutageRecovery_RequiresConfiguredCanariesBeforeOnlineAndAlert()
    {
        var sm = CreateMachine(recoveryRequired: 2);

        var partial = sm.EvaluateCascadeResult(MonitorState.Outage, gatewayUp: true, activeQueueCount: 5, thresholdK: 5, upCount: 1, downCount: 4, fastConfirmFailed: false);
        Assert.Equal(MonitorState.Recovering, partial.NextState);
        Assert.False(partial.ShouldTriggerRecoveryAlert);

        var recovered = sm.EvaluateCascadeResult(MonitorState.Recovering, gatewayUp: true, activeQueueCount: 5, thresholdK: 5, upCount: 2, downCount: 0, fastConfirmFailed: false);
        Assert.Equal(MonitorState.Online, recovered.NextState);
        Assert.True(recovered.ShouldTriggerRecoveryAlert);
    }

    [Fact]
    public void GatewayDownDuringConfirmedOutage_StaysInOutageInsteadOfNetworkDown()
    {
        var sm = CreateMachine(recoveryRequired: 2);

        var duringOutage = sm.EvaluateCascadeResult(MonitorState.Outage, gatewayUp: false, activeQueueCount: 5, thresholdK: 5, upCount: 0, downCount: 5, fastConfirmFailed: false);
        Assert.Equal(MonitorState.Outage, duringOutage.NextState);
        Assert.False(duringOutage.StateChanged);
        Assert.False(duringOutage.ShouldTriggerOutageAlert);

        var duringRecovering = sm.EvaluateCascadeResult(MonitorState.Recovering, gatewayUp: false, activeQueueCount: 5, thresholdK: 5, upCount: 0, downCount: 5, fastConfirmFailed: false);
        Assert.Equal(MonitorState.Outage, duringRecovering.NextState);
        Assert.True(duringRecovering.StateChanged);
    }
}
