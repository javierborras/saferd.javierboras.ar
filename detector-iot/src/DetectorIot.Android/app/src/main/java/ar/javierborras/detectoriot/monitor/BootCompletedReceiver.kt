package ar.javierborras.detectoriot.monitor

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import ar.javierborras.detectoriot.data.AppPreferences

class BootCompletedReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent?) {
        val action = intent?.action ?: return
        if (action != Intent.ACTION_BOOT_COMPLETED && action != Intent.ACTION_MY_PACKAGE_REPLACED) {
            return
        }
        val prefs = AppPreferences(context)
        if (prefs.monitoringEnabled && prefs.hasToken()) {
            MonitorForegroundService.scheduleKeepAlive(context)
            runCatching { MonitorForegroundService.start(context) }
        }
    }
}
