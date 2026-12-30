package ar.javierborras.detectoriot.monitor

import android.content.Context
import androidx.work.CoroutineWorker
import androidx.work.WorkerParameters
import ar.javierborras.detectoriot.data.AppPreferences

class KeepAliveWorker(
    appContext: Context,
    params: WorkerParameters
) : CoroutineWorker(appContext, params) {

    override suspend fun doWork(): Result {
        val prefs = AppPreferences(applicationContext)
        if (!prefs.monitoringEnabled || !prefs.hasToken()) {
            return Result.success()
        }

        if (!MonitorRepository.isServiceRunning.value) {
            try {
                MonitorForegroundService.start(applicationContext)
            } catch (_: Exception) {
                // On Android 12+ background FGS start may be restricted; fall back to direct poll.
                MonitorForegroundService.performSinglePoll(applicationContext, prefs)
            }
        }
        return Result.success()
    }
}
