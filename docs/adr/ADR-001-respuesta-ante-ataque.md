# ADR-001 · Respuesta ante ataque detectado

Fecha: 2026-12-29  
Estado: aceptado  
Contexto: Port Watch en el server `IP_SERVIDOR`, detrás del Deco X50.

## Contexto

El Deco publica tres forwards hacia el server:

| Servicio | Puerto externo | IP interna | Puerto interno | Protocolo |
| --- | --- | --- | --- | --- |
| HTTP | 80 | IP_SERVIDOR | 80 | TCP |
| HTTPS | 443 | IP_SERVIDOR | 443 | TCP |
| RDP | PUERTO_WAN_RDP | IP_SERVIDOR | 3389 | TCP y UDP |

Port Watch corre en el Windows y ve los puertos internos. El `PUERTO_WAN_RDP` solo existe en el Deco.

Hasta este ADR, Port Watch observaba y avisaba. No bloqueaba.

## Decisión

Cuando haya un ataque, la respuesta automática es **banear la IP pública remota en Windows Firewall**, con vencimiento, y solo si el puerto afectado está publicado a internet.

### Qué se hace

1. Banear en Windows Firewall la IP pública del atacante.
2. Aplicar el ban solo en puertos publicados: interno `3389` para RDP. `80` y `443` se observan; no se banea la IP del socket porque puede ser Cloudflare.
3. Disparar el ban por fallos de login RDP (`Event ID 4625`) desde una IP pública, no por una conexión RDP exitosa. El operador también entra por `PUERTO_WAN_RDP`.
4. Umbral inicial: 5 fallos de la misma IP en 15 minutos.
5. Duración inicial del ban: 24 horas.
6. Nunca banear loopback, LAN `IP_LAN/24`, `IP_LAN/24`, link-local ni IPs de whitelist.
7. Dejar un `unban.txt` de rescate y endpoints locales de listado / unban.

### Qué no se hace

| Acción | Veredicto | Motivo |
| --- | --- | --- |
| Reiniciar el server | No | Corta sesiones unos minutos y el puerto publicado vuelve a quedar abierto. |
| Detener RDP 15 minutos de forma automática | No | Te deja afuera y el forward `PUERTO_WAN_RDP` sigue publicado. Queda solo como acción manual de emergencia, apagada por defecto. |
| Banear por conexión RDP establecida | No | Una sesión tuya desde internet se vería igual que un atacante. |
| Banear IPs de socket en 80/443 | No | Si el sitio pasa por Cloudflare, Windows ve el nodo de Cloudflare. |
| Usar la API del Deco para banear | No | `black_list` bloquea MACs de la LAN, no IPs WAN. No hay firewall IPv4 documentado para banear un atacante de internet. |
| Guardar la password del Deco en el server | No | La API local sirve más adelante para leer forwards y WAN, no como motor de bans. |

## Consecuencias

- Port Watch pasa de watcher a watcher + enforcement local en Windows Firewall.
- El servicio tiene que correr como `LocalSystem` para leer el log Security y escribir reglas de firewall.
- Un falso positivo se corrige con unban local o `unban.txt`, sin reabrir el diseño.
- El cierre de RDP a internet sigue siendo el control de fondo; el ban es contención mientras `PUERTO_WAN_RDP` siga publicado.

## Puertos publicados vigentes

Fuente: app Deco, 2026-12-29.

- `80` → `IP_SERVIDOR:80`
- `443` → `IP_SERVIDOR:443`
- `PUERTO_WAN_RDP` → `IP_SERVIDOR:3389`
