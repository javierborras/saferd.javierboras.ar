package ar.javierborras.detectoriot.network

import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.Inet4Address
import java.net.InetAddress
import java.net.NetworkInterface

data class WolSendResult(
    val succeeded: Boolean,
    val targetsSent: List<String>,
    val detail: String
)

object WakeOnLanSender {
    private const val DEFAULT_GLOBAL_BROADCAST = "255.255.255.255"

    fun parseMacBytes(mac: String): ByteArray? {
        val parts = mac.trim().split('-', ':').filter { it.isNotEmpty() }
        if (parts.size != 6) return null
        val bytes = ByteArray(6)
        for (i in 0 until 6) {
            val part = parts[i]
            if (part.length != 2) return null
            val parsed = part.toIntOrNull(16) ?: return null
            bytes[i] = parsed.toByte()
        }
        return bytes
    }

    fun normalizeMac(mac: String): String? {
        val bytes = parseMacBytes(mac) ?: return null
        return bytes.joinToString("-") { "%02X".format(it.toInt() and 0xFF) }
    }

    fun buildMagicPacket(mac: String): ByteArray {
        val macBytes = parseMacBytes(mac)
            ?: throw IllegalArgumentException("Dirección MAC inválida: $mac")

        val packet = ByteArray(6 + 16 * 6)
        for (i in 0 until 6) {
            packet[i] = 0xFF.toByte()
        }
        for (i in 0 until 16) {
            System.arraycopy(macBytes, 0, packet, 6 + i * 6, 6)
        }
        return packet
    }

    fun getLocalWifiIpv4(): String? {
        return runCatching {
            val interfaces = NetworkInterface.getNetworkInterfaces() ?: return@runCatching null
            for (nic in interfaces) {
                if (!nic.isUp || nic.isLoopback || nic.isVirtual) continue
                for (addr in nic.inetAddresses) {
                    if (addr is Inet4Address && !addr.isLoopbackAddress && addr.isSiteLocalAddress) {
                        return@runCatching addr.hostAddress
                    }
                }
            }
            null
        }.getOrNull()
    }

    fun discoverInterfaceBroadcasts(): List<String> {
        return runCatching {
            val result = LinkedHashSet<String>()
            val interfaces = NetworkInterface.getNetworkInterfaces() ?: return@runCatching emptyList()
            for (nic in interfaces) {
                if (!nic.isUp || nic.isLoopback || nic.isVirtual) continue
                for (ifAddr in nic.interfaceAddresses) {
                    val bcast = ifAddr.broadcast
                    if (bcast is Inet4Address && !bcast.isLoopbackAddress) {
                        bcast.hostAddress?.let { result.add(it) }
                    }
                }
            }
            result.toList()
        }.getOrDefault(emptyList())
    }

    fun sendMagicPacket(
        mac: String,
        broadcastAddress: String,
        port: Int = 9,
        bursts: Int = 3
    ): WolSendResult {
        val normalizedMac = normalizeMac(mac)
            ?: return WolSendResult(false, emptyList(), "MAC inválida: $mac")

        val packetBytes = try {
            buildMagicPacket(normalizedMac)
        } catch (e: Exception) {
            return WolSendResult(false, emptyList(), e.message ?: "Error armando Magic Packet")
        }

        val safePort = port.coerceIn(1, 65535)
        val safeBursts = bursts.coerceIn(1, 5)
        val targets = LinkedHashSet<String>()
        broadcastAddress.trim().takeIf { it.isNotEmpty() }?.let { targets.add(it) }
        targets.addAll(discoverInterfaceBroadcasts())
        targets.add(DEFAULT_GLOBAL_BROADCAST)

        val sentTargets = LinkedHashSet<String>()
        val errors = mutableListOf<String>()

        try {
            DatagramSocket().use { socket ->
                socket.broadcast = true
                for (round in 1..safeBursts) {
                    for (target in targets) {
                        try {
                            val address = InetAddress.getByName(target)
                            val datagram = DatagramPacket(packetBytes, packetBytes.size, address, safePort)
                            socket.send(datagram)
                            sentTargets.add(target)
                        } catch (e: Exception) {
                            if (round == 1) {
                                errors.add("$target: ${e.message ?: e.javaClass.simpleName}")
                            }
                        }
                    }
                    if (round < safeBursts) {
                        Thread.sleep(120L)
                    }
                }
            }
        } catch (e: Exception) {
            return WolSendResult(false, sentTargets.toList(), "Error de socket UDP: ${e.message ?: e.javaClass.simpleName}")
        }

        return if (sentTargets.isNotEmpty()) {
            WolSendResult(
                succeeded = true,
                targetsSent = sentTargets.toList(),
                detail = "Magic Packet enviado ($safeBursts×) a $normalizedMac vía ${sentTargets.joinToString(", ")}:$safePort"
            )
        } else {
            WolSendResult(
                succeeded = false,
                targetsSent = emptyList(),
                detail = errors.joinToString(" | ").ifBlank { "No se pudo enviar a ningún broadcast." }
            )
        }
    }
}
