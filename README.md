# saferd.javierboras.ar

Repo de trabajo para endurecer el server Windows (`192.168.68.105`) y continuar el desarrollo desde otra sesión.

La fase actual es **Port Watch**: observa puertos, avisa en Detector IoT y banea IPs públicas en Windows Firewall según [ADR-001](docs/adr/ADR-001-respuesta-ante-ataque.md). Router, Cloudflare y VPN quedan para después.

## Qué hay implementado

| Carpeta | Qué es |
| --- | --- |
| [`port-watch/`](port-watch/) | Watcher .NET 9, instalador Windows, bans de firewall |
| [`detector-iot/`](detector-iot/) | Monitor de cortes de luz + dashboard que muestra puertos y bans |
| [`docs/PLAN.md`](docs/PLAN.md) | Plan de seguridad, fuente de verdad |
| [`docs/HANDOFF.md`](docs/HANDOFF.md) | Estado para retomar en otra sesión |
| [`docs/adr/`](docs/adr/) | Decisiones de arquitectura |

## Cómo seguir

1. Abrí esta carpeta en una sesión nueva.
2. Leé [`docs/HANDOFF.md`](docs/HANDOFF.md) y [`docs/PLAN.md`](docs/PLAN.md).
3. Corré los tests:

```powershell
dotnet test .\port-watch\PortWatch.slnx
dotnet test .\detector-iot\DetectorIot.slnx
```

4. El siguiente paso operativo sigue siendo instalar Port Watch en el server, no cerrar RDP todavía.

## Secretos

Los valores locales viven en `.env` (SMTP, heartbeat, keystore Android). Ese archivo no se versiona. La plantilla sin secretos es [`.env.example`](.env.example).

Detector IoT carga `.env` al arrancar. Si instalás el servicio, `detector-iot\scripts\install-service.ps1` copia `.env` junto al ejecutable.
