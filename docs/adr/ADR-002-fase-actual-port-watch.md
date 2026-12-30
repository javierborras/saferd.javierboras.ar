# ADR-002 · Fase actual: Port Watch, sin tocar borde

Fecha: 2026-12-29  
Estado: aceptado  
Contexto: el plan completo pide inventario, Tailscale, Cloudflare y CrowdSec. El operador acotó el primer entregable.

## Contexto

El server publica HTTP `80`, HTTPS `443` y RDP externo `PUERTO_WAN_RDP`. El plan de fondo sigue siendo sacar de internet lo que no tiene que ser público. En esta fase el operador pidió un watcher de puertos, instalador Windows, código SOLID e integración con Detector IoT, que ya monitorea cortes de luz.

No había inventario W0 del server real. Tocar firewall del router, Cloudflare o VPN sin camino de rescate puede dejar el server inaccesible.

## Decisión

La fase actual entrega solo esto:

1. Proyecto `port-watch`: watcher de listeners y conexiones.
2. Instalador Windows.
3. Integración con `detector-iot` para dashboard y alertas.
4. Ban local en Windows Firewall según [ADR-001](ADR-001-respuesta-ante-ataque.md).

En esta fase **no** se cambia router, Cloudflare, VPN, ni se cierra RDP.

## Consecuencias

- Port Watch reduce daño mientras `PUERTO_WAN_RDP` siga publicado. No reemplaza sacar RDP de internet.
- El siguiente paso operativo es instalar el servicio en el server.
- W0–W6 del plan quedan documentados para cuando se retome el cierre de superficie ([ADR-006](ADR-006-cerrar-superficie-antes-que-crowdsec.md)).
