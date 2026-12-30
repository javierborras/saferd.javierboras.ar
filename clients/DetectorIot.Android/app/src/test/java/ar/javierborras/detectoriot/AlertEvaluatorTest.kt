package ar.javierborras.detectoriot

import ar.javierborras.detectoriot.model.DataSource
import ar.javierborras.detectoriot.model.EffectiveState
import ar.javierborras.detectoriot.model.UnifiedStatus
import ar.javierborras.detectoriot.monitor.AlertDecision
import ar.javierborras.detectoriot.monitor.AlertEvaluator
import ar.javierborras.detectoriot.monitor.AlertTrackerState
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class AlertEvaluatorTest {

    private fun status(
        state: EffectiveState,
        source: DataSource = DataSource.HOME,
        outageStartedUtc: String? = null,
        ack: Boolean = false
    ) = UnifiedStatus(
        source = source,
        state = state,
        healthLabel = state.name,
        summary = "Resumen $state",
        outageStartedUtc = outageStartedUtc,
        isOutageAcknowledged = ack,
        fetchedAtEpochMs = 0L
    )

    @Test
    fun onlineToOutageFiresFirstAlarm() {
        val prev = AlertTrackerState(EffectiveState.ONLINE, 0L, 0, null)
        val res = AlertEvaluator.evaluate(
            prev,
            status(EffectiveState.OUTAGE, outageStartedUtc = "2026-12-20T19:00:00Z"),
            nowMs = 10_000L,
            reminderIntervalMs = 120_000L
        )
        assertTrue(res.decision is AlertDecision.FireOutageAlarm)
        assertEquals(1, (res.decision as AlertDecision.FireOutageAlarm).alertNumber)
        assertEquals(1, res.nextState.incidentAlertCount)
        assertEquals(10_000L, res.nextState.lastAlertSentMs)
    }

    @Test
    fun repeatedOutageBeforeReminderIntervalDoesNotSpam() {
        val prev = AlertTrackerState(EffectiveState.OUTAGE, 10_000L, 1, null)
        val res = AlertEvaluator.evaluate(
            prev,
            status(EffectiveState.OUTAGE, outageStartedUtc = "2026-12-20T19:00:00Z"),
            nowMs = 60_000L,
            reminderIntervalMs = 120_000L
        )
        assertTrue(res.decision is AlertDecision.None)
        assertEquals(1, res.nextState.incidentAlertCount)
    }

    @Test
    fun repeatedOutageAfterReminderIntervalFiresSecondAlarm() {
        val prev = AlertTrackerState(EffectiveState.OUTAGE, 10_000L, 1, null)
        val res = AlertEvaluator.evaluate(
            prev,
            status(EffectiveState.OUTAGE, outageStartedUtc = "2026-12-20T19:00:00Z"),
            nowMs = 130_000L,
            reminderIntervalMs = 120_000L
        )
        assertTrue(res.decision is AlertDecision.FireOutageAlarm)
        assertEquals(2, (res.decision as AlertDecision.FireOutageAlarm).alertNumber)
        assertEquals(2, res.nextState.incidentAlertCount)
    }

    @Test
    fun acknowledgedServerOrLocalCancelsAlarm() {
        val prev = AlertTrackerState(EffectiveState.OUTAGE, 10_000L, 1, null)
        val serverAck = AlertEvaluator.evaluate(
            prev,
            status(EffectiveState.OUTAGE, outageStartedUtc = "inc-1", ack = true),
            nowMs = 150_000L,
            reminderIntervalMs = 120_000L
        )
        assertTrue(serverAck.decision is AlertDecision.CancelOutageAlarm)

        val localAckPrev = AlertTrackerState(EffectiveState.OUTAGE, 10_000L, 1, "inc-1")
        val localAck = AlertEvaluator.evaluate(
            localAckPrev,
            status(EffectiveState.OUTAGE, outageStartedUtc = "inc-1", ack = false),
            nowMs = 150_000L,
            reminderIntervalMs = 120_000L
        )
        assertTrue(localAck.decision is AlertDecision.CancelOutageAlarm)
    }

    @Test
    fun connectionLostTriggersAlarm() {
        val prev = AlertTrackerState(EffectiveState.ONLINE, 0L, 0, null)
        val res = AlertEvaluator.evaluate(
            prev,
            status(EffectiveState.CONNECTION_LOST, source = DataSource.CLOUD, outageStartedUtc = "lost-1"),
            nowMs = 20_000L,
            reminderIntervalMs = 120_000L
        )
        assertTrue(res.decision is AlertDecision.FireOutageAlarm)
        assertTrue((res.decision as AlertDecision.FireOutageAlarm).isConnectionLost)
    }

    @Test
    fun outageToOnlineFiresRecoveryAndResetsCounters() {
        val prev = AlertTrackerState(EffectiveState.OUTAGE, 10_000L, 3, "inc-1")
        val res = AlertEvaluator.evaluate(
            prev,
            status(EffectiveState.ONLINE),
            nowMs = 200_000L,
            reminderIntervalMs = 120_000L
        )
        assertTrue(res.decision is AlertDecision.FireRecovery)
        assertEquals(0, res.nextState.incidentAlertCount)
        assertEquals(0L, res.nextState.lastAlertSentMs)
        assertNull(res.nextState.localAckIncidentKey)
    }

    @Test
    fun offlinePhoneDoesNotTriggerFalseAlarmOrWipeState() {
        val prev = AlertTrackerState(EffectiveState.ONLINE, 0L, 0, null)
        val res = AlertEvaluator.evaluate(
            prev,
            status(EffectiveState.UNKNOWN, source = DataSource.OFFLINE),
            nowMs = 50_000L,
            reminderIntervalMs = 120_000L
        )
        assertTrue(res.decision is AlertDecision.None)
        assertEquals(EffectiveState.ONLINE, res.nextState.lastState)
    }
}
