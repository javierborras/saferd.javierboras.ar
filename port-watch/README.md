# Port Watch

Watcher de puertos para el server Windows. Observa listeners y conexiones sensibles, guarda el historial y publica alertas en Detector IoT.

Si una IP pública falla 5 logins RDP en 15 minutos, la banea 24 horas en Windows Firewall. No toca router, Cloudflare ni VPN. No banea LAN ni por una sesión RDP exitosa.

Rescate: escribí la IP en `C:\ProgramData\PortWatch\unban.txt` o `POST http://127.0.0.1:5056/api/bans/unban`.

## Qué vigila

- Listeners TCP/UDP: avisa si aparece o desaparece un puerto.
- Conexiones establecidas a `3389`, `445`, `5985`, `5986`.
- El primer snapshot es baseline: no dispara alertas.

## Capas

| Proyecto | Responsabilidad |
| --- | --- |
| `PortWatch.Domain` | Modelos y contratos |
| `PortWatch.Application` | Diff, política de alertas, coordinación |
| `PortWatch.Infrastructure` | Lectura Windows, SQLite, cliente de Detector IoT |
| `PortWatch.Service` | Windows Service + API local `127.0.0.1:5056` |
| `PortWatch.Setup` | Instalador |

## Instalar

En PowerShell como Administrador:

```powershell
.\scripts\install-service.ps1
```

O compilá el instalador y ejecutalo:

```powershell
.\scripts\build-installer.ps1
.\artifacts\setup\PortWatch.Setup.exe
```

API local: `http://127.0.0.1:5056/api/status`

Si Detector IoT está en `http://127.0.0.1:5055`, el dashboard muestra la sección de puertos y reenvía las alertas por los canales que ya tengas configurados.

## Desarrollo

```powershell
dotnet test .\PortWatch.slnx
dotnet run --project .\src\PortWatch.Service\PortWatch.Service.csproj
```
