package ar.javierborras.detectoriot

import ar.javierborras.detectoriot.data.PairingParser
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Test

class PairingParserTest {

    @Test
    fun parsePlainToken() {
        val result = PairingParser.parseInput("  my-secret-token-123  ")
        assertNotNull(result)
        assertEquals("my-secret-token-123", result!!.token)
        assertNull(result.homeBaseUrl)
    }

    @Test
    fun parseHashTokenUrl() {
        val result = PairingParser.parseInput("https://iot.javierborras.ar/mobile.html#token=abc%2B123%3D")
        assertNotNull(result)
        assertEquals("abc+123=", result!!.token)
        assertEquals("https://iot.javierborras.ar", result.homeBaseUrl)
    }

    @Test
    fun parseQueryTokenUrlWithPort() {
        val result = PairingParser.parseInput("http://192.168.1.50:5055/mobile.html?token=lanTok99")
        assertNotNull(result)
        assertEquals("lanTok99", result!!.token)
        assertEquals("http://192.168.1.50:5055", result.homeBaseUrl)
    }

    @Test
    fun parseEmptyOrUrlWithoutTokenReturnsNull() {
        assertNull(PairingParser.parseInput("   "))
        assertNull(PairingParser.parseInput("https://iot.javierborras.ar/mobile.html"))
    }

    @Test
    fun normalizeBaseUrlRemovesTrailingSlash() {
        assertEquals("https://iot.javierborras.ar", PairingParser.normalizeBaseUrl("  https://iot.javierborras.ar///  "))
    }
}
