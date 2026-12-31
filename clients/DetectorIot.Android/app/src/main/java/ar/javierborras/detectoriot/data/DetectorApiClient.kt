package ar.javierborras.detectoriot.data

import ar.javierborras.detectoriot.model.CheckResult
import ar.javierborras.detectoriot.model.DataSource
import ar.javierborras.detectoriot.model.EffectiveState
import ar.javierborras.detectoriot.model.ScanResult
import ar.javierborras.detectoriot.model.UnifiedStatus
import ar.javierborras.detectoriot.model.WolPollResponse
import ar.javierborras.detectoriot.model.WolStatusInfo
import ar.javierborras.detectoriot.model.WolTriggerResult
import org.json.JSONObject
import java.io.BufferedReader
import java.io.InputStreamReader
import java.io.OutputStreamWriter
import java.net.HttpURLConnection
import java.net.URL

class UnauthorizedException(message: String) : Exception(message)

object DetectorApiClient {
    private const val HOME_CONNECT_TIMEOUT_MS = 6000
    private const val HOME_READ_TIMEOUT_MS = 8000
    private const val CLOUD_CONNECT_TIMEOUT_MS = 8000
    private const val CLOUD_READ_TIMEOUT_MS = 10000

    fun fetchUnifiedStatus(homeUrl: String, cloudUrl: String, token: String, cloudToken: String): UnifiedStatus {
        val nowMs = System.currentTimeMillis()
        val normalizedHome = PairingParser.normalizeBaseUrl(homeUrl)
        val normalizedCloud = PairingParser.normalizeBaseUrl(cloudUrl)

        var homeError: String? = null
        try {
            val response = request(
                urlStr = "$normalizedHome/api/status",
                method = "GET",
                token = token,
                connectTimeoutMs = HOME_CONNECT_TIMEOUT_MS,
                readTimeoutMs = HOME_READ_TIMEOUT_MS
            )
            if (response.code == 401) throw UnauthorizedException("Token rechazado por el servidor de casa (401).")
            if (response.code in 200..299) {
                return JsonParsers.parseHomeStatus(response.body, nowMs)
            }
            homeError = "Casa HTTP ${response.code}"
        } catch (e: UnauthorizedException) {
            throw e
        } catch (e: Exception) {
            homeError = "Casa: ${e.message ?: e.javaClass.simpleName}"
        }

        var cloudError: String? = null
        try {
            val response = request(
                urlStr = "$normalizedCloud/api/iot/status",
                method = "GET",
                token = cloudToken,
                connectTimeoutMs = CLOUD_CONNECT_TIMEOUT_MS,
                readTimeoutMs = CLOUD_READ_TIMEOUT_MS
            )
            if (response.code == 401) throw UnauthorizedException("Token rechazado por Cloud Watchdog (401).")
            if (response.code in 200..299) {
                return JsonParsers.parseCloudStatus(response.body, nowMs)
            }
            cloudError = "Cloud HTTP ${response.code}"
        } catch (e: UnauthorizedException) {
            throw e
        } catch (e: Exception) {
            cloudError = "Cloud: ${e.message ?: e.javaClass.simpleName}"
        }

        return UnifiedStatus(
            source = DataSource.OFFLINE,
            state = EffectiveState.UNKNOWN,
            healthLabel = "Sin conexión",
            summary = "No se pudo contactar ni a tu casa ni a Cloud Watchdog.",
            fetchedAtEpochMs = nowMs,
            errorMessage = listOfNotNull(homeError, cloudError).joinToString(" | ")
        )
    }

    fun triggerCheck(homeUrl: String, token: String): CheckResult {
        val url = "${PairingParser.normalizeBaseUrl(homeUrl)}/api/check"
        val response = request(url, "POST", token, HOME_CONNECT_TIMEOUT_MS, 25000, "{}")
        if (response.code == 401) throw UnauthorizedException("Token rechazado (401).")
        if (response.code !in 200..299) throw IllegalStateException("HTTP ${response.code}")
        return JsonParsers.parseCheckResult(response.body)
    }

    fun triggerScan(homeUrl: String, token: String): ScanResult {
        val url = "${PairingParser.normalizeBaseUrl(homeUrl)}/api/scan"
        val response = request(url, "POST", token, HOME_CONNECT_TIMEOUT_MS, 45000, "{}")
        if (response.code == 401) throw UnauthorizedException("Token rechazado (401).")
        if (response.code !in 200..299) throw IllegalStateException("HTTP ${response.code}")
        return JsonParsers.parseScanResult(response.body)
    }

