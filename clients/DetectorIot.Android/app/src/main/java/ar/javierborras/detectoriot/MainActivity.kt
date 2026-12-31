package ar.javierborras.detectoriot

import android.Manifest
import android.annotation.SuppressLint
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Color
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.provider.Settings
import android.view.Gravity
import android.view.LayoutInflater
import android.view.View
import android.widget.LinearLayout
import android.widget.TextView
import android.widget.Toast
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.core.content.ContextCompat
import androidx.core.view.ViewCompat
import androidx.core.view.WindowInsetsCompat
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.lifecycleScope
import androidx.lifecycle.repeatOnLifecycle
import ar.javierborras.detectoriot.data.AppPreferences
import ar.javierborras.detectoriot.data.DetectorApiClient
import ar.javierborras.detectoriot.data.PairingParser
import ar.javierborras.detectoriot.data.UnauthorizedException
import ar.javierborras.detectoriot.databinding.ActivityMainBinding
import ar.javierborras.detectoriot.databinding.DialogSettingsBinding
import ar.javierborras.detectoriot.model.DataSource
import ar.javierborras.detectoriot.model.EffectiveState
import ar.javierborras.detectoriot.model.UnifiedStatus
import ar.javierborras.detectoriot.model.WolStatusInfo
import ar.javierborras.detectoriot.monitor.AlertEvaluator
import ar.javierborras.detectoriot.monitor.MonitorForegroundService
import ar.javierborras.detectoriot.monitor.MonitorRepository
import ar.javierborras.detectoriot.monitor.NotificationHelper
import ar.javierborras.detectoriot.network.WakeOnLanSender
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale
import kotlin.math.roundToInt

class MainActivity : AppCompatActivity() {

    private lateinit var binding: ActivityMainBinding
    private lateinit var prefs: AppPreferences

    private val timeFormatter = DateTimeFormatter.ofPattern("HH:mm:ss", Locale("es", "AR"))
        .withZone(ZoneId.systemDefault())

    private val notifPermissionLauncher = registerForActivityResult(
        ActivityResultContracts.RequestPermission()
    ) { granted ->
        updatePermissionBanner()
        if (granted) {
            toast("Notificaciones habilitadas.")
            ensureMonitoringStarted()
        } else {
            toast("Sin permiso de notificaciones no podrán sonar las alertas.")
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        binding = ActivityMainBinding.inflate(layoutInflater)
        setContentView(binding.root)

        prefs = AppPreferences(this)
        NotificationHelper.ensureChannels(this)

        applyEdgeToEdgeInsets()
        wireUiListeners()
        observeMonitorState()

        if (prefs.hasToken()) {
            ensureMonitoringStarted()
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU && !hasNotificationPermission()) {
                notifPermissionLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
            }
            refreshStatusNow()
        } else {
            showAuthCard("Pegá el Token de acceso o el enlace completo (#token=...) que aparece en el Dashboard local de tu PC.")
        }
    }

    override fun onResume() {
        super.onResume()
        updatePermissionBanner()
        updateMonitorToggleUi()
        renderWolCard(MonitorRepository.wolStatus.value, MonitorRepository.lastRelayActivity.value)
    }

    private fun applyEdgeToEdgeInsets() {
        val basePaddingTop = binding.rootContainer.paddingTop
        val basePaddingBottom = binding.rootContainer.paddingBottom
        val basePaddingLeft = binding.rootContainer.paddingLeft
        val basePaddingRight = binding.rootContainer.paddingRight
        ViewCompat.setOnApplyWindowInsetsListener(binding.scrollView) { _, insets ->
            val sysBars = insets.getInsets(WindowInsetsCompat.Type.systemBars())
            binding.rootContainer.setPadding(
                basePaddingLeft + sysBars.left,
                basePaddingTop + sysBars.top,
                basePaddingRight + sysBars.right,
                basePaddingBottom + sysBars.bottom
            )
            insets
        }
    }

