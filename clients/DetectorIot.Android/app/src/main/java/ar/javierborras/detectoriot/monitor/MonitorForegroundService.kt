package ar.javierborras.detectoriot.monitor

import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import android.os.Build
import android.os.IBinder
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import androidx.work.ExistingPeriodicWorkPolicy
import androidx.work.PeriodicWorkRequestBuilder
import androidx.work.WorkManager
import ar.javierborras.detectoriot.data.AppPreferences
import ar.javierborras.detectoriot.data.DetectorApiClient
import ar.javierborras.detectoriot.data.UnauthorizedException
import ar.javierborras.detectoriot.model.DataSource
import ar.javierborras.detectoriot.model.EffectiveState
import ar.javierborras.detectoriot.model.UnifiedStatus
import ar.javierborras.detectoriot.network.WakeOnLanSender
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import java.util.concurrent.TimeUnit

class MonitorForegroundService : Service() {
    private val serviceScope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val wakeupSignal = Channel<Unit>(Channel.CONFLATED)
    private var loopJob: Job? = null
    private lateinit var prefs: AppPreferences

    override fun onCreate() {
        super.onCreate()
        prefs = AppPreferences(this)
        NotificationHelper.ensureChannels(this)
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        when (intent?.action) {
            ACTION_STOP -> {
                stopForegroundService()
                return START_NOT_STICKY
            }
            ACTION_REFRESH_NOW -> {
                promoteToForeground()
                ensureLoopRunning()
                wakeupSignal.trySend(Unit)
                return START_STICKY
            }
            else -> {
                if (!prefs.monitoringEnabled || !prefs.hasToken()) {
                    stopForegroundService()
                    return START_NOT_STICKY
                }
                promoteToForeground()
                scheduleKeepAlive(this)
                ensureLoopRunning()
                wakeupSignal.trySend(Unit)
                return START_STICKY
            }
        }
    }

    override fun onDestroy() {
        MonitorRepository.setServiceRunning(false)
        loopJob?.cancel()
        serviceScope.cancel()
        super.onDestroy()
    }

    override fun onBind(intent: Intent?): IBinder? = null

