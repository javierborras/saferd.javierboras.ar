package ar.javierborras.detectoriot.monitor

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.graphics.Color
import android.media.AudioAttributes
import android.media.RingtoneManager
import android.os.Build
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import ar.javierborras.detectoriot.MainActivity
import ar.javierborras.detectoriot.R
import ar.javierborras.detectoriot.model.DataSource
import ar.javierborras.detectoriot.model.EffectiveState
import ar.javierborras.detectoriot.model.UnifiedStatus
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter

object NotificationHelper {
    const val CHANNEL_ONGOING = "detector_monitor_ongoing"
    const val CHANNEL_OUTAGE_ALARM = "detector_outage_alarm"
    const val CHANNEL_RECOVERY = "detector_recovery_info"

    const val ONGOING_NOTIFICATION_ID = 1001
    const val OUTAGE_ALARM_NOTIFICATION_ID = 2001
    const val RECOVERY_NOTIFICATION_ID = 2002

    const val ACTION_ACK_OUTAGE = "ar.javierborras.detectoriot.ACTION_ACK_OUTAGE"
    const val EXTRA_IS_TEST = "extra_is_test"

    private val shortTimeFmt = DateTimeFormatter.ofPattern("HH:mm")
        .withZone(ZoneId.systemDefault())

    fun ensureChannels(context: Context) {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) return
        val nm = context.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager

        val ongoingChannel = NotificationChannel(
            CHANNEL_ONGOING,
            context.getString(R.string.channel_ongoing_name),
            NotificationManager.IMPORTANCE_LOW
        ).apply {
            description = context.getString(R.string.channel_ongoing_desc)
            setShowBadge(false)
            enableLights(false)
            enableVibration(false)
            setSound(null, null)
        }

