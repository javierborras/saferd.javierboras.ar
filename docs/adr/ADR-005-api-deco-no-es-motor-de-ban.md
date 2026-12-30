# ADR-005 · La API del Deco no es el motor de bans

Fecha: 2026-12-30  
Estado: aceptado  
Contexto: Deco X50 delante del server. Hubo un intento de PoC de la API local.

## Contexto

Se evaluó usar la API del Deco para reaccionar a un ataque. En el firmware, `black_list` bloquea MACs de clientes LAN. No hay un firewall IPv4 documentado para banear la IP WAN de un atacante. Deshabilitar el virtual server de RDP cortaría también el acceso propio por `PUERTO_WAN_RDP`.

El directorio `deco-poc` del workspace anterior no era un PoC completo: clone del SDK `tplink-deco-api` 2.2.0, entorno virtual roto, sin scripts ni resultados guardados. La notebook de esa sesión no alcanzaba `IP_LAN`.

Guardar la password del Deco en el server aumenta superficie y no aporta el ban.

## Decisión

1. El motor de bans es Windows Firewall en el host, no el Deco.
2. La API del Deco queda para más adelante, solo lectura: forwards y WAN.
3. No se guarda la password del Deco en el server en esta fase.
4. No se versiona el clone del SDK ni un `.venv` en este repo. Si hace falta un PoC, se arma limpio y acotado a lectura.

## Consecuencias

- Un atacante de internet se contiene en Windows, no en la LAN Wi-Fi.
- El inventario de forwards sigue siendo manual (app Deco) hasta que exista un lector de solo lectura.
- [ADR-001](ADR-001-respuesta-ante-ataque.md) sigue siendo la política de respuesta.