    private fun promoteToForeground() {
        val ongoing = NotificationHelper.buildOngoingNotification(
            this,
            MonitorRepository.status.value,
            prefs.monitoringEnabled,
            isWolRelay = prefs.wolRelayEnabled
        )
        val fgType = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
            ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE
        } else {
            0
        }
        ServiceCompat.startForeground(
            this,
            NotificationHelper.ONGOING_NOTIFICATION_ID,
            ongoing,
            fgType
        )
        MonitorRepository.setServiceRunning(true)
    }

    private fun stopForegroundService() {
        MonitorRepository.setServiceRunning(false)
        loopJob?.cancel()
        ServiceCompat.stopForeground(this, ServiceCompat.STOP_FOREGROUND_REMOVE)
        stopSelf()
    }

    private fun ensureLoopRunning() {
        if (loopJob?.isActive == true) return
        loopJob = serviceScope.launch {
            var lastStatusPollMs = 0L
            while (isActive) {
                if (!prefs.monitoringEnabled || !prefs.hasToken()) {
                    stopForegroundService()
                    break
                }

                val nowMs = System.currentTimeMillis()
                val relayEnabled = prefs.wolRelayEnabled
                if (relayEnabled) {
                    performWolRelayTick(this@MonitorForegroundService, prefs)
                }

                val statusIntervalMs = when {
                    MonitorRepository.status.value?.state?.isCriticalOutage == true -> CRITICAL_POLL_SECONDS * 1000L
                    else -> prefs.pollIntervalSeconds * 1000L
                }

                var status: UnifiedStatus? = MonitorRepository.status.value
                if (!relayEnabled || (nowMs - lastStatusPollMs) >= statusIntervalMs) {
                    status = performSinglePoll(this@MonitorForegroundService, prefs)
                    lastStatusPollMs = System.currentTimeMillis()
                }

                val nextDelayMs = when {
                    relayEnabled -> WOL_RELAY_POLL_SECONDS * 1000L
                    status?.state?.isCriticalOutage == true -> CRITICAL_POLL_SECONDS * 1000L
                    else -> prefs.pollIntervalSeconds * 1000L
                }

                val wokeEarly = withTimeoutOrNull(nextDelayMs) {
                    wakeupSignal.receive()
                    true
                } ?: false
                if (wokeEarly) {
                    lastStatusPollMs = 0L
                }
                // Brief guard to avoid tight spinning on repeated wakeups
                delay(250L)
            }
        }
    }

    companion object {
        const val ACTION_START = "ar.javierborras.detectoriot.service.START"
        const val ACTION_REFRESH_NOW = "ar.javierborras.detectoriot.service.REFRESH_NOW"
        const val ACTION_STOP = "ar.javierborras.detectoriot.service.STOP"
        private const val CRITICAL_POLL_SECONDS = 25
        private const val WOL_RELAY_POLL_SECONDS = 10
        private const val KEEP_ALIVE_WORK_NAME = "detector_iot_keep_alive"

        fun start(context: Context) {
            val intent = Intent(context, MonitorForegroundService::class.java).apply {
                action = ACTION_START
            }
            ContextCompat.startForegroundService(context, intent)
        }

        fun refreshNow(context: Context) {
            val intent = Intent(context, MonitorForegroundService::class.java).apply {
                action = ACTION_REFRESH_NOW
            }
            ContextCompat.startForegroundService(context, intent)
        }

        fun stop(context: Context) {
            val intent = Intent(context, MonitorForegroundService::class.java).apply {
                action = ACTION_STOP
            }
            context.startService(intent)
        }

        fun scheduleKeepAlive(context: Context) {
            val req = PeriodicWorkRequestBuilder<KeepAliveWorker>(15, TimeUnit.MINUTES).build()
            WorkManager.getInstance(context).enqueueUniquePeriodicWork(
                KEEP_ALIVE_WORK_NAME,
                ExistingPeriodicWorkPolicy.KEEP,
                req
            )
        }

        fun cancelKeepAlive(context: Context) {
            WorkManager.getInstance(context).cancelUniqueWork(KEEP_ALIVE_WORK_NAME)
        }

        fun performSinglePoll(context: Context, prefs: AppPreferences): UnifiedStatus? {
            if (!prefs.hasToken()) return null
            MonitorRepository.setRefreshing(true)
            return try {
                if (!hasNetworkConnection(context)) {
                    val offline = UnifiedStatus(
                        source = DataSource.OFFLINE,
                        state = EffectiveState.UNKNOWN,
                        healthLabel = "Celular sin internet",
                        summary = "No hay red Wi-Fi ni datos móviles disponibles.",
                        fetchedAtEpochMs = System.currentTimeMillis(),
                        errorMessage = "Sin conectividad de red en el teléfono."
                    )
                    MonitorRepository.updateStatus(offline)
                    NotificationHelper.updateOngoingNotification(context, offline, prefs.monitoringEnabled, prefs.wolRelayEnabled)
                    return offline
                }

                val status = DetectorApiClient.fetchUnifiedStatus(
                    prefs.homeBaseUrl,
                    prefs.cloudBaseUrl,
                    prefs.apiToken, prefs.cloudApiToken
                )
                MonitorRepository.updateStatus(status)
                NotificationHelper.updateOngoingNotification(context, status, prefs.monitoringEnabled, prefs.wolRelayEnabled)

                if (status.source == DataSource.CLOUD && status.wolStatus != null) {
                    syncWolTargetPrefs(prefs, status.wolStatus.macAddress, status.wolStatus.broadcastAddress, status.wolStatus.port)
                } else if (status.source == DataSource.HOME) {
                    runCatching {
                        val cloudWol = DetectorApiClient.fetchCloudWolStatus(prefs.cloudBaseUrl, prefs.cloudApiToken)
                        if (cloudWol != null) {
                            MonitorRepository.updateWolStatus(cloudWol)
                            syncWolTargetPrefs(prefs, cloudWol.macAddress, cloudWol.broadcastAddress, cloudWol.port)
                        }
                    }
                }

                if (status.source != DataSource.OFFLINE) {
                    val muteAlarmsForRelay = prefs.wolRelayEnabled && prefs.wolRelayMuteAlarms
                    prefs.lastIncidentKey = AlertEvaluator.incidentKeyFor(status)
                    val prev = AlertTrackerState(
                        lastState = prefs.lastEffectiveState,
                        lastAlertSentMs = prefs.lastAlertSentEpochMs,
                        incidentAlertCount = prefs.incidentAlertCount,
                        localAckIncidentKey = prefs.localAckIncidentKey
                    )
                    val eval = AlertEvaluator.evaluate(
                        prev = prev,
                        status = status,
                        nowMs = System.currentTimeMillis(),
                        reminderIntervalMs = prefs.reminderIntervalSeconds * 1000L
                    )
                    prefs.lastEffectiveState = eval.nextState.lastState
                    prefs.lastAlertSentEpochMs = eval.nextState.lastAlertSentMs
                    prefs.incidentAlertCount = eval.nextState.incidentAlertCount
                    prefs.localAckIncidentKey = eval.nextState.localAckIncidentKey

                    when (val d = eval.decision) {
                        is AlertDecision.FireOutageAlarm -> {
                            if (!muteAlarmsForRelay) {
                                NotificationHelper.showOutageAlarm(
                                    context,
                                    d.title,
                                    d.body,
                                    d.alertNumber,
                                    isTest = false
                                )
                            }
                        }
                        is AlertDecision.FireRecovery -> {
                            if (!muteAlarmsForRelay) {
                                NotificationHelper.showRecoveryNotification(context, d.title, d.body)
                            }
                        }
                        AlertDecision.CancelOutageAlarm -> {
                            NotificationHelper.cancelOutageAlarm(context)
                        }
                        AlertDecision.None -> Unit
                    }
                }
                status
            } catch (e: UnauthorizedException) {
                MonitorRepository.setAuthError(e.message ?: "Token inválido (401).")
                null
            } catch (_: Exception) {
                null
            } finally {
                MonitorRepository.setRefreshing(false)
            }
        }

        private fun performWolRelayTick(context: Context, prefs: AppPreferences) {
            if (!prefs.hasToken() || !hasNetworkConnection(context)) return
            val relayName = prefs.wolRelayLabel
            val localIp = WakeOnLanSender.getLocalWifiIpv4()
            try {
                val cmd = DetectorApiClient.pollWakeCommand(
                    prefs.cloudBaseUrl,
                    prefs.cloudApiToken,
                    relayName,
                    localIp
                )
                if (!cmd.hasPendingWake || cmd.requestId.isNullOrBlank()) {
                    MonitorRepository.setLastRelayActivity(
                        "Puente activo (${localIp ?: "sin IP LAN"}) · esperando orden WoL"
                    )
                    return
                }

                if (!hasWifiConnection(context)) {
                    val detail = "El puente no está conectado al Wi-Fi local."
                    MonitorRepository.setLastRelayActivity("Orden #${cmd.requestId} falló: $detail")
                    runCatching {
                        DetectorApiClient.reportWakeResult(
                            prefs.cloudBaseUrl,
                            prefs.cloudApiToken,
                            cmd.requestId,
                            false,
                            relayName,
                            detail
                        )
                    }
                    return
                }

                val targetMac = cmd.macAddress?.takeIf { it.isNotBlank() } ?: prefs.wolTargetMac
                val targetBroadcast = cmd.broadcastAddress?.takeIf { it.isNotBlank() } ?: prefs.wolBroadcastAddress
                val targetPort = if (cmd.port in 1..65535) cmd.port else prefs.wolPort

                val sendResult = WakeOnLanSender.sendMagicPacket(targetMac, targetBroadcast, targetPort)
                val summary = if (sendResult.succeeded) {
                    "Orden #${cmd.requestId} ejecutada: ${sendResult.detail}"
                } else {
                    "Orden #${cmd.requestId} error: ${sendResult.detail}"
                }
                MonitorRepository.setLastRelayActivity(summary)
                runCatching {
                    DetectorApiClient.reportWakeResult(
                        prefs.cloudBaseUrl,
                        prefs.cloudApiToken,
                        cmd.requestId,
                        sendResult.succeeded,
                        relayName,
                        sendResult.detail
                    )
                }
            } catch (e: UnauthorizedException) {
                MonitorRepository.setAuthError(e.message ?: "Token inválido (401).")
            } catch (e: Exception) {
                MonitorRepository.setLastRelayActivity("Error puente WoL: ${e.message ?: e.javaClass.simpleName}")
            }
        }

        private fun syncWolTargetPrefs(prefs: AppPreferences, mac: String?, broadcast: String?, port: Int) {
            if (!mac.isNullOrBlank()) {
                prefs.wolTargetMac = mac
            }
            if (!broadcast.isNullOrBlank()) {
                prefs.wolBroadcastAddress = broadcast
            }
            if (port in 1..65535) {
                prefs.wolPort = port
            }
        }

        private fun hasNetworkConnection(context: Context): Boolean {
            val cm = context.getSystemService(Context.CONNECTIVITY_SERVICE) as ConnectivityManager
            val network = cm.activeNetwork ?: return false
            val caps = cm.getNetworkCapabilities(network) ?: return false
            return caps.hasCapability(NetworkCapabilities.NET_CAPABILITY_INTERNET)
        }

        fun hasWifiConnection(context: Context): Boolean {
            val cm = context.getSystemService(Context.CONNECTIVITY_SERVICE) as ConnectivityManager
            val network = cm.activeNetwork ?: return false
            val caps = cm.getNetworkCapabilities(network) ?: return false
            return caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) ||
                caps.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET)
        }
    }
}
