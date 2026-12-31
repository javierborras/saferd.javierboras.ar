package ar.javierborras.detectoriot.data

import android.content.Context
import android.content.SharedPreferences
import android.os.Build
import ar.javierborras.detectoriot.model.EffectiveState

class AppPreferences(context: Context) {
    private val prefs: SharedPreferences =
        context.applicationContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)

    var homeBaseUrl: String
        get() = prefs.getString(KEY_HOME_URL, DEFAULT_HOME_URL)?.ifBlank { DEFAULT_HOME_URL } ?: DEFAULT_HOME_URL
        set(value) {
            prefs.edit().putString(KEY_HOME_URL, PairingParser.normalizeBaseUrl(value.ifBlank { DEFAULT_HOME_URL })).apply()
        }

    var cloudBaseUrl: String
        get() = prefs.getString(KEY_CLOUD_URL, DEFAULT_CLOUD_URL)?.ifBlank { DEFAULT_CLOUD_URL } ?: DEFAULT_CLOUD_URL
        set(value) {
            prefs.edit().putString(KEY_CLOUD_URL, PairingParser.normalizeBaseUrl(value.ifBlank { DEFAULT_CLOUD_URL })).apply()
        }

    var cloudApiToken: String
        get() = prefs.getString("cloud_api_token", "") ?: ""
        set(value) { prefs.edit().putString("cloud_api_token", value.trim()).apply() }

    var apiToken: String
        get() = prefs.getString(KEY_API_TOKEN, "") ?: ""
        set(value) {
            prefs.edit().putString(KEY_API_TOKEN, value.trim()).apply()
        }

    var monitoringEnabled: Boolean
        get() = prefs.getBoolean(KEY_MONITORING_ENABLED, true)
        set(value) {
            prefs.edit().putBoolean(KEY_MONITORING_ENABLED, value).apply()
        }

    var pollIntervalSeconds: Int
        get() = prefs.getInt(KEY_POLL_INTERVAL_SECONDS, DEFAULT_POLL_SECONDS).coerceIn(20, 300)
        set(value) {
            prefs.edit().putInt(KEY_POLL_INTERVAL_SECONDS, value.coerceIn(20, 300)).apply()
        }

    var reminderIntervalSeconds: Int
        get() = prefs.getInt(KEY_REMINDER_INTERVAL_SECONDS, DEFAULT_REMINDER_SECONDS).coerceIn(60, 900)
        set(value) {
            prefs.edit().putInt(KEY_REMINDER_INTERVAL_SECONDS, value.coerceIn(60, 900)).apply()
        }

    var lastEffectiveState: EffectiveState
        get() {
            val raw = prefs.getString(KEY_LAST_STATE, EffectiveState.UNKNOWN.name)
            return runCatching { EffectiveState.valueOf(raw ?: EffectiveState.UNKNOWN.name) }
                .getOrDefault(EffectiveState.UNKNOWN)
        }
        set(value) {
            prefs.edit().putString(KEY_LAST_STATE, value.name).apply()
        }

    var lastAlertSentEpochMs: Long
        get() = prefs.getLong(KEY_LAST_ALERT_MS, 0L)
        set(value) {
            prefs.edit().putLong(KEY_LAST_ALERT_MS, value).apply()
        }

    var incidentAlertCount: Int
        get() = prefs.getInt(KEY_INCIDENT_ALERT_COUNT, 0)
        set(value) {
            prefs.edit().putInt(KEY_INCIDENT_ALERT_COUNT, value).apply()
        }

    var localAckIncidentKey: String?
        get() = prefs.getString(KEY_LOCAL_ACK_KEY, null)
        set(value) {
            prefs.edit().putString(KEY_LOCAL_ACK_KEY, value).apply()
        }

    var lastIncidentKey: String?
        get() = prefs.getString(KEY_LAST_INCIDENT_KEY, null)
        set(value) {
            prefs.edit().putString(KEY_LAST_INCIDENT_KEY, value).apply()
        }

    var wolTargetMac: String
        get() = prefs.getString(KEY_WOL_TARGET_MAC, DEFAULT_WOL_MAC)?.ifBlank { DEFAULT_WOL_MAC } ?: DEFAULT_WOL_MAC
        set(value) {
            prefs.edit().putString(KEY_WOL_TARGET_MAC, value.trim().ifBlank { DEFAULT_WOL_MAC }).apply()
        }

    var wolBroadcastAddress: String
        get() = prefs.getString(KEY_WOL_BROADCAST, DEFAULT_WOL_BROADCAST)?.ifBlank { DEFAULT_WOL_BROADCAST } ?: DEFAULT_WOL_BROADCAST
        set(value) {
            prefs.edit().putString(KEY_WOL_BROADCAST, value.trim().ifBlank { DEFAULT_WOL_BROADCAST }).apply()
        }

    var wolPort: Int
        get() = prefs.getInt(KEY_WOL_PORT, DEFAULT_WOL_PORT).coerceIn(1, 65535)
        set(value) {
            prefs.edit().putInt(KEY_WOL_PORT, value.coerceIn(1, 65535)).apply()
        }

    var wolRelayEnabled: Boolean
        get() = prefs.getBoolean(KEY_WOL_RELAY_ENABLED, false)
        set(value) {
            prefs.edit().putBoolean(KEY_WOL_RELAY_ENABLED, value).apply()
        }

    var wolRelayMuteAlarms: Boolean
        get() = prefs.getBoolean(KEY_WOL_RELAY_MUTE_ALARMS, true)
        set(value) {
            prefs.edit().putBoolean(KEY_WOL_RELAY_MUTE_ALARMS, value).apply()
        }

    var wolRelayLabel: String
        get() = prefs.getString(KEY_WOL_RELAY_LABEL, defaultRelayLabel())?.ifBlank { defaultRelayLabel() } ?: defaultRelayLabel()
        set(value) {
            prefs.edit().putString(KEY_WOL_RELAY_LABEL, value.trim().ifBlank { defaultRelayLabel() }).apply()
        }

    fun hasToken(): Boolean = apiToken.isNotBlank()

    fun clearAlertTracker() {
        prefs.edit()
            .remove(KEY_LAST_STATE)
            .remove(KEY_LAST_ALERT_MS)
            .remove(KEY_INCIDENT_ALERT_COUNT)
            .remove(KEY_LOCAL_ACK_KEY)
            .remove(KEY_LAST_INCIDENT_KEY)
            .apply()
    }

    companion object {
        const val DEFAULT_HOME_URL = "https://iot.javierborras.ar"
        const val DEFAULT_CLOUD_URL = "https://erikata.runasp.net"
        const val DEFAULT_POLL_SECONDS = 45
        const val DEFAULT_REMINDER_SECONDS = 120
        const val DEFAULT_WOL_MAC = "04-0E-3C-17-D0-84"
        const val DEFAULT_WOL_BROADCAST = "192.168.71.255"
        const val DEFAULT_WOL_PORT = 9

        private const val PREFS_NAME = "detector_iot_prefs"
        private const val KEY_HOME_URL = "home_base_url"
        private const val KEY_CLOUD_URL = "cloud_base_url"
        private const val KEY_API_TOKEN = "api_token"
        private const val KEY_MONITORING_ENABLED = "monitoring_enabled"
        private const val KEY_POLL_INTERVAL_SECONDS = "poll_interval_seconds"
        private const val KEY_REMINDER_INTERVAL_SECONDS = "reminder_interval_seconds"
        private const val KEY_LAST_STATE = "last_effective_state"
        private const val KEY_LAST_ALERT_MS = "last_alert_sent_ms"
        private const val KEY_INCIDENT_ALERT_COUNT = "incident_alert_count"
        private const val KEY_LOCAL_ACK_KEY = "local_ack_incident_key"
        private const val KEY_LAST_INCIDENT_KEY = "last_incident_key"
        private const val KEY_WOL_TARGET_MAC = "wol_target_mac"
        private const val KEY_WOL_BROADCAST = "wol_broadcast_address"
        private const val KEY_WOL_PORT = "wol_port"
        private const val KEY_WOL_RELAY_ENABLED = "wol_relay_enabled"
        private const val KEY_WOL_RELAY_MUTE_ALARMS = "wol_relay_mute_alarms"
        private const val KEY_WOL_RELAY_LABEL = "wol_relay_label"

        private fun defaultRelayLabel(): String {
            return "${Build.MANUFACTURER.orEmpty()} ${Build.MODEL.orEmpty()}".trim().ifBlank { "Puente Android" }
        }
    }
}
