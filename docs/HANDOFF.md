# Handoff para continuar en otra sesión

Fecha: 2026-12-30  
Repo: `C:\Mis Repos\saferd.javierboras.ar`  
Origen del código: `C:\RepoDoS` (copia limpia; el original sigue ahí)

Leé esto primero, después [`PLAN.md`](PLAN.md) y los [ADR](adr/).

## Objetivo

Bajar el riesgo del server Windows con IIS y RDP, detrás de Huawei + TP-Link Deco. El cierre de RDP, Cloudflare y CrowdSec está planificado. **Hoy no se toca router, VPN ni Cloudflare.**

## Qué está hecho

- Plan de seguridad en `docs/PLAN.md`.
- **Port Watch** (.NET 9, SOLID):
  - Observa listeners y conexiones sensibles.
  - Primer snapshot = baseline, sin alertas.
  - API local `http://127.0.0.1:5056`.
  - Instalador `PortWatch.Setup.exe` vía `port-watch\scripts\build-installer.ps1`.
  - Ban automático en Windows Firewall: 5 fallos RDP (`Event ID 4625`, LogonType 3 o 10) de la misma IP pública en 15 minutos → ban 24 h.
  - No banea LAN, loopback, whitelist, ni por una sesión RDP exitosa.
  - No banea IPs de socket en 80/443.
  - Rescate: `C:\ProgramData\PortWatch\unban.txt` o `POST /api/bans/unban`.
  - El servicio tiene que correr como `LocalSystem`.
- **Detector IoT** ya existía (cortes de luz, tray, dashboard, Android, Cloud Watchdog). En esta fase se le agregó:
  - `POST /api/integrations/portwatch` solo desde loopback.
  - `GET /api/ports` para el dashboard.
  - Sección de puertos y bans activos.
- Tests de la última sesión conocida: Port Watch 13/13, Detector IoT 26/26.

## Qué no está hecho

- Inventario W0 en el server real. El server `192.168.68.105` no se inventarió desde la notebook.
- Instalar Port Watch en el server.
- Sacar RDP de internet / Tailscale.
- Encerrar 80/443 detrás de Cloudflare.
- CrowdSec.
- PoC usable de la API del Deco. En `C:\RepoDoS\deco-poc` solo había un clone del SDK `tplink-deco-api` 2.2.0, un `.venv` roto y ningún script de PoC. **No se copió a este repo.**
- `docs/inventory.md` y runbooks de W0–W6.

## Decisiones que no hay que reabrir sin motivo

Ver ADR:

1. Ante ataque: ban de IP pública en Windows Firewall, no reinicio, no cortar RDP 15 min, no blacklist del Deco.
2. Fase actual = Port Watch. No tocar router/Cloudflare/VPN todavía.
3. Integración con Detector IoT por loopback.
4. La API del Deco sirve más adelante para leer forwards/WAN, no para banear atacantes WAN.
5. Arquitectura objetivo: cerrar superficie primero, CrowdSec después.

Forwards vigentes (app Deco, 2026-12-29):

- `80` → `192.168.68.105:80`
- `443` → `192.168.68.105:443`
- `43389` → `192.168.68.105:3389`

Port Watch mira puertos internos (`3389`, no `43389`).

## Cómo trabajar

```powershell
dotnet test .\port-watch\PortWatch.slnx
dotnet test .\detector-iot\DetectorIot.slnx
dotnet run --project .\port-watch\src\PortWatch.Service\PortWatch.Service.csproj
.\detector-iot\scripts\run-dev.ps1
```

Secretos locales (SMTP, heartbeat, keystore Android) están en `.env` en la raíz del repo. Ese archivo no se versiona. La plantilla es `.env.example`. Detector IoT carga `.env` al arrancar.

## Siguiente paso recomendado

1. Confirmar acceso al server (LAN, consola o RDP actual).
2. Instalar Port Watch con `port-watch\scripts\install-service.ps1`.
3. Recién después retomar W0–W2 del plan: inventario y sacar RDP de internet.
