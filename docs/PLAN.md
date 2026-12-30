> Para rutas y comandos vigentes consultar [README](../README.md) y [ADR-005](ADR-005.md). Las referencias a servicios independientes son históricas.

# Plan de seguridad del server

Fecha: 2026-12-29  
Estado: fase actual = watcher de puertos. Infraestructura, VPN, CrowdSec y cierre de RDP quedan para después.  
Alcance: Windows con IIS y RDP, detrás de Huawei + TP-Link Deco.

Este documento es la fuente de verdad del proyecto. El research previo del chat se usa como referencia, no como orden de implementación.

Los dominios de ejemplo y los identificadores de red sustituyen datos locales. Consultar el inventario privado para operar. Ver también el [plan de consolidación](CONSOLIDACION.md).

## 1. Objetivo

Bajar el riesgo real del server en este orden:

1. Sacar de internet todo lo que no tiene que ser público.
2. Dejar los sitios web alcanzables solo a través de Cloudflare.
3. Poner detección y bloqueo en el host para lo que todavía llegue.
4. Recién después, si hace falta, armar un dashboard propio.

Un fail2ban en Windows frena fuerza bruta, escaneos y floods HTTP livianos. Un DDoS volumétrico satura el enlace del ISP o el NAT del Huawei/Deco antes de llegar a Windows. Eso lo tiene que absorber Cloudflare o el ISP.

## 2. Decisión

### Qué se hace

| Orden | Acción | Por qué |
| --- | --- | --- |
| 1 | Sacar RDP de internet | Es el control que más reduce riesgo. Cambiar el puerto 3389 no alcanza. |
| 2 | Encerrar 80/443 detrás de Cloudflare | `example.org` y `sitio.example.org` ya resuelven a Cloudflare. Falta impedir el bypass al origen. |
| 3 | Instalar CrowdSec + bouncer de Windows Firewall | Cubre RDP/SMB, IIS, parte el firewall de a 1000 IPs y aporta lista comunitaria. |
| 4 | Dashboard propio, solo si hace falta | El research de AutoGuard ya es un producto. Como v1 retrasa el cierre de puertos. |

### Qué se deja para después o se descarta en v1

| Pieza | Veredicto | Motivo |
| --- | --- | --- |
| IPBan | Plan B | Mejor si se quiere todo local y sin API central. IIS queda más flojo. |
| `block-rdp-bruteforce` | Solo la idea | Sirve el patrón de ventanas 15 min / 1 h / 6 h. No cubre web. |
| Motor propio .NET + dashboard | Fase 2 | Enforcement sigue en CrowdSec o Cloudflare. El dashboard lee y opera. |
| IP Access Rules de Cloudflare como motor de bans | No | Cloudflare las marca como legado y pide custom rules + IP lists. |
| Feeds públicos crudos al firewall | No en v1 | Riesgo de falsos positivos. CrowdSec ya aporta lista comunitaria. |
| `iex` / `DownloadString` desde GitHub | No | Instalar MSI o zip oficial, con hash, desde el release. |

### Acceso remoto: Tailscale primero

El research asume WireGuard nativo en el Deco. Eso depende del modelo y del firmware, exige modo router, y con Huawei delante suele haber doble NAT: el UDP de WireGuard hay que publicarlo en los dos equipos.

Tailscale entra al server y a tus dispositivos, atraviesa CGNAT y no pide port forward. Si más adelante el Deco tiene WireGuard y el Huawei está en bridge, se puede migrar.

### Plan B

Si CrowdSec no puede registrarse en su API central y se quiere todo local: IPBan + WAF/reglas de Cloudflare + IIS Dynamic IP Restrictions.

## 3. Arquitectura objetivo

Tres caminos distintos:

- **Administración:** RDP, Web Deploy y puertos internos como 8085 solo por LAN o Tailscale.
- **Sitios web:** el visitante pega a Cloudflare. El origen no se publica crudo.
- **Detección:** CrowdSec lee Security Log e IIS, y el bouncer escribe el firewall de Windows.

