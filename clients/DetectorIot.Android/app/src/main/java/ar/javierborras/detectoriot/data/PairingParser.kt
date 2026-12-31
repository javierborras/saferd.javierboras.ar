package ar.javierborras.detectoriot.data

import java.net.URI
import java.net.URLDecoder
import java.nio.charset.StandardCharsets

data class ParsedPairing(
    val token: String,
    val homeBaseUrl: String?
)

object PairingParser {
    private val tokenParamRegex = Regex("""(?:^|[?#&])token=([^&#]+)""", RegexOption.IGNORE_CASE)

    fun parseInput(rawInput: String): ParsedPairing? {
        val trimmed = rawInput.trim()
        if (trimmed.isEmpty()) return null

        val looksLikeUrl = trimmed.startsWith("http://", ignoreCase = true) ||
            trimmed.startsWith("https://", ignoreCase = true)

        if (!looksLikeUrl) {
            return ParsedPairing(token = trimmed, homeBaseUrl = null)
        }

        val tokenMatch = tokenParamRegex.find(trimmed) ?: return null
        val encodedToken = tokenMatch.groupValues[1]
        val decodedToken = try {
            URLDecoder.decode(encodedToken, StandardCharsets.UTF_8.name()).trim()
        } catch (_: Exception) {
            encodedToken.trim()
        }
        if (decodedToken.isEmpty()) return null

        val homeBaseUrl = try {
            val uri = URI(trimmed)
            if (!uri.scheme.isNullOrBlank() && !uri.host.isNullOrBlank()) {
                val portPart = if (uri.port != -1) ":${uri.port}" else ""
                normalizeBaseUrl("${uri.scheme}://${uri.host}$portPart")
            } else {
                null
            }
        } catch (_: Exception) {
            null
        }

        return ParsedPairing(token = decodedToken, homeBaseUrl = homeBaseUrl)
    }

    fun normalizeBaseUrl(url: String): String {
        return url.trim().trimEnd('/')
    }
}
