package ar.javierborras.detectoriot.monitor

import ar.javierborras.detectoriot.model.UnifiedStatus
import ar.javierborras.detectoriot.model.WolStatusInfo
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

object MonitorRepository {
    private val _status = MutableStateFlow<UnifiedStatus?>(null)
    val status: StateFlow<UnifiedStatus?> = _status.asStateFlow()

    private val _isServiceRunning = MutableStateFlow(false)
    val isServiceRunning: StateFlow<Boolean> = _isServiceRunning.asStateFlow()

    private val _authError = MutableStateFlow<String?>(null)
    val authError: StateFlow<String?> = _authError.asStateFlow()

    private val _isRefreshing = MutableStateFlow(false)
    val isRefreshing: StateFlow<Boolean> = _isRefreshing.asStateFlow()

    private val _wolStatus = MutableStateFlow<WolStatusInfo?>(null)
    val wolStatus: StateFlow<WolStatusInfo?> = _wolStatus.asStateFlow()

    private val _lastRelayActivity = MutableStateFlow<String?>(null)
    val lastRelayActivity: StateFlow<String?> = _lastRelayActivity.asStateFlow()

    fun updateStatus(value: UnifiedStatus) {
        _status.value = value
        _authError.value = null
        if (value.wolStatus != null) {
            _wolStatus.value = value.wolStatus
        }
    }

    fun updateWolStatus(value: WolStatusInfo?) {
        _wolStatus.value = value
    }

    fun setLastRelayActivity(message: String?) {
        _lastRelayActivity.value = message
    }

    fun setServiceRunning(running: Boolean) {
        _isServiceRunning.value = running
    }

    fun setAuthError(message: String?) {
        _authError.value = message
    }

    fun setRefreshing(refreshing: Boolean) {
        _isRefreshing.value = refreshing
    }
}