```
Vos, desde afuera
  dispositivo → Tailscale → RDP al server (LAN o IP 100.x)

Visitante web
  browser → Cloudflare → Tunnel o 443 filtrado → IIS

Bot
  no encuentra 3389
  si pega a la IP pública en 80/443, el firewall lo tira
  si pasa por Cloudflare, WAF y CrowdSec lo ven con la IP real
```

### Capas

| Capa | Control | Qué corta |
| --- | --- | --- |
| WAN / ISP | Sin forwards de RDP, SMB, WinRM, SQL, 8085 | Escaneo y fuerza bruta directa al Windows |
| Borde Cloudflare | Proxy o Tunnel + WAF / bot fight | DDoS volumétrico y abuso HTTP antes del módem |
| Firewall Windows | RDP solo LAN + Tailscale; 80/443 solo Cloudflare, o cerrados si hay Tunnel | Bypass del proxy pegándole a la IP pública |
| CrowdSec | Escenarios Windows + IIS, ban en firewall | Lo que todavía toque un puerto publicado |
| Identidad | NLA, cuentas no obvias, passwords largos, updates | El login si alguien igual llega a RDP o a una app |

### Condición para logs útiles

IIS tiene que guardar `CF-Connecting-IP`. Si CrowdSec banea la IP del nodo de Cloudflare, se cae el sitio para todos. Mientras 80/443 sigan publicados, la whitelist de rangos de Cloudflare es obligatoria.

Preferencia de origen:

1. **Cloudflare Tunnel:** se cierran 80/443 en WAN. Es el modo más limpio.
2. **Allowlist:** 80/443 publicados, pero el firewall de Windows solo acepta IPs oficiales de Cloudflare.

## 4. Hechos conocidos hoy

Estos datos salen de esta sesión y de memoria previa. No reemplazan el inventario W0.

| Hecho | Estado |
| --- | --- |
| Máquina de trabajo | Notebook `EQUIPO_LOCAL`, no el server. Sin IIS. |
| LAN de esta sesión | Wi-Fi `IP_LAN`. El server conocido es `IP_SERVIDOR` y no respondió desde acá. |
| DNS público | `example.org` y `sitio.example.org` apuntan a IPs de Cloudflare. |
| Origen web al chequear | `sitio.example.org` devolvió 502 vía Cloudflare. El apex no contestó a tiempo. |
| Deploy conocido | IIS `SITIO_IIS` en `IP_SERVIDOR`, binding interno reservado, publicado por Cloudflare. |
| Redes citadas en el research | LAN Deco `IP_LAN/24`, LAN Huawei `IP_LAN/24`. Hay que confirmarlas en W0. |

## 5. Datos que faltan antes de implementar

| Pregunta | Por qué importa |
| --- | --- |
| ¿Hay acceso al server por LAN, consola o RDP actual? | Sin eso no corre W0. |
| Modelo y firmware del Deco; ¿Huawei en bridge? | Define si Tailscale es obligatorio o si WireGuard del Deco es viable. |
| Lista real de port forwards | Puede haber 3389, 80, 443, 8085, Web Deploy u otros. |
| ¿Todos los sitios pasan por Cloudflare? | Un hostname en DNS gris deja el origen expuesto. |
| ¿Se acepta Tailscale? | Cambia W2. Es el camino más corto con doble NAT. |
| ¿CrowdSec puede registrarse en su API, o todo local? | Si es todo local, el plan B es IPBan + Cloudflare WAF. |

## 6. Workflows

El orden es deliberado: inventario y rescate, después cierre de superficie, después sensor. CrowdSec con RDP todavía publicado baja ruido y deja el problema de fondo.

No se cierra RDP hasta que el acceso alternativo funcione. No se toca el firewall sin un camino de rescate.

### W0 · Inventario

**Objetivo:** saber qué está publicado hoy, con un camino de rescate, antes de tocar nada.

1. Entrar al server por un canal que no dependa del cambio: consola, LAN o RDP actual.
2. Anotar OS, sitios IIS, bindings, puertos en listen y reglas inbound Allow.
3. En Deco y Huawei, listar cada port forward: puerto externo, IP interna, puerto interno.
4. Confirmar si Huawei está en bridge o si hay doble NAT `IP_LAN/24` → `IP_LAN/24`.
5. Sacar 5 eventos 4625 y ver si la IP de origen es pública real.
6. Mirar un log IIS: ¿aparece `CF-Connecting-IP` o solo la IP de Cloudflare?
7. Anotar modelo y firmware del Deco.