    private fun wireUiListeners() {
        binding.swipeRefresh.setColorSchemeColors(
            ContextCompat.getColor(this, R.color.accent_blue),
            ContextCompat.getColor(this, R.color.accent_amber)
        )
        binding.swipeRefresh.setProgressBackgroundColorSchemeColor(
            ContextCompat.getColor(this, R.color.card_bg)
        )
        binding.swipeRefresh.setOnRefreshListener {
            refreshStatusNow()
        }

        binding.btnSettings.setOnClickListener { showSettingsDialog() }

        binding.btnGrantNotif.setOnClickListener {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                if (shouldShowRequestPermissionRationale(Manifest.permission.POST_NOTIFICATIONS) || !hasNotificationPermission()) {
                    notifPermissionLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
                } else {
                    openAppNotificationSettings()
                }
            } else {
                openAppNotificationSettings()
            }
        }

        binding.btnIgnoreBattery.setOnClickListener { requestIgnoreBatteryOptimizations() }

        binding.btnSavePairing.setOnClickListener {
            val raw = binding.edtPairingInput.text?.toString().orEmpty()
            val parsed = PairingParser.parseInput(raw)
            if (parsed == null) {
                toast("Ingresá un token o URL válida con #token=...")
                return@setOnClickListener
            }
            prefs.apiToken = parsed.token
            parsed.homeBaseUrl?.let { prefs.homeBaseUrl = it }
            prefs.clearAlertTracker()
            MonitorRepository.setAuthError(null)
            binding.cardAuth.visibility = View.GONE
            binding.mainContent.visibility = View.VISIBLE
            toast("Token guardado. Conectando...")
            ensureMonitoringStarted()
            refreshStatusNow()
        }