        val alarmSound = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM)
            ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_NOTIFICATION)
        val alarmAudioAttrs = AudioAttributes.Builder()
            .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
            .setUsage(AudioAttributes.USAGE_ALARM)
            .build()

        val alarmChannel = NotificationChannel(
            CHANNEL_OUTAGE_ALARM,
            context.getString(R.string.channel_alarm_name),
            NotificationManager.IMPORTANCE_HIGH
        ).apply {
            description = context.getString(R.string.channel_alarm_desc)
            enableVibration(true)
            vibrationPattern = longArrayOf(0, 600, 250, 600, 250, 800)
            enableLights(true)
            lightColor = Color.RED
            lockscreenVisibility = Notification.VISIBILITY_PUBLIC
            setBypassDnd(true)
            setSound(alarmSound, alarmAudioAttrs)
        }

        val recoveryChannel = NotificationChannel(
            CHANNEL_RECOVERY,
            context.getString(R.string.channel_recovery_name),
            NotificationManager.IMPORTANCE_HIGH
        ).apply {
            description = context.getString(R.string.channel_recovery_desc)
            enableVibration(true)
            vibrationPattern = longArrayOf(0, 250, 150, 250)
            enableLights(true)
            lightColor = Color.GREEN
            lockscreenVisibility = Notification.VISIBILITY_PUBLIC
        }

        nm.createNotificationChannels(listOf(ongoingChannel, alarmChannel, recoveryChannel))
    }

    fun buildOngoingNotification(
        context: Context,
        status: UnifiedStatus?,
        isMonitoringActive: Boolean,
        isWolRelay: Boolean = false
    ): Notification {
        ensureChannels(context)

        val openAppIntent = Intent(context, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP
        }
        val openPending = PendingIntent.getActivity(
            context,
            0,
            openAppIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val refreshIntent = Intent(context, MonitorForegroundService::class.java).apply {
            action = MonitorForegroundService.ACTION_REFRESH_NOW
        }
        val refreshPending = PendingIntent.getService(
            context,
            1,
            refreshIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val title = when {
            !isMonitoringActive -> "Detector IoT · Pausado"
            isWolRelay -> "Puente WoL activo 📡"
            status == null -> "Detector IoT · Iniciando..."
            status.source == DataSource.OFFLINE -> "Detector IoT · Sin conexión"
            status.state == EffectiveState.ONLINE -> {
                val srcLabel = if (status.source == DataSource.HOME) "Casa" else "Cloud"
                "$srcLabel Online ⚡"
            }
            status.state == EffectiveState.OUTAGE -> "⚠ Corte de luz activo"
            status.state == EffectiveState.CONNECTION_LOST -> "⚠ Sin latido de casa"
            status.state == EffectiveState.SUSPECT -> "Sospecha de corte..."
            status.state == EffectiveState.RECOVERING -> "Recuperando energía..."
            status.state == EffectiveState.NETWORK_DOWN -> "Red local caída"
            else -> "Detector IoT · Monitoreando"
        }

        val text = if (status == null) {
            "Conectando con servidor de casa / Cloud Watchdog..."
        } else {
            val timeStr = shortTimeFmt.format(Instant.ofEpochMilli(status.fetchedAtEpochMs))
            val src = when (status.source) {
                DataSource.HOME -> "Casa"
                DataSource.CLOUD -> "Cloud"
                DataSource.OFFLINE -> "Offline"
            }
            "Último chequeo $timeStr ($src) · ${status.healthLabel}"
        }

        return NotificationCompat.Builder(context, CHANNEL_ONGOING)
            .setSmallIcon(R.drawable.ic_stat_bolt)
            .setContentTitle(title)
            .setContentText(text)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setSilent(true)
            .setPriority(NotificationCompat.PRIORITY_LOW)
            .setCategory(NotificationCompat.CATEGORY_SERVICE)
            .setContentIntent(openPending)
            .addAction(0, "Actualizar", refreshPending)
            .build()
    }

    fun showOutageAlarm(
        context: Context,
        title: String,
        body: String,
        alertNumber: Int,
        isTest: Boolean = false
    ) {
        ensureChannels(context)

        val openAppIntent = Intent(context, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP
        }
        val openPending = PendingIntent.getActivity(
            context,
            10,
            openAppIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val ackIntent = Intent(context, AlertActionReceiver::class.java).apply {
            action = ACTION_ACK_OUTAGE
            putExtra(EXTRA_IS_TEST, isTest)
        }
        val ackPending = PendingIntent.getBroadcast(
            context,
            if (isTest) 12 else 11,
            ackIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val alarmSound = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM)
            ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_NOTIFICATION)

        val notif = NotificationCompat.Builder(context, CHANNEL_OUTAGE_ALARM)
            .setSmallIcon(R.drawable.ic_stat_bolt)
            .setColor(Color.RED)
            .setContentTitle(title)
            .setContentText(body)
            .setStyle(NotificationCompat.BigTextStyle().bigText(body))
            .setPriority(NotificationCompat.PRIORITY_MAX)
            .setCategory(NotificationCompat.CATEGORY_ALARM)
            .setVisibility(NotificationCompat.VISIBILITY_PUBLIC)
            .setAutoCancel(isTest)
            .setSound(alarmSound)
            .setVibrate(longArrayOf(0, 600, 250, 600, 250, 800))
            .setContentIntent(openPending)
            .addAction(0, "🔕 ENTENDIDO", ackPending)
            .setSubText(if (isTest) "Prueba local" else "Alerta #$alertNumber")
            .build()

        runCatching {
            NotificationManagerCompat.from(context).notify(OUTAGE_ALARM_NOTIFICATION_ID, notif)
        }
    }

    fun showRecoveryNotification(context: Context, title: String, body: String) {
        ensureChannels(context)
        cancelOutageAlarm(context)

        val openAppIntent = Intent(context, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_CLEAR_TOP
        }
        val openPending = PendingIntent.getActivity(
            context,
            20,
            openAppIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val notif = NotificationCompat.Builder(context, CHANNEL_RECOVERY)
            .setSmallIcon(R.drawable.ic_stat_bolt)
            .setColor(Color.parseColor("#10B981"))
            .setContentTitle(title)
            .setContentText(body)
            .setStyle(NotificationCompat.BigTextStyle().bigText(body))
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setCategory(NotificationCompat.CATEGORY_STATUS)
            .setVisibility(NotificationCompat.VISIBILITY_PUBLIC)
            .setAutoCancel(true)
            .setContentIntent(openPending)
            .build()

        runCatching {
            NotificationManagerCompat.from(context).notify(RECOVERY_NOTIFICATION_ID, notif)
        }
    }

    fun cancelOutageAlarm(context: Context) {
        runCatching {
            NotificationManagerCompat.from(context).cancel(OUTAGE_ALARM_NOTIFICATION_ID)
        }
    }

    fun updateOngoingNotification(
        context: Context,
        status: UnifiedStatus?,
        isMonitoringActive: Boolean,
        isWolRelay: Boolean = false
    ) {
        val notif = buildOngoingNotification(context, status, isMonitoringActive, isWolRelay)
        runCatching {
            NotificationManagerCompat.from(context).notify(ONGOING_NOTIFICATION_ID, notif)
        }
    }
}