**Hecho cuando:** hay una tabla de puertos publicados y un acceso de rescate confirmado.

Comandos de lectura útiles, en PowerShell como Administrador, en el server:

```powershell
Get-NetFirewallProfile | Select-Object Name, Enabled
Get-NetTCPConnection -State Listen | Sort-Object LocalPort
Get-Website | Format-Table Name, State, Bindings
Get-WinEvent -FilterHashtable @{LogName='Security'; Id=4625} -MaxEvents 5 | Format-List TimeCreated, Message
```

### W1 · Rescate y backup

**Objetivo:** poder deshacer un lockout en dos minutos.

1. Exportar reglas de firewall y una captura de los forwards del router.
2. Dejar una sesión LAN o consola abierta durante todos los cambios.
3. Crear un usuario admin de rescate que no se use en el día a día.
4. Anotar cómo entrar si Tailscale o Cloudflare fallan.

**Hecho cuando:** hay backup de firewall/forwards y una vía de entrada independiente.

### W2 · RDP fuera de internet

**Objetivo:** que 3389 deje de existir en la WAN, sin perder el escritorio remoto.

1. Instalar Tailscale en el server, en la notebook y en el celular.
2. Probar `mstsc` a la IP Tailscale del server, con NLA activo.
3. Recién entonces borrar el forward de RDP en Deco y, si existe, en Huawei.
4. En Windows Firewall, limitar Remote Desktop a LAN + rango Tailscale.
5. Desde una red externa, confirmar que el puerto público ya no acepta.

**Hecho cuando:** RDP anda por Tailscale y el puerto público queda cerrado.

Si más adelante se migra a WireGuard del Deco, el criterio no cambia: RDP sigue sin publicarse a internet.

### W3 · Origen web encerrado

**Objetivo:** que 80/443 no se puedan usar para saltar Cloudflare.

1. Inventariar todos los hostnames y cuáles están en naranja.
2. Agregar `CF-Connecting-IP` al log W3C de cada sitio IIS.
3. Elegir Tunnel si se pueden cerrar 80/443; si no, allowlist de IPs de Cloudflare.
4. Cerrar hacia WAN cualquier puerto extra: 8085, Web Deploy, paneles.
5. Probar el sitio por el hostname y, desde afuera, contra la IP pública.

**Hecho cuando:** el sitio responde por Cloudflare y la IP de origen no sirve el mismo contenido.

Rangos oficiales de Cloudflare, para la allowlist:

- IPv4: `https://www.cloudflare.com/ips-v4`
- IPv6: `https://www.cloudflare.com/ips-v6`

### W4 · CrowdSec

**Objetivo:** detectar y banear lo que todavía llegue al host.

1. Instalar Security Engine y Windows Firewall Bouncer desde MSI oficial.
2. Instalar la colección `crowdsecurity/iis` y apuntar `acquis.yaml` a los logs, con `use_time_machine: true`.
3. Whitelist: localhost, LAN Deco, LAN Huawei, Tailscale, rangos Cloudflare.
4. Reiniciar servicios y mirar `cscli metrics`: Event Log e IIS tienen que sumar líneas.
5. Dejar IPBan como alternativa solo si se rechaza el registro de CrowdSec en su API central.

**Hecho cuando:** hay bouncer válido, métricas de adquisición y whitelist cargada.

Rutas esperadas:

