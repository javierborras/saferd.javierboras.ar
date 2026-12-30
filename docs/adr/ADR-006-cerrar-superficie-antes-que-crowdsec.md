# ADR-006 · Cerrar superficie antes que CrowdSec

Fecha: 2026-12-29  
Estado: aceptado  
Contexto: plan de endurecimiento del server. Research de CrowdSec, IPBan, Cloudflare y fail2ban propio.

## Contexto

Un fail2ban en Windows frena fuerza bruta y escaneos. Un DDoS volumétrico satura el enlace o el NAT antes de llegar a Windows. RDP publicado a internet es el riesgo más grande. Cambiar el puerto `3389` no alcanza: hoy está en `PUERTO_WAN_RDP`.

Tailscale es el acceso remoto preferido frente a WireGuard del Deco mientras haya doble NAT Huawei + Deco. Cloudflare ya está delante de los sitios; falta impedir el bypass al origen.

## Decisión

Cuando se retome el plan de fondo, el orden es:

1. Inventario y camino de rescate (W0–W1).
2. Sacar RDP de internet; acceso por LAN o Tailscale (W2).
3. Encerrar 80/443 detrás de Cloudflare, Tunnel o allowlist (W3).
4. Recién entonces CrowdSec + bouncer de Windows Firewall (W4).
5. Dashboard propio solo si hace falta. El enforcement sigue en CrowdSec o Cloudflare.

Plan B si CrowdSec no puede usar su API central: IPBan + WAF de Cloudflare + IIS Dynamic IP Restrictions.

No se usan IP Access Rules de Cloudflare como motor de bans. No se instala nada con `iex` / `DownloadString` desde GitHub.

## Consecuencias

- Port Watch es contención temporal, no el cierre de v1.
- v1 de fondo cierra cuando RDP no es público, los sitios salen solo por Cloudflare y CrowdSec banea lo que todavía llegue.
- El detalle de workflows está en [`../PLAN.md`](../PLAN.md).
