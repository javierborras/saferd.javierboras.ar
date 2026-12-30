# saferd.javierboras.ar

Repo de trabajo para endurecer el server Windows (`IP_SERVIDOR`) y continuar el desarrollo desde otra sesión.

La fase actual es **Port Watch**: observa puertos, avisa en Detector IoT y banea IPs públicas en Windows Firewall según [ADR-001](docs/adr/ADR-001-respuesta-ante-ataque.md). La integración Deco y Terminals está en pruebas locales.

## Qué hay implementado

| Carpeta | Qué es |
| --- | --- |
| [`deco/`](deco/) | Biblioteca TMP, gateway mTLS y pruebas |
| [`terminals/`](terminals/) | Cliente Windows con plugin RDP |
| [`shared/`](shared/) | Contrato HTTP común a cliente y gateway |
| [`research/deco/`](research/deco/) | Investigación de las API y resultados |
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
./build-rdp.ps1
dotnet test .\port-watch\PortWatch.slnx
dotnet test .\detector-iot\DetectorIot.slnx
```

4. El siguiente paso operativo sigue siendo instalar Port Watch en el server, no cerrar RDP todavía.

## Secretos

Los valores locales viven en `.env` (SMTP, heartbeat, keystore Android). Ese archivo no se versiona. La plantilla sin secretos es [`.env.example`](.env.example).

Detector IoT carga `.env` al arrancar. Si instalás el servicio, `detector-iot\scripts\install-service.ps1` copia `.env` junto al ejecutable.

## Consolidación

Ver el [plan de monolito en capas y limpieza](docs/CONSOLIDACION.md). En la primera compilación, build-rdp.ps1 descarga Terminals en una revisión fija y completa los archivos faltantes. El repositorio mantiene la licencia y solo los tres archivos personalizados. Para recuperar fuentes faltantes ejecutar ./Restore-Terminals.ps1. No editar fuentes ignoradas sin añadirlas expresamente al conjunto de cambios versionados.
