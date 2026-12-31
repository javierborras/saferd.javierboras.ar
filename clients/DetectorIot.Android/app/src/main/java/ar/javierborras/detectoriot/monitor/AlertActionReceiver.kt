package ar.javierborras.detectoriot.monitor

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import ar.javierborras.detectoriot.data.AppPreferences
import ar.javierborras.detectoriot.data.DetectorApiClient
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch

class AlertActionReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent?) {
        if (intent?.action != NotificationHelper.ACTION_ACK_OUTAGE) return

        val isTest = intent.getBooleanExtra(NotificationHelper.EXTRA_IS_TEST, false)
        NotificationHelper.cancelOutageAlarm(context)
        if (isTest) return

        val prefs = AppPreferences(context)
        val currentStatus = MonitorRepository.status.value
        val key = currentStatus?.let { AlertEvaluator.incidentKeyFor(it) } ?: prefs.lastIncidentKey
        if (!key.isNullOrBlank()) {
            prefs.localAckIncidentKey = key
        }

        val pendingResult = goAsync()
        CoroutineScope(Dispatchers.IO).launch {
            try {
                if (prefs.hasToken()) {
                    DetectorApiClient.acknowledgeOutage(
                        homeUrl = prefs.homeBaseUrl,
                        cloudUrl = prefs.cloudBaseUrl,
                        token = prefs.apiToken,
                        cloudToken = prefs.cloudApiToken,
                        source = "Notificación Android"
                    )
                }
                if (prefs.monitoringEnabled && prefs.hasToken()) {
                    runCatching { MonitorForegroundService.refreshNow(context) }
                }
            } finally {
                pendingResult.finish()
            }
        }
    }
}
