using DetectorIot.Service.Configuration;
using DetectorIot.Service.Domain.Abstractions;
using DetectorIot.Service.Domain.Models;
using Microsoft.Extensions.Options;

namespace DetectorIot.Service.Application;

public sealed class OutageStateMachine : IOutageStateMachine
{
    private readonly IOptionsMonitor<MonitorOptions> _options;

    public OutageStateMachine(IOptionsMonitor<MonitorOptions> options)
    {
        _options = options;
    }

    public StateTransitionResult EvaluateCascadeResult(
        MonitorState currentState,
        bool gatewayUp,
        int activeQueueCount,
        int thresholdK,
        int upCount,
        int downCount,
        bool fastConfirmFailed)
    {
        var opts = _options.CurrentValue;

        if (!gatewayUp)
        {
            // Never discard an already confirmed outage just because the router/UPS also lost power.
            if (currentState is MonitorState.Outage or MonitorState.Recovering)
            {
                return new StateTransitionResult(
                    MonitorState.Outage,
                    currentState != MonitorState.Outage,
                    false,
                    false,
                    "Corte en curso: gateway local inaccesible (posible caída de router/UPS durante el corte).");
            }

            var changed = currentState != MonitorState.NetworkDown;
            return new StateTransitionResult(
                MonitorState.NetworkDown,
                changed,
                false,
                false,
                "Gateway local inaccesible: se descarta corte de luz (posible caída de Wi-Fi/red local).");
        }

        if (activeQueueCount == 0)
        {
            return new StateTransitionResult(
                currentState == MonitorState.NetworkDown ? MonitorState.Online : currentState,
                currentState == MonitorState.NetworkDown,
                false,
                false,
                "Sin canarios activos en la cola; ejecute un escaneo LAN.");
        }

        // Recovery path when currently in Outage or Recovering
        if (currentState is MonitorState.Outage or MonitorState.Recovering)
        {
            var requiredRecoveries = Math.Min(Math.Max(1, opts.RecoveryCanariesRequired), activeQueueCount);
            if (upCount >= requiredRecoveries)
            {
                return new StateTransitionResult(
                    MonitorState.Online,
                    true,
                    false,
                    true,
                    $"Recuperación confirmada: {upCount} canario(s) volvieron a responder.");
            }

            if (upCount > 0)
            {
                return new StateTransitionResult(
                    MonitorState.Recovering,
                    currentState != MonitorState.Recovering,
                    false,
                    false,
                    $"Recuperando: {upCount}/{requiredRecoveries} canarios activos.");
            }

            return new StateTransitionResult(
                MonitorState.Outage,
                currentState != MonitorState.Outage,
                false,
                false,
                $"Corte en curso: {downCount} canarios sin respuesta.");
        }

        // Normal Online / Suspect / NetworkDown -> Online path
        if (upCount > 0)
        {
            var changed = currentState != MonitorState.Online;
            return new StateTransitionResult(
                MonitorState.Online,
                changed,
                false,
                false,
                $"Energía normal: canario respondió UP (probes caídos previos: {downCount}).");
        }

        // All probed canaries up to K failed and gateway is UP
        var minCanaries = Math.Max(1, opts.MinimumCanariesForOutage);
        if (activeQueueCount < minCanaries)
        {
            return new StateTransitionResult(
                MonitorState.Suspect,
                currentState != MonitorState.Suspect,
                false,
                false,
                $"Solo hay {activeQueueCount} canario(s) activo(s) (mínimo requerido: {minCanaries}); marcado en sospecha sin disparar corte.");
        }

        if (downCount >= thresholdK && fastConfirmFailed)
        {
            return new StateTransitionResult(
                MonitorState.Outage,
                true,
                true,
                false,
                $"CORTE DE LUZ CONFIRMADO: {downCount}/{thresholdK} canarios consecutivos sin respuesta y re-verificación fallida (gateway UP).");
        }

        return new StateTransitionResult(
            MonitorState.Suspect,
            currentState != MonitorState.Suspect,
            false,
            false,
            $"Sospecha de corte: {downCount}/{thresholdK} canarios sin respuesta.");
    }
}