        binding.btnAck.setOnClickListener { performAcknowledge() }
        binding.btnCheck.setOnClickListener { performRemoteCheck() }
        binding.btnScan.setOnClickListener { performRemoteScan() }
        binding.btnWakeHost.setOnClickListener { performWakeHost() }
        binding.btnTestAlarm.setOnClickListener {
            if (!hasNotificationPermission()) {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                    notifPermissionLauncher.launch(Manifest.permission.POST_NOTIFICATIONS)
                } else {
                    openAppNotificationSettings()
                }
                return@setOnClickListener
            }
            NotificationHelper.showOutageAlarm(
                context = this,
                title = "🔔 Prueba de Alarma — Detector IoT",
                body = "Así sonará y vibrará tu celular ante un corte de luz. Tocá ENTENDIDO para cerrar.",
                alertNumber = 1,
                isTest = true
            )
            toast("Alarma de prueba enviada.")
        }

        binding.btnToggleMonitor.setOnClickListener {
            val nextEnabled = !prefs.monitoringEnabled
            prefs.monitoringEnabled = nextEnabled
            if (nextEnabled) {
                ensureMonitoringStarted()
                toast("Monitoreo 24/7 activado.")
            } else {
                MonitorForegroundService.cancelKeepAlive(this)
                MonitorForegroundService.stop(this)
                toast("Monitoreo 24/7 pausado.")
            }
            updateMonitorToggleUi()
        }
    }

    private fun observeMonitorState() {
        lifecycleScope.launch {
            repeatOnLifecycle(Lifecycle.State.STARTED) {
                launch {
                    MonitorRepository.status.collect { status ->
                        if (status != null) {
                            renderStatus(status)
                        }
                    }
                }
                launch {
                    MonitorRepository.isRefreshing.collect { refreshing ->
                        binding.swipeRefresh.isRefreshing = refreshing
                    }
                }
                launch {
                    MonitorRepository.isServiceRunning.collect {
                        updateMonitorToggleUi()
                    }
                }
                launch {
                    MonitorRepository.authError.collect { err ->
                        if (!err.isNullOrBlank()) {
                            showAuthCard(err)
                        }
                    }
                }
                launch {
                    MonitorRepository.wolStatus.collect {
                        renderWolCard(it, MonitorRepository.lastRelayActivity.value)
                    }
                }
                launch {
                    MonitorRepository.lastRelayActivity.collect {
                        renderWolCard(MonitorRepository.wolStatus.value, it)
                    }
                }
            }
        }
    }

    private fun showAuthCard(message: String) {
        binding.cardAuth.visibility = View.VISIBLE
        binding.txtAuthError.text = message
        binding.mainContent.visibility = if (prefs.hasToken()) View.VISIBLE else View.GONE
        binding.edtPairingInput.setText(prefs.apiToken)
        binding.txtSourceBadge.text = "Token req."
        binding.txtSourceBadge.setBackgroundResource(R.drawable.bg_badge_warn)
        binding.txtSourceBadge.setTextColor(Color.parseColor("#FBBF24"))
    }

    private fun ensureMonitoringStarted() {
        if (prefs.monitoringEnabled && prefs.hasToken()) {
            MonitorForegroundService.scheduleKeepAlive(this)
            runCatching { MonitorForegroundService.start(this) }
        }
        updateMonitorToggleUi()
        renderWolCard(MonitorRepository.wolStatus.value, MonitorRepository.lastRelayActivity.value)
    }

    private fun refreshStatusNow() {
        if (!prefs.hasToken()) {
            binding.swipeRefresh.isRefreshing = false
            showAuthCard("Se requiere un token de acceso remoto.")
            return
        }
        lifecycleScope.launch {
            val result = withContext(Dispatchers.IO) {
                MonitorForegroundService.performSinglePoll(applicationContext, prefs)
            }
            if (result != null) {
                renderStatus(result)
            }
            binding.swipeRefresh.isRefreshing = false
        }
    }

    private fun performRemoteCheck() {
        if (!prefs.hasToken()) return
        toast("Verificando energía en tu casa...")
        binding.btnCheck.isEnabled = false
        lifecycleScope.launch {
            try {
                val res = withContext(Dispatchers.IO) {
                    DetectorApiClient.triggerCheck(prefs.homeBaseUrl, prefs.apiToken)
                }
                toast("Resultado: ${res.currentState} (${res.probesExecuted} canario/s).")
                refreshStatusNow()
            } catch (e: UnauthorizedException) {
                showAuthCard(e.message ?: "Token inválido.")
            } catch (e: Exception) {
                toast("No se pudo verificar casa: ${e.message ?: "sin respuesta"}")
            } finally {
                binding.btnCheck.isEnabled = true
            }
        }
    }

    private fun performRemoteScan() {
        if (!prefs.hasToken()) return
        toast("Escaneando red LAN...")
        binding.btnScan.isEnabled = false
        lifecycleScope.launch {
            try {
                val res = withContext(Dispatchers.IO) {
                    DetectorApiClient.triggerScan(prefs.homeBaseUrl, prefs.apiToken)
                }
                toast("Escaneo listo: ${res.totalDiscovered} equipos (${res.activeCanaries} activos).")
                refreshStatusNow()
            } catch (e: UnauthorizedException) {
                showAuthCard(e.message ?: "Token inválido.")
            } catch (e: Exception) {
                toast("No se pudo escanear LAN: ${e.message ?: "sin respuesta"}")
            } finally {
                binding.btnScan.isEnabled = true
            }
        }
    }

    private fun performAcknowledge() {
        if (!prefs.hasToken()) return
        val current = MonitorRepository.status.value
        val key = current?.let { AlertEvaluator.incidentKeyFor(it) } ?: prefs.lastIncidentKey
        if (!key.isNullOrBlank()) {
            prefs.localAckIncidentKey = key
        }
        NotificationHelper.cancelOutageAlarm(this)
        binding.btnAck.isEnabled = false

        lifecycleScope.launch {
            try {
                val (ok, msg) = withContext(Dispatchers.IO) {
                    DetectorApiClient.acknowledgeOutage(
                        prefs.homeBaseUrl,
                        prefs.cloudBaseUrl,
                        prefs.apiToken, prefs.cloudApiToken,
                        "App Android"
                    )
                }
                toast(if (ok) "Alertas silenciadas. $msg" else "Silenciado local. $msg")
                refreshStatusNow()
            } finally {
                binding.btnAck.isEnabled = true
            }
        }
    }

    private fun performWakeHost() {
        val mac = prefs.wolTargetMac
        val broadcast = prefs.wolBroadcastAddress
        val port = prefs.wolPort

        binding.btnWakeHost.isEnabled = false
        if (prefs.wolRelayEnabled) {
            toast("Enviando Magic Packet local...")
            lifecycleScope.launch {
                try {
                    val result = withContext(Dispatchers.IO) {
                        WakeOnLanSender.sendMagicPacket(mac, broadcast, port)
                    }
                    MonitorRepository.setLastRelayActivity(result.detail)
                    toast(if (result.succeeded) "Magic Packet enviado." else "Error WoL: ${result.detail}")
                } finally {
                    binding.btnWakeHost.isEnabled = true
                }
            }
            return
        }

        if (!prefs.hasToken()) {
            binding.btnWakeHost.isEnabled = true
            toast("Configurá primero el token para WoL remoto.")
            return
        }

        toast("Enviando orden Wake-on-LAN...")
        lifecycleScope.launch {
            try {
                val (localOk, cloudMsg) = withContext(Dispatchers.IO) {
                    var localSent = false
                    if (MonitorForegroundService.hasWifiConnection(applicationContext)) {
                        val localRes = WakeOnLanSender.sendMagicPacket(mac, broadcast, port, bursts = 2)
                        localSent = localRes.succeeded
                    }
                    val cloudText = try {
                        val trigger = DetectorApiClient.requestRemoteWake(
                            prefs.cloudBaseUrl,
                            prefs.cloudApiToken,
                            mac,
                            broadcast,
                            port,
                            "App Android"
                        )
                        trigger.wolStatus?.let { MonitorRepository.updateWolStatus(it) }
                        if (trigger.queued) {
                            "Orden remota encolada (#${trigger.requestId})."
                        } else {
                            "No se pudo encolar la orden remota."
                        }
                    } catch (e: UnauthorizedException) {
                        throw e
                    } catch (e: Exception) {
                        "Cloud: ${e.message ?: "sin respuesta"}"
                    }
                    localSent to cloudText
                }
                val prefix = if (localOk) "Magic Packet local enviado · " else ""
                toast("$prefix$cloudMsg")
            } catch (e: UnauthorizedException) {
                showAuthCard(e.message ?: "Token inválido.")
            } finally {
                binding.btnWakeHost.isEnabled = true
            }
        }
    }

    private fun renderWolCard(wol: WolStatusInfo?, relayActivity: String?) {
        val mac = wol?.macAddress ?: prefs.wolTargetMac
        val broadcast = wol?.broadcastAddress ?: prefs.wolBroadcastAddress
        val port = wol?.port ?: prefs.wolPort

        if (prefs.wolRelayEnabled) {
            binding.txtWolBadge.text = "Modo Puente"
            binding.txtWolBadge.setBackgroundResource(R.drawable.bg_badge_up)
            binding.txtWolBadge.setTextColor(Color.parseColor("#60A5FA"))
            binding.btnWakeHost.text = "🧪 Probar Magic Packet local"
            val lines = buildList {
                add("Objetivo: $mac → $broadcast:$port")
                add("Este celular actúa como puente WoL (poll c/10s).")
                if (!relayActivity.isNullOrBlank()) add(relayActivity)
            }
            binding.txtWolDesc.text = lines.joinToString("\n")
            return
        }

        binding.btnWakeHost.text = "⚡ Encender JAVIDESK"
        if (wol?.relayOnline == true) {
            binding.txtWolBadge.text = "Puente Online"
            binding.txtWolBadge.setBackgroundResource(R.drawable.bg_badge_up)
            binding.txtWolBadge.setTextColor(Color.parseColor("#34D399"))
        } else {
            binding.txtWolBadge.text = "Puente Offline"
            binding.txtWolBadge.setBackgroundResource(R.drawable.bg_badge_warn)
            binding.txtWolBadge.setTextColor(Color.parseColor("#FBBF24"))
        }

        val lines = buildList {
            add("Objetivo: $mac → $broadcast:$port")
            val relayName = wol?.relayName
            if (!relayName.isNullOrBlank()) {
                val ago = wol.relaySecondsAgo?.let { "hace ${it}s" } ?: "—"
                add("Puente: $relayName ($ago)")
            } else {
                add("Puente: activá \"Modo Puente WoL\" en el Samsung")
            }
            if (!wol?.pendingRequestId.isNullOrBlank()) {
                add("Orden pendiente: #${wol?.pendingRequestId}")
            }
            if (!wol?.lastResultDetail.isNullOrBlank()) {
                val statusLabel = if (wol?.lastResultSucceeded == true) "OK" else "Error"
                add("Último: $statusLabel · ${wol?.lastResultDetail}")
            }
        }
        binding.txtWolDesc.text = lines.joinToString("\n")
    }

    private fun renderStatus(s: UnifiedStatus) {
        if (prefs.hasToken()) {
            binding.cardAuth.visibility = View.GONE
            binding.mainContent.visibility = View.VISIBLE
        }

        // Source badge
        when (s.source) {
            DataSource.HOME -> {
                binding.txtSourceBadge.text = "🏠 Casa"
                binding.txtSourceBadge.setBackgroundResource(R.drawable.bg_badge_up)
                binding.txtSourceBadge.setTextColor(Color.parseColor("#34D399"))
            }
            DataSource.CLOUD -> {
                binding.txtSourceBadge.text = "☁️ Cloud"
                binding.txtSourceBadge.setBackgroundResource(R.drawable.bg_badge_warn)
                binding.txtSourceBadge.setTextColor(Color.parseColor("#FBBF24"))
            }
            DataSource.OFFLINE -> {
                binding.txtSourceBadge.text = "📡 Sin red"
                binding.txtSourceBadge.setBackgroundResource(R.drawable.bg_badge_down)
                binding.txtSourceBadge.setTextColor(Color.parseColor("#F87171"))
            }
        }

        // Hero card
        val heroBg = when {
            s.source == DataSource.OFFLINE -> R.drawable.bg_hero_offline
            s.state == EffectiveState.ONLINE -> R.drawable.bg_hero_online
            s.state == EffectiveState.OUTAGE || s.state == EffectiveState.CONNECTION_LOST -> R.drawable.bg_hero_outage
            s.state == EffectiveState.SUSPECT || s.state == EffectiveState.RECOVERING -> R.drawable.bg_hero_warn
            else -> R.drawable.bg_hero_offline
        }
        binding.cardHero.setBackgroundResource(heroBg)
        binding.txtHeroState.text = s.healthLabel
        binding.txtHeroSub.text = if (s.source == DataSource.OFFLINE && !s.errorMessage.isNullOrBlank()) {
            "${s.summary}\n${s.errorMessage}"
        } else {
            s.summary
        }

        val kText = s.effectiveThresholdK?.let { " (K=$it)" } ?: ""
        binding.pillCanaries.text = "Canarios: ${s.activeCanaries ?: "-"}$kText"
        binding.pillPower.text = "PC: ${s.activePowerScheme ?: "N/D"}"
        binding.pillCloud.text = when (s.cloudHeartbeatOk) {
            true -> "☁️ Cloud: OK"
            false -> "☁️ Cloud: Sin señal"
            null -> "☁️ Cloud: -"
        }
        binding.pillLastCheck.text = "Último: ${formatIsoTime(s.lastCheckUtc)}"

        // Active Outage / ACK Card
        val showAck = s.state == EffectiveState.OUTAGE ||
            s.state == EffectiveState.RECOVERING ||
            s.state == EffectiveState.CONNECTION_LOST
        if (showAck) {
            binding.cardAck.visibility = View.VISIBLE
            val localAcked = prefs.localAckIncidentKey != null &&
                prefs.localAckIncidentKey == AlertEvaluator.incidentKeyFor(s)
            val isAcked = s.isOutageAcknowledged || localAcked
            if (isAcked) {
                binding.cardAck.setBackgroundResource(R.drawable.bg_ack_ok)
                binding.txtAckTitle.text = "✔ Corte confirmado"
                binding.txtAckBadge.text = "Silenciado"
                binding.txtAckBadge.setBackgroundResource(R.drawable.bg_badge_up)
                binding.txtAckBadge.setTextColor(Color.parseColor("#34D399"))
                binding.txtAckDesc.setTextColor(ContextCompat.getColor(this, R.color.accent_green_text))
                val by = s.acknowledgedBy ?: "App Android"
                val at = s.acknowledgedUtc?.let { " (${formatIsoTime(it)})" } ?: ""
                binding.txtAckDesc.text = "Alertas silenciadas por $by$at. Te avisaremos cuando vuelva la luz."
                binding.btnAck.visibility = View.GONE
            } else {
                binding.cardAck.setBackgroundResource(R.drawable.bg_ack_danger)
                binding.txtAckTitle.text = if (s.state == EffectiveState.CONNECTION_LOST) {
                    "⚠️ Sin latido de casa"
                } else {
                    "⚠️ Corte de luz activo"
                }
                binding.txtAckBadge.text = "Push #${s.pushAlertCount} · Mail #${s.emailAlertCount}"
                binding.txtAckBadge.setBackgroundResource(R.drawable.bg_badge_down)
                binding.txtAckBadge.setTextColor(Color.parseColor("#F87171"))
                binding.txtAckDesc.setTextColor(ContextCompat.getColor(this, R.color.accent_red_text))
                binding.txtAckDesc.text = "Recibirás alarma sonora periódica hasta que confirmes o vuelva la luz."
                binding.btnAck.visibility = View.VISIBLE
            }
        } else {
            binding.cardAck.visibility = View.GONE
        }

        // Actions availability
        val homeReachable = s.source == DataSource.HOME
        binding.btnCheck.alpha = if (homeReachable && !s.isChecking) 1f else 0.5f
        binding.btnCheck.isEnabled = homeReachable && !s.isChecking
        binding.btnScan.alpha = if (homeReachable && !s.isScanning) 1f else 0.5f
        binding.btnScan.isEnabled = homeReachable && !s.isScanning

        // Canaries card
        binding.canariesContainer.removeAllViews()
        if (s.source == DataSource.CLOUD) {
            binding.cardCanaries.visibility = View.VISIBLE
            binding.txtKLabel.text = "Modo Cloud"
            addMutedRow(binding.canariesContainer, "Detalle por canario disponible cuando el servidor de casa responda.")
        } else if (s.priorityQueue.isEmpty()) {
            binding.cardCanaries.visibility = View.VISIBLE
            binding.txtKLabel.text = "K = ${s.effectiveThresholdK ?: "-"}"
            addMutedRow(binding.canariesContainer, "Sin canarios activos. Tocá \"Escanear LAN\".")
        } else {
            binding.cardCanaries.visibility = View.VISIBLE
            binding.txtKLabel.text = "Tope K = ${s.effectiveThresholdK ?: "-"}"
            s.priorityQueue.take(6).forEachIndexed { idx, c ->
                val row = LinearLayout(this).apply {
                    orientation = LinearLayout.HORIZONTAL
                    gravity = Gravity.CENTER_VERTICAL
                    setPadding(0, dp(9), 0, dp(9))
                }
                val left = LinearLayout(this).apply {
                    orientation = LinearLayout.VERTICAL
                    layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
                }
                val host = c.hostname?.takeIf { it.isNotBlank() }?.let { " · $it" } ?: ""
                left.addView(TextView(this).apply {
                    text = "#${idx + 1} ${c.ipAddress}$host"
                    setTextColor(ContextCompat.getColor(this@MainActivity, R.color.text_primary))
                    textSize = 13f
                })
                left.addView(TextView(this).apply {
                    text = "Score ${c.reliabilityScore.roundToInt()}% · Uptime ${c.uptimePercent}%"
                    setTextColor(ContextCompat.getColor(this@MainActivity, R.color.text_muted))
                    textSize = 11f
                    typeface = android.graphics.Typeface.MONOSPACE
                })
                val badge = TextView(this).apply {
                    text = if (c.lastProbeUp) "UP" else "DOWN"
                    textSize = 11f
                    setTypeface(null, android.graphics.Typeface.BOLD)
                    setPadding(dp(9), dp(3), dp(9), dp(3))
                    setBackgroundResource(if (c.lastProbeUp) R.drawable.bg_badge_up else R.drawable.bg_badge_down)
                    setTextColor(Color.parseColor(if (c.lastProbeUp) "#34D399" else "#F87171"))
                }
                row.addView(left)
                row.addView(badge)
                binding.canariesContainer.addView(row)
                if (idx < minOf(6, s.priorityQueue.size) - 1) addDivider(binding.canariesContainer)
            }
        }

        // Events card
        binding.eventsContainer.removeAllViews()
        if (s.recentEvents.isEmpty()) {
            addMutedRow(binding.eventsContainer, "Sin eventos registrados aún.")
        } else {
            val limited = s.recentEvents.take(10)
            limited.forEachIndexed { idx, ev ->
                val col = LinearLayout(this).apply {
                    orientation = LinearLayout.VERTICAL
                    setPadding(0, dp(9), 0, dp(9))
                }
                val top = LinearLayout(this).apply {
                    orientation = LinearLayout.HORIZONTAL
                    layoutParams = LinearLayout.LayoutParams(
                        LinearLayout.LayoutParams.MATCH_PARENT,
                        LinearLayout.LayoutParams.WRAP_CONTENT
                    )
                }
                top.addView(TextView(this).apply {
                    text = ev.eventType
                    setTextColor(ContextCompat.getColor(this@MainActivity, R.color.text_primary))
                    textSize = 12f
                    setTypeface(null, android.graphics.Typeface.BOLD)
                    layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
                })
                top.addView(TextView(this).apply {
                    text = formatIsoTime(ev.timestampUtc)
                    setTextColor(ContextCompat.getColor(this@MainActivity, R.color.text_muted))
                    textSize = 11f
                    typeface = android.graphics.Typeface.MONOSPACE
                })
                col.addView(top)
                col.addView(TextView(this).apply {
                    text = ev.message
                    setTextColor(ContextCompat.getColor(this@MainActivity, R.color.text_secondary))
                    textSize = 12f
                    setPadding(0, dp(3), 0, 0)
                })
                binding.eventsContainer.addView(col)
                if (idx < limited.size - 1) addDivider(binding.eventsContainer)
            }
        }

        updateMonitorToggleUi()
        renderWolCard(MonitorRepository.wolStatus.value, MonitorRepository.lastRelayActivity.value)
    }

    private fun updateMonitorToggleUi() {
        val enabled = prefs.monitoringEnabled
        val running = MonitorRepository.isServiceRunning.value
        val interval = prefs.pollIntervalSeconds

        if (enabled) {
            binding.btnToggleMonitor.backgroundTintList =
                ContextCompat.getColorStateList(this, R.color.accent_green_dark)
            binding.txtToggleMonitorTitle.text = "🟢 Monitoreo 24/7"
            binding.txtToggleMonitorSub.text = "Cada ${interval}s en 2° plano"
            binding.txtMonitorStatus.text = if (running) {
                "Monitoreo 24/7 activo · chequeo cada ${interval}s (fallback Cloud automático)"
            } else {
                "Monitoreo 24/7 habilitado · iniciando servicio..."
            }
        } else {
            binding.btnToggleMonitor.backgroundTintList =
                ContextCompat.getColorStateList(this, R.color.surface_btn)
            binding.txtToggleMonitorTitle.text = "⚪ Monitoreo Pausado"
            binding.txtToggleMonitorSub.text = "Tocá para reactivar"
            binding.txtMonitorStatus.text = "Monitoreo en segundo plano pausado por el usuario."
        }
    }

    private fun updatePermissionBanner() {
        val notifOk = hasNotificationPermission()
        val batteryOk = isIgnoringBatteryOptimizations()
        if (notifOk && batteryOk) {
            binding.bannerPermissions.visibility = View.GONE
            return
        }
        binding.bannerPermissions.visibility = View.VISIBLE
        binding.btnGrantNotif.visibility = if (notifOk) View.GONE else View.VISIBLE
        binding.btnIgnoreBattery.visibility = if (batteryOk) View.GONE else View.VISIBLE
        binding.txtBannerDesc.text = when {
            !notifOk && !batteryOk -> "Habilitá notificaciones y desactivá ahorro de batería para recibir alarmas 24/7."
            !notifOk -> "Habilitá el permiso de notificaciones para que suenen las alertas de corte."
            else -> "Excluí la app de la optimización de batería para que Android no detenga el monitoreo."
        }
    }

    private fun showSettingsDialog() {
        val dialogBinding = DialogSettingsBinding.inflate(LayoutInflater.from(this))
        dialogBinding.edtHomeUrl.setText(prefs.homeBaseUrl)
        dialogBinding.edtCloudUrl.setText(prefs.cloudBaseUrl)
        dialogBinding.edtCloudToken.setText(prefs.cloudApiToken)
        dialogBinding.edtToken.setText(prefs.apiToken)
        dialogBinding.edtWolMac.setText(prefs.wolTargetMac)
        dialogBinding.edtWolBroadcast.setText(prefs.wolBroadcastAddress)
        dialogBinding.chkWolRelay.isChecked = prefs.wolRelayEnabled
        dialogBinding.chkWolRelayMute.isChecked = prefs.wolRelayMuteAlarms
        when (prefs.pollIntervalSeconds) {
            in 0..35 -> dialogBinding.rb30.isChecked = true
            in 36..52 -> dialogBinding.rb45.isChecked = true
            in 53..90 -> dialogBinding.rb60.isChecked = true
            else -> dialogBinding.rb120.isChecked = true
        }

        val dialog = AlertDialog.Builder(this, R.style.Theme_DetectorIot_Dialog)
            .setView(dialogBinding.root)
            .create()

        dialogBinding.btnBatterySettings.setOnClickListener {
            requestIgnoreBatteryOptimizations()
        }

        dialogBinding.btnSaveSettings.setOnClickListener {
            val rawToken = dialogBinding.edtToken.text?.toString().orEmpty()
            val parsed = PairingParser.parseInput(rawToken)
            val typedHome = dialogBinding.edtHomeUrl.text?.toString().orEmpty()
            val typedCloud = dialogBinding.edtCloudUrl.text?.toString().orEmpty()

            prefs.homeBaseUrl = parsed?.homeBaseUrl ?: typedHome
            prefs.cloudApiToken = dialogBinding.edtCloudToken.text.toString()
            prefs.cloudBaseUrl = typedCloud
            if (parsed != null) {
                prefs.apiToken = parsed.token
            }
            prefs.wolTargetMac = dialogBinding.edtWolMac.text?.toString().orEmpty()
            prefs.wolBroadcastAddress = dialogBinding.edtWolBroadcast.text?.toString().orEmpty()
            prefs.wolRelayEnabled = dialogBinding.chkWolRelay.isChecked
            prefs.wolRelayMuteAlarms = dialogBinding.chkWolRelayMute.isChecked
            prefs.pollIntervalSeconds = when {
                dialogBinding.rb30.isChecked -> 30
                dialogBinding.rb60.isChecked -> 60
                dialogBinding.rb120.isChecked -> 120
                else -> 45
            }

            dialog.dismiss()
            toast("Configuración guardada.")
            renderWolCard(MonitorRepository.wolStatus.value, MonitorRepository.lastRelayActivity.value)
            if (prefs.monitoringEnabled && prefs.hasToken()) {
                MonitorForegroundService.refreshNow(this)
            } else {
                ensureMonitoringStarted()
            }
            refreshStatusNow()
        }

        dialog.show()
    }

    private fun hasNotificationPermission(): Boolean {
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            ContextCompat.checkSelfPermission(this, Manifest.permission.POST_NOTIFICATIONS) ==
                PackageManager.PERMISSION_GRANTED
        } else {
            true
        }
    }

    private fun isIgnoringBatteryOptimizations(): Boolean {
        val pm = getSystemService(POWER_SERVICE) as PowerManager
        return pm.isIgnoringBatteryOptimizations(packageName)
    }

    @SuppressLint("BatteryLife")
    private fun requestIgnoreBatteryOptimizations() {
        try {
            val intent = Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS).apply {
                data = Uri.parse("package:$packageName")
            }
            startActivity(intent)
        } catch (_: Exception) {
            runCatching {
                startActivity(Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS))
            }
        }
    }

    private fun openAppNotificationSettings() {
        val intent = Intent().apply {
            action = Settings.ACTION_APP_NOTIFICATION_SETTINGS
            putExtra(Settings.EXTRA_APP_PACKAGE, packageName)
        }
        runCatching { startActivity(intent) }
    }

    private fun addMutedRow(parent: LinearLayout, text: String) {
        parent.addView(TextView(this).apply {
            this.text = text
            setTextColor(ContextCompat.getColor(this@MainActivity, R.color.text_muted))
            textSize = 12f
            typeface = android.graphics.Typeface.MONOSPACE
        })
    }

    private fun addDivider(parent: LinearLayout) {
        parent.addView(View(this).apply {
            layoutParams = LinearLayout.LayoutParams(
                LinearLayout.LayoutParams.MATCH_PARENT,
                dp(1)
            )
            setBackgroundColor(ContextCompat.getColor(this@MainActivity, R.color.card_border))
        })
    }

    private fun formatIsoTime(iso: String?): String {
        if (iso.isNullOrBlank()) return "—"
        return try {
            timeFormatter.format(Instant.parse(iso))
        } catch (_: Exception) {
            iso.take(8)
        }
    }

    private fun dp(value: Int): Int = (value * resources.displayMetrics.density).roundToInt()

    private fun toast(msg: String) {
        Toast.makeText(this, msg, Toast.LENGTH_SHORT).show()
    }
}
