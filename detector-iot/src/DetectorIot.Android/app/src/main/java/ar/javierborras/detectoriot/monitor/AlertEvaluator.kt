package ar.javierborras.detectoriot.monitor

import ar.javierborras.detectoriot.model.DataSource
import ar.javierborras.detectoriot.model.EffectiveState
import ar.javierborras.detectoriot.model.UnifiedStatus

data class AlertTrackerState(
    val lastState: EffectiveState,
    val lastAlertSentMs: Long,
    val incidentAlertCount: Int,
    val localAckIncidentKey: String?
)

sealed class AlertDecision {
    data object None : AlertDecision()
    data class FireOutageAlarm(
        val title: String,
        val body: String,
        val alertNumber: Int,
        val isConnectionLost: Boolean
    ) : AlertDecision()

    data class FireRecovery(
        val title: String,
        val body: String
    ) : AlertDecision()

    data object CancelOutageAlarm : AlertDecision()
}

data class EvaluationResult(
    val decision: AlertDecision,
    val nextState: AlertTrackerState
)

object AlertEvaluator {

    fun incidentKeyFor(status: UnifiedStatus): String {
        return status.outageStartedUtc?.takeIf { it.isNotBlank() } ?: status.state.name
    }

    fun evaluate(
        prev: AlertTrackerState,
        status: UnifiedStatus,
        nowMs: Long,
        reminderIntervalMs: Long
    ): EvaluationResult {
        // Avoid false positives or wiping state if the phone itself has no internet.
        if (status.source == DataSource.OFFLINE) {
            return EvaluationResult(AlertDecision.None, prev)
        }

        val incidentKey = incidentKeyFor(status)

        if (status.state.isCriticalOutage) {
            val isAck = status.isOutageAcknowledged ||
                (prev.localAckIncidentKey != null && prev.localAckIncidentKey == incidentKey)

            if (isAck) {
                return EvaluationResult(
                    AlertDecision.CancelOutageAlarm,
                    prev.copy(lastState = status.state)
                )
            }

            val isNewTransition = !prev.lastState.isCriticalOutage
            val reminderDue = (nowMs - prev.lastAlertSentMs) >= reminderIntervalMs

            return if (isNewTransition || reminderDue) {
                val nextCount = if (isNewTransition) 1 else prev.incidentAlertCount + 1
                val isConnectionLost = status.state == EffectiveState.CONNECTION_LOST
                val title = if (isConnectionLost) {
                    if (nextCount == 1) "⚠️ ¡Sin latido de casa! (#$nextCount)"
                    else "🚨 Sigue sin latido de casa (#$nextCount)"
                } else {
                    if (nextCount == 1) "⚡ ¡CORTE DE LUZ detectado! (#$nextCount)"
                    else "🚨 Corte de luz activo (#$nextCount)"
                }
                val body = if (isConnectionLost) {
                    "${status.summary} Tocá ENTENDIDO para silenciar esta alarma."
                } else {
                    "${status.summary} Tocá ENTENDIDO para silenciar esta alarma."
                }
                EvaluationResult(
                    AlertDecision.FireOutageAlarm(
                        title = title,
                        body = body,
                        alertNumber = nextCount,
                        isConnectionLost = isConnectionLost
                    ),
                    AlertTrackerState(
                        lastState = status.state,
                        lastAlertSentMs = nowMs,
                        incidentAlertCount = nextCount,
                        localAckIncidentKey = null
                    )
                )
            } else {
                EvaluationResult(
                    AlertDecision.None,
                    prev.copy(lastState = status.state)
                )
            }
        }

        if (status.state == EffectiveState.ONLINE) {
            val cleanState = AlertTrackerState(
                lastState = EffectiveState.ONLINE,
                lastAlertSentMs = 0L,
                incidentAlertCount = 0,
                localAckIncidentKey = null
            )
            return if (prev.lastState.isCriticalOutage || prev.lastState == EffectiveState.RECOVERING) {
                val body = if (prev.lastState == EffectiveState.CONNECTION_LOST) {
                    "Se restauró la conexión con tu casa. Estado actual: ${status.healthLabel}."
                } else {
                    "El suministro eléctrico volvió a la normalidad. ${status.summary}"
                }
                EvaluationResult(
                    AlertDecision.FireRecovery(
                        title = "✅ ¡Volvió la luz!",
                        body = body
                    ),
                    cleanState
                )
            } else {
                EvaluationResult(AlertDecision.None, cleanState)
            }
        }

        if (status.state == EffectiveState.RECOVERING && status.isOutageAcknowledged) {
            return EvaluationResult(
                AlertDecision.CancelOutageAlarm,
                prev.copy(lastState = status.state)
            )
        }

        return EvaluationResult(
            AlertDecision.None,
            prev.copy(lastState = status.state)
        )
    }
}
