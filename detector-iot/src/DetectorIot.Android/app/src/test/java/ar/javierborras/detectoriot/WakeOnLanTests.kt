package ar.javierborras.detectoriot

import ar.javierborras.detectoriot.data.JsonParsers
import ar.javierborras.detectoriot.network.WakeOnLanSender
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test

class WakeOnLanTests {

    @Test
    fun buildMagicPacket_handlesDashAndColonMacs() {
        val packetDash = WakeOnLanSender.buildMagicPacket("04-0E-3C-17-D0-84")
        val packetColon = WakeOnLanSender.buildMagicPacket("04:0e:3c:17:d0:84")

        assertEquals(102, packetDash.size)
        assertTrue(packetDash.contentEquals(packetColon))

        for (i in 0 until 6) {
            assertEquals(0xFF.toByte(), packetDash[i])
        }

        val expectedMac = byteArrayOf(0x04, 0x0E, 0x3C, 0x17, 0xD0.toByte(), 0x84.toByte())
        for (rep in 0 until 16) {
            for (j in 0 until 6) {
                assertEquals(expectedMac[j], packetDash[6 + rep * 6 + j])
            }
        }
    }

    @Test(expected = IllegalArgumentException::class)
    fun buildMagicPacket_rejectsInvalidMac() {
        WakeOnLanSender.buildMagicPacket("NOT-A-MAC")
    }

    @Test
    fun parseCloudStatus_parsesWolBlock() {
        val json = """
            {
              "hasReceivedHeartbeat": true,
              "isConnectionLost": true,
              "secondsSinceHeartbeat": 180,
              "machineName": "JAVIDESK",
              "homeState": "Online",
              "wol": {
                "macAddress": "04-0E-3C-17-D0-84",
                "broadcastAddress": "192.168.71.255",
                "port": 9,
                "relayOnline": true,
                "relayName": "Samsung SM-A10",
                "relayLocalIp": "192.168.68.120",
                "relaySecondsAgo": 5,
                "lastResult": {
                  "requestId": "abc123",
                  "completedUtc": "2026-12-22T05:00:00Z",
                  "succeeded": true,
                  "relayName": "Samsung SM-A10",
                  "detail": "Magic Packet enviado"
                }
              },
              "events": []
            }
        """.trimIndent()

        val parsed = JsonParsers.parseCloudStatus(json, 1000L)
        val wol = parsed.wolStatus
        assertNotNull(wol)
        assertEquals("04-0E-3C-17-D0-84", wol?.macAddress)
        assertEquals("192.168.71.255", wol?.broadcastAddress)
        assertTrue(wol?.relayOnline == true)
        assertEquals("Samsung SM-A10", wol?.relayName)
        assertEquals(true, wol?.lastResultSucceeded)
        assertEquals("Magic Packet enviado", wol?.lastResultDetail)
    }

    @Test
    fun parseWolPollResponse_handlesPendingAndEmpty() {
        val pending = JsonParsers.parseWolPollResponse(
            """
            {
              "hasPendingWake": true,
              "requestId": "req001",
              "macAddress": "04-0E-3C-17-D0-84",
              "broadcastAddress": "192.168.71.255",
              "port": 9,
              "requestedBy": "App Android"
            }
            """.trimIndent()
        )
        assertTrue(pending.hasPendingWake)
        assertEquals("req001", pending.requestId)
        assertEquals("04-0E-3C-17-D0-84", pending.macAddress)

        val empty = JsonParsers.parseWolPollResponse("""{"hasPendingWake": false}""")
        assertFalse(empty.hasPendingWake)
    }
}
