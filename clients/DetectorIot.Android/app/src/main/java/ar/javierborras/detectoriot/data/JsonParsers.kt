package ar.javierborras.detectoriot.data

import ar.javierborras.detectoriot.model.CanaryItem
import ar.javierborras.detectoriot.model.CheckResult
import ar.javierborras.detectoriot.model.DataSource
import ar.javierborras.detectoriot.model.EffectiveState
import ar.javierborras.detectoriot.model.EventItem
import ar.javierborras.detectoriot.model.ScanResult
import ar.javierborras.detectoriot.model.UnifiedStatus
import ar.javierborras.detectoriot.model.WolPollResponse
import ar.javierborras.detectoriot.model.WolStatusInfo
import ar.javierborras.detectoriot.model.WolTriggerResult
import org.json.JSONArray
import org.json.JSONObject

object JsonParsers {

    fun parseHomeStatus(jsonText: String, nowMs: Long): UnifiedStatus {
        val obj = JSONObject(jsonText)
        val state = mapMonitorState(obj.optStringOrNull("state"))
        val healthLabel = obj.optStringOrNull("healthLabel") ?: defaultLabel(state)
        val summary = obj.optStringOrNull("lastCheckSummary") ?: "Monitoreo activo"

        val canaries = parseCanaries(obj.optJSONArray("priorityQueue"))
        val events = parseEvents(obj.optJSONArray("recentEvents"))

        return UnifiedStatus(
            source = DataSource.HOME,
            state = state,
            healthLabel = healthLabel,
            summary = summary,
            activeCanaries = obj.optIntOrNull("activeCanaries"),
            effectiveThresholdK = obj.optIntOrNull("effectiveThresholdK"),
            activePowerScheme = obj.optStringOrNull("activePowerScheme"),
            gatewayUp = obj.optBooleanOrNull("gatewayUp"),
            cloudHeartbeatOk = obj.optBooleanOrNull("cloudHeartbeatOk"),
            secondsSinceHeartbeat = null,
            lastCheckUtc = obj.optStringOrNull("lastCheckUtc"),
            outageStartedUtc = obj.optStringOrNull("outageStartedUtc"),
            isOutageAcknowledged = obj.optBoolean("isOutageAcknowledged", false),
            acknowledgedBy = obj.optStringOrNull("outageAcknowledgedBy"),
            acknowledgedUtc = obj.optStringOrNull("outageAcknowledgedUtc"),
            pushAlertCount = obj.optInt("pushAlertCount", 0),
            emailAlertCount = obj.optInt("emailAlertCount", 0),
            isChecking = obj.optBoolean("isChecking", false),
            isScanning = obj.optBoolean("isScanning", false),
            priorityQueue = canaries,
            recentEvents = events,
            fetchedAtEpochMs = nowMs
        )
    }

