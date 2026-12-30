# Detector IoT — Monitor de Corte de Luz (Windows Service + Tray + Dashboard)

Arquitectura monolítica en **.NET 9 (C#)** diseñada bajo principios **SOLID** para detectar cortes de energía en tu red local sin depender de dispositivos específicos.

## Cómo funciona

1. **Escaneo automático cada 2 horas (`DiscoveryWorker`)**:
   - Barre la subred LAN local, consulta la tabla ARP para identificar equipos por **MAC + IP + Hostname** y actualiza el inventario en SQLite.
   - Auto-excluye el gateway local, la propia PC y patrones de equipos con batería (notebooks/celulares).
   - **Protección**: nunca corre escaneos automáticos si el estado actual es `Outage` o `Suspect`.
2. **Cola priorizada de canarios (`CanaryQueueSelector`)**:
   - Ordena los canarios activos por *score* de estabilidad (uptime histórico). Si un equipo se duerme o falla, baja automáticamente en la cola.
3. **Verificación en cascada cada 10 minutos (`CascadeCheckWorker`)**:
   - Consulta al canario `#1` de la cola. Si responde `UP`, corta inmediatamente (hay luz).
   - Si falla, pasa al `#2`, `#3`, ... hasta el tope de confianza `K = 5` (configurable).
   - Si los `K` canarios consecutivos fallan, verifica el **Gateway local** (`GatewayGuard`). Si el gateway responde `UP`, hace una re-verificación rápida a los 30s y, si persiste la caída, declara **`Outage`** y dispara el correo SMTP.
   - Durante un corte, chequea cada 60s y envía correo de recuperación con la duración exacta apenas vuelve la luz.
4. **Reporte diario de salud (`DailyHealthReportWorker`)**:
   - Envía 1 correo al día (por defecto a las `09:00`) con el estado general de salud, top 5 canarios y cortes de las últimas 24h.
5. **Tray Icon + Dashboard Web**:
   - `DetectorIot.Tray` corre en la bandeja de Windows (Session 1), muestra el estado con ícono de color (verde/amarillo/rojo/gris), permite forzar escaneo/chequeo y abre el dashboard en `http://127.0.0.1:5055`.
6. **Port Watch (`port-watch/`)**:
   - Servicio aparte que vigila listeners y conexiones de puertos sensibles.
   - Publica eventos en `POST /api/integrations/portwatch` (solo loopback).
   - El dashboard lee `GET /api/ports` y muestra bans activos.
   - El ban de IPs lo aplica Port Watch en Windows Firewall. Detector IoT no modifica router ni VPN.

## Instalación como Windows Service

Ejecutar en PowerShell como **Administrador**:

```powershell
.\scripts\install-service.ps1
```

Para desinstalar:

```powershell
.\scripts\uninstall-service.ps1
```

Para probar en desarrollo sin instalar servicio:

```powershell
.\scripts\run-dev.ps1
```

Los secretos locales (SMTP y heartbeat) se leen desde `.env` en la raíz del repo. Usá `.env.example` como plantilla.
