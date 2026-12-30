package ar.javierborras.detectoriot.model

enum class DataSource {
    HOME,
    CLOUD,
    OFFLINE
}

enum class EffectiveState {
    ONLINE,
    SUSPECT,
    OUTAGE,
    RECOVERING,
    NETWORK_DOWN,
    CONNECTION_LOST,
    UNKNOWN;

    val isCriticalOutage: Boolean
        get() = this == OUTAGE || this == CONNECTION_LOST
}

data class CanaryItem(
    val ipAddress: String,
    val hostname: String?,
    val reliabilityScore: Double,
    val uptimePercent: Double,
    val lastProbeUp: Boolean
)

data class EventItem(
    val timestampUtc: String,
    val eventType: String,
    val severity: String,
    val message: String
)

data class WolStatusInfo(
    val macAddress: String? = null,
    val broadcastAddress: String? = null,
    val port: Int = 9,
    val relayOnline: Boolean = false,
    val relayName: String? = null,
    val relayLocalIp: String? = null,
    val relaySecondsAgo: Int? = null,
    val pendingRequestId: String? = null,
    val lastResultSucceeded: Boolean? = null,
    val lastResultDetail: String? = null,
    val lastResultRelay: String? = null,
    val lastResultUtc: String? = null
)

data class WolPollResponse(
    val hasPendingWake: Boolean,
    val requestId: String? = null,
    val macAddress: String? = null,
    val broadcastAddress: String? = null,
    val port: Int = 9,
    val requestedBy: String? = null,
    val requestedUtc: String? = null
)

data class WolTriggerResult(
    val queued: Boolean,
    val requestId: String?,
    val macAddress: String?,
    val broadcastAddress: String?,
    val port: Int = 9,
    val wolStatus: WolStatusInfo? = null
)

data class UnifiedStatus(
    val source: DataSource,
    val state: EffectiveState,
    val healthLabel: String,
    val summary: String,
    val activeCanaries: Int? = null,
    val effectiveThresholdK: Int? = null,
    val activePowerScheme: String? = null,
    val gatewayUp: Boolean? = null,
    val cloudHeartbeatOk: Boolean? = null,
    val secondsSinceHeartbeat: Int? = null,
    val lastCheckUtc: String? = null,
    val outageStartedUtc: String? = null,
    val isOutageAcknowledged: Boolean = false,
    val acknowledgedBy: String? = null,
    val acknowledgedUtc: String? = null,
    val pushAlertCount: Int = 0,
    val emailAlertCount: Int = 0,
    val isChecking: Boolean = false,
    val isScanning: Boolean = false,
    val priorityQueue: List<CanaryItem> = emptyList(),
    val recentEvents: List<EventItem> = emptyList(),
    val fetchedAtEpochMs: Long,
    val errorMessage: String? = null,
    val wolStatus: WolStatusInfo? = null
)

data class CheckResult(
    val currentState: String,
    val probesExecuted: Int,
    val summary: String
)

data class ScanResult(
    val totalDiscovered: Int,
    val activeCanaries: Int
)