    fun parseCloudStatus(jsonText: String, nowMs: Long): UnifiedStatus {
        val obj = JSONObject(jsonText)
        val isConnectionLost = obj.optBoolean("isConnectionLost", false)
        val hasHeartbeat = obj.optBoolean("hasReceivedHeartbeat", false)
        val secondsSince = obj.optIntOrNull("secondsSinceHeartbeat")
        val machineName = obj.optStringOrNull("machineName") ?: "Casa"
        val homeState = mapMonitorState(obj.optStringOrNull("homeState"))
        val homeHealthLabel = obj.optStringOrNull("homeHealthLabel") ?: defaultLabel(homeState)

        val state: EffectiveState
        val healthLabel: String
        val summary: String
        val outageStartedUtc: String?

        if (isConnectionLost) {
            state = EffectiveState.CONNECTION_LOST
            healthLabel = "SIN LATIDO DE CASA (Posible corte)"
            summary = if (secondsSince != null) {
                "$machineName no responde hace ${formatSeconds(secondsSince)} (detectado por Cloud Watchdog)."
            } else {
                "$machineName dejó de enviar latidos (detectado por Cloud Watchdog)."
            }
            outageStartedUtc = obj.optStringOrNull("connectionLostStartedUtc")
                ?: obj.optStringOrNull("homeOutageStartedUtc")
        } else if (!hasHeartbeat) {
            state = EffectiveState.UNKNOWN
            healthLabel = "Esperando primer latido"
            summary = "Cloud Watchdog activo, aún sin datos de casa."
            outageStartedUtc = null
        } else {
            state = homeState
            healthLabel = homeHealthLabel
            val hbText = secondsSince?.let { "hace ${formatSeconds(it)}" } ?: "reciente"
            summary = "Último latido de $machineName $hbText (vía Cloud Watchdog)."
            outageStartedUtc = obj.optStringOrNull("homeOutageStartedUtc")
        }

        val events = parseEvents(obj.optJSONArray("events"))

        return UnifiedStatus(
            source = DataSource.CLOUD,
            state = state,
            healthLabel = healthLabel,
            summary = summary,
            activeCanaries = obj.optIntOrNull("homeActiveCanaries"),
            effectiveThresholdK = null,
            activePowerScheme = null,
            gatewayUp = obj.optBooleanOrNull("homeGatewayUp"),
            cloudHeartbeatOk = !isConnectionLost && hasHeartbeat,
            secondsSinceHeartbeat = secondsSince,
            lastCheckUtc = obj.optStringOrNull("lastHeartbeatUtc"),
            outageStartedUtc = outageStartedUtc,
            isOutageAcknowledged = obj.optBoolean("isEffectiveAcknowledged", false),
            acknowledgedBy = obj.optStringOrNull("acknowledgedBy"),
            acknowledgedUtc = obj.optStringOrNull("acknowledgedUtc"),
            pushAlertCount = obj.optInt("cloudPushAlertCount", 0),
            emailAlertCount = obj.optInt("cloudEmailAlertCount", 0),
            isChecking = false,
            isScanning = false,
            priorityQueue = emptyList(),
            recentEvents = events,
            fetchedAtEpochMs = nowMs,
            wolStatus = parseWolObject(obj.optJSONObject("wol"))
        )
    }

    fun parseWolStatus(jsonText: String): WolStatusInfo? {
        val obj = JSONObject(jsonText)
        return parseWolObject(obj.optJSONObject("wol"))
    }

    fun parseWolPollResponse(jsonText: String): WolPollResponse {
        val obj = JSONObject(jsonText)
        return WolPollResponse(
            hasPendingWake = obj.optBoolean("hasPendingWake", false),
            requestId = obj.optStringOrNull("requestId"),
            macAddress = obj.optStringOrNull("macAddress"),
            broadcastAddress = obj.optStringOrNull("broadcastAddress"),
            port = obj.optInt("port", 9),
            requestedBy = obj.optStringOrNull("requestedBy"),
            requestedUtc = obj.optStringOrNull("requestedUtc")
        )
    }

    fun parseWolTriggerResult(jsonText: String): WolTriggerResult {
        val obj = JSONObject(jsonText)
        return WolTriggerResult(
            queued = obj.optBoolean("queued", false),
            requestId = obj.optStringOrNull("requestId"),
            macAddress = obj.optStringOrNull("macAddress"),
            broadcastAddress = obj.optStringOrNull("broadcastAddress"),
            port = obj.optInt("port", 9),
            wolStatus = parseWolObject(obj.optJSONObject("wol"))
        )
    }

    private fun parseWolObject(obj: JSONObject?): WolStatusInfo? {
        if (obj == null) return null
        val last = obj.optJSONObject("lastResult")
        return WolStatusInfo(
            macAddress = obj.optStringOrNull("macAddress"),
            broadcastAddress = obj.optStringOrNull("broadcastAddress"),
            port = obj.optInt("port", 9),
            relayOnline = obj.optBoolean("relayOnline", false),
            relayName = obj.optStringOrNull("relayName"),
            relayLocalIp = obj.optStringOrNull("relayLocalIp"),
            relaySecondsAgo = obj.optIntOrNull("relaySecondsAgo"),
            pendingRequestId = obj.optStringOrNull("pendingRequestId"),
            lastResultSucceeded = last?.optBooleanOrNull("succeeded"),
            lastResultDetail = last?.optStringOrNull("detail"),
            lastResultRelay = last?.optStringOrNull("relayName"),
            lastResultUtc = last?.optStringOrNull("completedUtc")
        )
    }

