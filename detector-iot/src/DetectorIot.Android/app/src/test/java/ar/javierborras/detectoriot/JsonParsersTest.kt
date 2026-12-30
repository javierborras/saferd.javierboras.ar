package ar.javierborras.detectoriot

import ar.javierborras.detectoriot.data.JsonParsers
import ar.javierborras.detectoriot.model.DataSource
import ar.javierborras.detectoriot.model.EffectiveState
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class JsonParsersTest {

    @Test
    fun parseHomeStatusOnline() {
        val json = """
            {
              "state": "Online",
              "healthLabel": "Energía Normal",
              "activeCanaries": 5,
              "effectiveThresholdK": 3,
              "activePowerScheme": "Alto rendimiento",
              "gatewayUp": true,
              "cloudHeartbeatOk": true,
              "lastCheckUtc": "2026-12-20T19:00:00Z",
              "lastCheckSummary": "Router OK, canario #1 OK",
              "isOutageAcknowledged": false,
              "pushAlertCount": 0,
              "emailAlertCount": 0,
              "isChecking": false,
              "isScanning": false,
              "priorityQueue": [
                {
                  "ipAddress": "192.168.1.20",
                  "hostname": "shelly-living",
                  "reliabilityScore": 98.4,
                  "uptimePercent": 99.5,
                  "lastProbeUp": true
                }
              ],
              "recentEvents": [
                {
                  "timestampUtc": "2026-12-20T19:00:00Z",
                  "eventType": "CHECK_OK",
                  "severity": "Info",
                  "message": "Energía estable."
                }
              ]
            }
        """.trimIndent()

        val status = JsonParsers.parseHomeStatus(json, 1000L)
        assertEquals(DataSource.HOME, status.source)
        assertEquals(EffectiveState.ONLINE, status.state)
        assertEquals("Energía Normal", status.healthLabel)
        assertEquals(5, status.activeCanaries)
        assertEquals(3, status.effectiveThresholdK)
        assertEquals(1, status.priorityQueue.size)
        assertEquals("192.168.1.20", status.priorityQueue[0].ipAddress)
        assertEquals(1, status.recentEvents.size)
        assertFalse(status.isOutageAcknowledged)
    }

    @Test
    fun parseHomeStatusOutageAcknowledged() {
        val json = """
            {
              "state": "Outage",
              "healthLabel": "Corte de Luz",
              "activeCanaries": 5,
              "effectiveThresholdK": 3,
              "outageStartedUtc": "2026-12-20T19:10:00Z",
              "isOutageAcknowledged": true,
              "outageAcknowledgedBy": "App Android",
              "outageAcknowledgedUtc": "2026-12-20T19:12:00Z",
              "pushAlertCount": 2,
              "emailAlertCount": 1
            }
        """.trimIndent()

        val status = JsonParsers.parseHomeStatus(json, 2000L)
        assertEquals(EffectiveState.OUTAGE, status.state)
        assertTrue(status.isOutageAcknowledged)
        assertEquals("App Android", status.acknowledgedBy)
        assertEquals(2, status.pushAlertCount)
        assertEquals(1, status.emailAlertCount)
    }

    @Test
    fun parseCloudStatusConnectionLost() {
        val json = """
            {
              "hasReceivedHeartbeat": true,
              "lastHeartbeatUtc": "2026-12-20T19:00:00Z",
              "secondsSinceHeartbeat": 240,
              "machineName": "JAVIDESK",
              "homeState": "Online",
              "homeHealthLabel": "Energía Normal",
              "homeGatewayUp": true,
              "homeActiveCanaries": 4,
              "isConnectionLost": true,
              "connectionLostStartedUtc": "2026-12-20T19:03:00Z",
              "isEffectiveAcknowledged": false,
              "cloudPushAlertCount": 1,
              "cloudEmailAlertCount": 0,
              "events": [
                {
                  "timestampUtc": "2026-12-20T19:03:00Z",
                  "eventType": "CONNECTION_LOST",
                  "severity": "Critical",
                  "message": "Sin latido hace 3m."
                }
              ]
            }
        """.trimIndent()

        val status = JsonParsers.parseCloudStatus(json, 3000L)
        assertEquals(DataSource.CLOUD, status.source)
        assertEquals(EffectiveState.CONNECTION_LOST, status.state)
        assertTrue(status.summary.contains("JAVIDESK"))
        assertEquals("2026-12-20T19:03:00Z", status.outageStartedUtc)
        assertEquals(false, status.cloudHeartbeatOk)
        assertEquals(1, status.recentEvents.size)
    }

    @Test
    fun parseCloudStatusHealthyHeartbeat() {
        val json = """
            {
              "hasReceivedHeartbeat": true,
              "lastHeartbeatUtc": "2026-12-20T19:05:00Z",
              "secondsSinceHeartbeat": 15,
              "machineName": "JAVIDESK",
              "homeState": "Online",
              "homeHealthLabel": "Energía Normal",
              "homeActiveCanaries": 4,
              "isConnectionLost": false,
              "isEffectiveAcknowledged": false
            }
        """.trimIndent()

        val status = JsonParsers.parseCloudStatus(json, 4000L)
        assertEquals(DataSource.CLOUD, status.source)
        assertEquals(EffectiveState.ONLINE, status.state)
        assertEquals(true, status.cloudHeartbeatOk)
        assertTrue(status.summary.contains("Cloud Watchdog"))
    }
}