    fun acknowledgeOutage(
        homeUrl: String,
        cloudUrl: String,
        token: String,
        cloudToken: String,
        source: String = "App Android"
    ): Pair<Boolean, String> {
        val payload = JSONObject().put("source", source).toString()
        val confirmedAt = mutableListOf<String>()
        val errors = mutableListOf<String>()

        try {
            val res = request(
                "${PairingParser.normalizeBaseUrl(homeUrl)}/api/outage/ack",
                "POST",
                token,
                HOME_CONNECT_TIMEOUT_MS,
                HOME_READ_TIMEOUT_MS,
                payload
            )
            if (res.code in 200..299) confirmedAt.add("Casa")
            else errors.add("Casa HTTP ${res.code}")
        } catch (e: Exception) {
            errors.add("Casa sin respuesta")
        }

        try {
            val res = request(
                "${PairingParser.normalizeBaseUrl(cloudUrl)}/api/iot/ack",
                "POST",
                cloudToken,
                CLOUD_CONNECT_TIMEOUT_MS,
                CLOUD_READ_TIMEOUT_MS,
                payload
            )
            if (res.code in 200..299) confirmedAt.add("Cloud Watchdog")
            else errors.add("Cloud HTTP ${res.code}")
        } catch (e: Exception) {
            errors.add("Cloud sin respuesta")
        }

        return if (confirmedAt.isNotEmpty()) {
            true to "Confirmado en ${confirmedAt.joinToString(" y ")}."
        } else {
            false to (errors.joinToString(" | ").ifBlank { "No se pudo confirmar." })
        }
    }

    fun fetchCloudWolStatus(cloudUrl: String, token: String): WolStatusInfo? {
        val url = "${PairingParser.normalizeBaseUrl(cloudUrl)}/api/iot/status"
        val res = request(url, "GET", token, CLOUD_CONNECT_TIMEOUT_MS, CLOUD_READ_TIMEOUT_MS)
        if (res.code == 401) throw UnauthorizedException("Token rechazado por Cloud Watchdog (401).")
        if (res.code !in 200..299) return null
        return JsonParsers.parseWolStatus(res.body)
    }

    fun requestRemoteWake(
        cloudUrl: String,
        token: String,
        mac: String,
        broadcast: String,
        port: Int,
        source: String = "App Android"
    ): WolTriggerResult {
        val url = "${PairingParser.normalizeBaseUrl(cloudUrl)}/api/iot/wake"
        val payload = JSONObject()
            .put("source", source)
            .put("macAddress", mac.trim())
            .put("broadcastAddress", broadcast.trim())
            .put("port", port.coerceIn(1, 65535))
            .toString()
        val res = request(url, "POST", token, CLOUD_CONNECT_TIMEOUT_MS, CLOUD_READ_TIMEOUT_MS, payload)
        if (res.code == 401) throw UnauthorizedException("Token rechazado por Cloud Watchdog (401).")
        if (res.code !in 200..299) throw IllegalStateException("HTTP ${res.code}: ${res.body}")
        return JsonParsers.parseWolTriggerResult(res.body)
    }

    fun pollWakeCommand(
        cloudUrl: String,
        token: String,
        relayName: String,
        localIp: String?
    ): WolPollResponse {
        val url = "${PairingParser.normalizeBaseUrl(cloudUrl)}/api/iot/wake/poll"
        val payload = JSONObject()
            .put("relayName", relayName)
            .apply { if (!localIp.isNullOrBlank()) put("localIp", localIp) }
            .toString()
        val res = request(url, "POST", token, CLOUD_CONNECT_TIMEOUT_MS, CLOUD_READ_TIMEOUT_MS, payload)
        if (res.code == 401) throw UnauthorizedException("Token rechazado por Cloud Watchdog (401).")
        if (res.code !in 200..299) throw IllegalStateException("HTTP ${res.code}")
        return JsonParsers.parseWolPollResponse(res.body)
    }

    fun reportWakeResult(
        cloudUrl: String,
        token: String,
        requestId: String,
        succeeded: Boolean,
        relayName: String,
        detail: String
    ): Boolean {
        val url = "${PairingParser.normalizeBaseUrl(cloudUrl)}/api/iot/wake/result"
        val payload = JSONObject()
            .put("requestId", requestId)
            .put("succeeded", succeeded)
            .put("relayName", relayName)
            .put("detail", detail)
            .toString()
        val res = request(url, "POST", token, CLOUD_CONNECT_TIMEOUT_MS, CLOUD_READ_TIMEOUT_MS, payload)
        return res.code in 200..299
    }

    private data class HttpResponse(val code: Int, val body: String)

    private fun request(
        urlStr: String,
        method: String,
        token: String,
        connectTimeoutMs: Int,
        readTimeoutMs: Int,
        jsonBody: String? = null
    ): HttpResponse {
        val conn = (URL(urlStr).openConnection() as HttpURLConnection).apply {
            instanceFollowRedirects = false
            requestMethod = method
            connectTimeout = connectTimeoutMs
            readTimeout = readTimeoutMs
            useCaches = false
            setRequestProperty("X-Api-Token", token)
            setRequestProperty("Accept", "application/json")
            setRequestProperty("Cache-Control", "no-cache")
            setRequestProperty("User-Agent", "DetectorIot-Android/1.0")
            if (jsonBody != null) {
                doOutput = true
                setRequestProperty("Content-Type", "application/json; charset=UTF-8")
            }
        }
        return try {
            if (jsonBody != null) {
                OutputStreamWriter(conn.outputStream, Charsets.UTF_8).use { writer ->
                    writer.write(jsonBody)
                    writer.flush()
                }
            }
            val code = conn.responseCode
            val stream = if (code in 200..299) conn.inputStream else conn.errorStream
            val body = if (stream != null) {
                BufferedReader(InputStreamReader(stream, Charsets.UTF_8)).use { it.readText() }
            } else {
                ""
            }
            HttpResponse(code, body)
        } finally {
            conn.disconnect()
        }
    }
}