    fun parseCheckResult(jsonText: String): CheckResult {
        val obj = JSONObject(jsonText)
        return CheckResult(
            currentState = obj.optString("currentState", "Unknown"),
            probesExecuted = obj.optInt("probesExecuted", 0),
            summary = obj.optString("summary", "")
        )
    }

    fun parseScanResult(jsonText: String): ScanResult {
        val obj = JSONObject(jsonText)
        return ScanResult(
            totalDiscovered = obj.optInt("totalDiscovered", 0),
            activeCanaries = obj.optInt("activeCanaries", 0)
        )
    }

    private fun parseCanaries(array: JSONArray?): List<CanaryItem> {
        if (array == null) return emptyList()
        val list = ArrayList<CanaryItem>(array.length())
        for (i in 0 until array.length()) {
            val item = array.optJSONObject(i) ?: continue
            list.add(
                CanaryItem(
                    ipAddress = item.optString("ipAddress", "—"),
                    hostname = item.optStringOrNull("hostname"),
                    reliabilityScore = item.optDouble("reliabilityScore", 0.0),
                    uptimePercent = item.optDouble("uptimePercent", 0.0),
                    lastProbeUp = item.optBoolean("lastProbeUp", false)
                )
            )
        }
        return list
    }

    private fun parseEvents(array: JSONArray?): List<EventItem> {
        if (array == null) return emptyList()
        val list = ArrayList<EventItem>(array.length())
        for (i in 0 until array.length()) {
            val item = array.optJSONObject(i) ?: continue
            list.add(
                EventItem(
                    timestampUtc = item.optString("timestampUtc", ""),
                    eventType = item.optString("eventType", "EVENT"),
                    severity = item.optString("severity", "Info"),
                    message = item.optString("message", "")
                )
            )
        }
        return list
    }

    fun mapMonitorState(raw: String?): EffectiveState {
        return when (raw?.trim()?.lowercase()) {
            "online" -> EffectiveState.ONLINE
            "suspect" -> EffectiveState.SUSPECT
            "outage" -> EffectiveState.OUTAGE
            "recovering" -> EffectiveState.RECOVERING
            "networkdown" -> EffectiveState.NETWORK_DOWN
            else -> EffectiveState.UNKNOWN
        }
    }

    private fun defaultLabel(state: EffectiveState): String = when (state) {
        EffectiveState.ONLINE -> "Energía Normal"
        EffectiveState.SUSPECT -> "Sospecha de Corte"
        EffectiveState.OUTAGE -> "Corte de Luz"
        EffectiveState.RECOVERING -> "Recuperando"
        EffectiveState.NETWORK_DOWN -> "Red Local Caída"
        EffectiveState.CONNECTION_LOST -> "Sin Latido de Casa"
        EffectiveState.UNKNOWN -> "Estado Desconocido"
    }

    private fun formatSeconds(seconds: Int): String {
        if (seconds < 60) return "${seconds}s"
        val mins = seconds / 60
        val secs = seconds % 60
        return if (mins < 60) "${mins}m ${secs}s" else "${mins / 60}h ${mins % 60}m"
    }

    private fun JSONObject.optStringOrNull(key: String): String? {
        if (!has(key) || isNull(key)) return null
        val v = optString(key, "").trim()
        return if (v.isEmpty()) null else v
    }

    private fun JSONObject.optIntOrNull(key: String): Int? {
        return if (!has(key) || isNull(key)) null else optInt(key)
    }

    private fun JSONObject.optBooleanOrNull(key: String): Boolean? {
        return if (!has(key) || isNull(key)) null else optBoolean(key)
    }
}