- Motor: `C:\Program Files\CrowdSec\`
- Config: `C:\ProgramData\CrowdSec\config\`
- Acquisition: `C:\ProgramData\CrowdSec\config\acquis.yaml`
- Bouncer: `C:\ProgramData\CrowdSec\bouncers\cs-windows-firewall-bouncer\`

El bouncer crea reglas `crowdsec-blocklist`. No se editan a mano.

### W5 · Verificación

**Objetivo:** probar el sistema como atacante y como usuario legítimo.

1. Desde fuera de casa: sitios OK, RDP público cerrado, origen 80/443 cerrado o filtrado.
2. Desde Tailscale: RDP OK.
3. Desde LAN: sitios y admin OK.
4. Forzar un 4625 de prueba en LAN y confirmar que la IP de casa no se banea.
5. Revisar que CrowdSec no haya metido IPs de Cloudflare en el blocklist.

**Hecho cuando:** checklist en verde y ningún lockout.

### W6 · Operación

**Objetivo:** que un falso positivo o un ban se resuelvan sin improvisar.

1. Unban: `cscli decisions delete`, y confirmar que el bouncer sacó la IP.
2. Si hay lockout: entrar por LAN o Tailscale. No reabrir 3389 a internet.
3. Una vez por semana: `cscli decisions list`, `cscli metrics`, espacio de logs IIS, updates de Windows.
4. Si un sitio da 502: primero IIS/sitio, después Tunnel o allowlist, después CrowdSec.

**Hecho cuando:** hay runbook de unban y una revisión semanal corta.

## 7. Estructura del repo

El repo es el sistema de operación: inventario, config versionada y runbooks. El dashboard queda para fase 2.

```
saferd.javierboras.ar\
  README.md
  docs\
    PLAN.md              ← este documento
    HANDOFF.md           ← estado para retomar en otra sesión
    inventory.md         ← se completa en W0
    adr\                 ← decisiones
  port-watch\            ← fase actual
  detector-iot\          ← dashboard y alertas
  runbooks\              ← un archivo por workflow, al ejecutar
  scripts\
    inventory\           ← PowerShell de solo lectura
  config\
    crowdsec\
    cloudflare\
```

## 8. Fase 2, solo si hace falta

Si CrowdSec no alcanza para lo que se quiere ver, se cherry-pickea el research:

- Feed en vivo de 4625 y de URLs IIS
- Ban / unban manual
- GeoIP cacheado
- Archivo de rescate tipo `unban.txt`

El enforcement sigue en CrowdSec o en Cloudflare. El dashboard lee y opera. No reescribe el parser W3C ni el COM del firewall el primer mes.

Patrones que sí valen para esa fase, si se construye:

- Ventanas múltiples anti low-and-slow
- Persistencia local y rescate de unban
- Puntaje por escenario web, no un 404 suelto
- Nunca mandar feeds preventivos de RDP a la API de Cloudflare

## 9. Criterio de cierre de v1

v1 está cerrado cuando se cumplen todas estas condiciones:

1. RDP no es alcanzable desde internet.
2. RDP sí es alcanzable por LAN y por Tailscale.
3. Los sitios públicos responden por Cloudflare.
4. La IP de origen no sirve esos sitios en 80/443, o solo acepta IPs de Cloudflare.
5. Puertos de administración (8085, Web Deploy, paneles) no están publicados a WAN.
6. CrowdSec lee Event Log e IIS, y el bouncer aplica bans.
7. La whitelist cubre LAN, Tailscale y Cloudflare.
8. Hay backup de firewall/forwards y un procedimiento de unban.

## 10. Fase actual: Port Watch

Por ahora no se toca router, Cloudflare ni VPN. El entregable es:

- Proyecto `port-watch`: watcher de listeners y conexiones.
- Instalador Windows `PortWatch.Setup.exe`.
- Integración con `detector-iot` para dashboard y alertas.
- Ban automático en Windows Firewall según [ADR-001](adr/ADR-001-respuesta-ante-ataque.md).
- Decisiones de fase, integración y borde en [`adr/`](adr/).

Forwards vigentes en el Deco: `80`, `443` y RDP externo `PUERTO_WAN_RDP` → `IP_SERVIDOR:3389`.

## 11. Siguiente paso

Instalar Port Watch en el server con `port-watch\scripts\install-service.ps1`. El cierre de RDP, Cloudflare y CrowdSec sigue documentado arriba para cuando se retome esa fase.

Para retomar el trabajo en otra sesión: abrir este repo y leer [`HANDOFF.md`](HANDOFF.md).
