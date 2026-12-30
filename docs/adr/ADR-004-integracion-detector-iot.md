# ADR-004 · Integración Port Watch ↔ Detector IoT

Fecha: 2026-12-29  
Estado: aceptado  
Contexto: Detector IoT ya tiene dashboard, tray, mail y push. Port Watch es un servicio aparte.

## Contexto

Hacía falta ver puertos y bans sin armar otro dashboard. Detector IoT ya corre en el host y publica `http://127.0.0.1:5055`.

Port Watch no debe depender de Detector IoT para observar o banear. Si el monitor de luz está caído, el watcher y el firewall tienen que seguir.

## Decisión

1. Port Watch escucha solo en loopback (`127.0.0.1:5056`).
2. Publica eventos en `POST /api/integrations/portwatch` de Detector IoT, también solo loopback.
3. El dashboard lee `GET /api/ports` y muestra bans activos.
4. Detector IoT reenvía alertas por los canales que ya tenga configurados.
5. Si Detector IoT no responde, Port Watch sigue observando y baneando.

## Consecuencias

- Hay un solo lugar para mirar luz y puertos.
- La integración no abre un puerto nuevo a LAN ni a internet.
- Los dos servicios se instalan y se prueban por separado.
