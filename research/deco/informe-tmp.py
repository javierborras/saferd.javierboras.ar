from pathlib import Path
import runpy,json,re,datetime,collections
d=runpy.run_path('.pydeco/src/pydeco/opcodes.py')
codes=runpy.run_path('medir-tmp.py')['codes']
names={f'{x.code:04X}':n for n,x in d['READ'].items()}
names.update(dict(zip('4036 403B 403D 4224 4230 4240 4372 43C0 43C2'.split(),'qos_mode security_info security_history iptv ipv6_firewall cwmp vpn_server eco_mode wifi_schedule'.split())))
labels="""Información general del sistema
Estado de WAN y LAN
Estado de IPv6
Redes inalámbricas por banda
Nodos de la malla
Resultados de velocidad disponibles
Clientes de la red
Velocidades por cliente
Lista de bloqueos
Iluminación y horario nocturno
Notificaciones del equipo
Modo QoS
Estado de seguridad
Historial de seguridad
Habitaciones
Escenas de automatización
Tareas programadas
Modo de funcionamiento
Reglas de reenvío NAT
Reservas de direcciones DHCP
DNS dinámico
Roaming rápido 802.11r
VLAN de IPTV
Dirección de la LAN
Servidor DHCP
Estado de WPS
Ancho de banda para QoS
Beamforming
SIP ALG
Informe mensual
Clonación de MAC
Servidores DNS
Permisos de administración
Velocidades por nodo
Configuración de IPTV
Firewall IPv6
Concesiones DHCP
Gestión remota CWMP
Puerto WAN fijo
UPnP
Último resultado de calidad de red
HomeShield
Perfiles de control parental
Tiempo en familia
Zona horaria
Actualización automática
Aplicaciones bloqueadas
Estado del servicio en la nube
Clientes para clonar MAC
Rutas estáticas
Rutas del sistema
Reinicio programado
Bandas inalámbricas
Tipos de LED por equipo
Firmware disponible
Aislamiento de clientes
Recursos de los nodos
Enlaces inalámbricos
Time Machine
Protección familiar
Configuración VPN
Cliente VPN
Servidor VPN
QoS por categorías de tráfico
Dispositivos USB
Recursos USB compartidos
Política de privacidad
Wi-Fi MLO
Dispositivos TSS
Cámaras
Modo de ahorro de energía
Horario de Wi-Fi
Períodos de bloqueo
DNS sobre HTTPS
Conexión de respaldo
Modo de control de acceso
Lista de permitidos
Solicitudes de acceso""".splitlines()
assert len(codes)==len(labels)
write={f"{x['opcode']:04X}":(n,', '.join(x['params']), 'pydeco' if x['confirmed'] else 'pydeco · sin confirmar') for n,x in d['WRITE'].items()}
for code,name,params,src in [('4013','client_set','client_list','HA'),('4016','reboot','Ver fuente','HA'),('4017','block','client_list','HA'),('4019','unblock','client_list','HA'),('421E','sip_alg_set','enable','deco-mcp'),('43B1','mlo_set','mlo.enable','deco-mcp'),('4266','optimize','Sin params','Zoogara'),('427F','auto_update_set','Ver fuente','deco-vlan')]:
 write[code]=(name,params,src)
assert not set(codes)&write.keys()
def status(row):
 req,err,res,size=row
 if err:return 'Error TMP '+str(err)
 if not size:return 'Sin cuerpo'
 if not isinstance(res,dict):return 'Revisar formato'
 if res.get('error_code') not in [0,'0']:return 'Error API '+str(res.get('error_code')) if 'error_code' in res else 'Sin código'
 return 'OK vacío' if res.get('result',res.get('data')) in (None,{},[],'') else 'OK'
def block(v):return '```json\n'+json.dumps(v,ensure_ascii=False,indent=2)+'\n```'
def build(rows):
 a=[]
 add=a.append
 stamp=datetime.datetime.fromtimestamp(rows['4001'][0]['config_version']/1000).astimezone().isoformat(timespec='seconds')
 counts=collections.Counter(map(status,rows.values()))
 print(stamp,counts,len(write))
 add(f"""<a id="tmp"></a>
## TMP en el Deco X50

[Lecturas TMP](#tmp-lista) · [NAT por TMP](#tmp-40B0) · [Acciones sin ejecutar](#tmp-acciones) · [Fuentes](#tmp-fuentes) · [119 consultas HTTP anteriores](#prueba119)

Medición local iniciada el `{stamp}`. De {len(rows)} consultas distintas, **{counts['OK']+counts['OK vacío']} devolvieron éxito**. Los resultados se clasifican por código de protocolo y por el campo `error_code` del JSON.

| Resultado | Cantidad |
|---|---:|""")
 for k,v in counts.items():add(f'| {k} | {v} |')
 add("""
**Resultados principales de esta medición**

- [NAT](#tmp-40B0) devolvió tres reglas y anunció un máximo de 64. La consulta HTTP anterior había devuelto 404. No se probó la edición.
- [UPnP](#tmp-424A) estaba habilitado. La [lista de firewall IPv6](#tmp-4230) estaba vacía y admitía hasta 32 entradas. Esa lista es independiente de los reenvíos IPv4.
- [Recursos](#tmp-4317) devolvió una sola entrada. No extrapolar sus métricas a los tres nodos.
- [Estado de nube](#tmp-428F) devolvió solo el código de éxito. [Time Machine](#tmp-432B), [dispositivos USB](#tmp-4381), [recursos USB](#tmp-4383) y [MLO](#tmp-43B0) devolvieron el código TMP 12. [Dispositivos TSS](#tmp-43BB) y [períodos de bloqueo](#tmp-43C4) devolvieron error de aplicación 1. No se atribuye una causa sin evidencia adicional.

**Método.** Conexión local a `<ROUTER>:30001` mediante TLS, TSCP y TMP. El cliente de deco-mcp autentica el TP-Link ID y abre la sesión con `0x0001` sin cuerpo. Esa operación de sesión no cuenta como lectura. El cliente no verifica el certificado TLS del router. Ejecutar solo en una LAN confiable.

Cada ficha conserva el cuerpo JSON lógico enviado, incluido el valor real de `config_version` (hora del cliente en milisegundos Unix). El código TMP viaja en la cabecera binaria. Se muestra la respuesta JSON después de descifrar y ensamblar los fragmentos. Se omiten cabeceras, datos de autenticación y secretos. `<oculto>` sustituye identificadores, direcciones, cadenas no clasificadas y otros valores sensibles. Los nombres de clave no convencionales se sustituyen por `campo_oculto_N`. El tamaño indicado es previo a la anonimización.

**Interpretación.** Un error TMP ocurre en la capa de protocolo. Un error API proviene del JSON. Una respuesta vacía con éxito indica que el resultado principal es nulo, está vacío o falta. Un rechazo con este cuerpo no demuestra que la función sea incompatible. Puede requerir filtros, otra versión o un servicio habilitado.

**Alcance.** Se usó una lista explícita de consultas publicadas. No se probaron números desconocidos, acciones ni modificaciones. Los registros comunitarios no constituyen un inventario completo del firmware. Las pruebas HTTP que siguen al capítulo TMP son independientes.

<a id="tmp-lista"></a>
### Resultados por código

| Código | Consulta | Nombre en la referencia | Resultado |
|---|---|---|---|""")
 for c,label in zip(codes,labels):
  add(f'| [0x{c}](#tmp-{c}) | {label} | `{names[c]}` | {status(rows[c])} |')
 add("""
### Consultas excluidas y notificaciones

Cuatro códigos del inventario de lecturas pueden iniciar trabajo activo. No se enviaron. Tampoco se solicitó la notificación espontánea.

| Código | Función |
|---|---|
| `0x4040` | Escaneo IoT |
| `0x4380` | Escaneo USB |
| `0x43D3` | Prueba de conectividad DNS cifrado |
| `0x43E2` | Descubrimiento VPN |
| `0x4015` | Evento de cliente enviado por el Deco |

La consulta `0x4265` pide un resultado existente. No se enviaron comandos para iniciar el análisis ni optimizar la red.
""")
 for c,label in zip(codes,labels):
  req,err,res,size=rows[c]
  add(f'<a id="tmp-{c}"></a>\n### 0x{c} · {label}\n\n**{status(rows[c])}** · [Volver al índice TMP](#tmp-lista)\n')
  if c=='40B0':add('Esta es la consulta de reenvíos que debe usarse en lugar de la ruta HTTP que devolvió 404. El nombre de servicio puede estar codificado en Base64. La edición con `0x40B2` figura como no confirmada en pydeco.\n')
  add('Solicitud\n\n'+block(req)+f'\n\nRespuesta · código TMP {err} · {size} bytes de cuerpo\n')
  add((block(res) if size else 'El cliente no recibió un cuerpo JSON para esta operación.')+'\n')
 add("""<a id="tmp-acciones"></a>
### Acciones documentadas sin ejecutar

Los campos de esta tabla describen parámetros de referencia. No hay capturas de escritura. Los nombres con `set` indican cambios de configuración. Los de alta, edición y eliminación llevan `add`, `modify` y `remove` o `delete`. La confirmación en otro equipo no garantiza soporte local. En NAT, deco-mcp implementa alta y baja, mientras que pydeco registra la edición como inferida.

| Código | Acción | Campos de referencia | Fuente |
|---|---|---|---|""")
 for c,(name,params,src) in sorted(write.items()):add(f'| `0x{c}` | `{name}` | {params or "Sin esquema"} | {src} |')
 add("""
<a id="tmp-fuentes"></a>
### Fuentes de TMP

- [pydeco, registro de códigos](https://github.com/mthsg/pydeco/blob/1e187b68befbc0dfc8f30b19fa5e229cc91388f9/src/pydeco/opcodes.py)
- [deco-mcp, transporte y autenticación](https://github.com/oscnord/deco-mcp/blob/f9f01fe0964598bded71ef6ccc5751cd6536bbc1/src/deco_mcp/app.py) y [operaciones de la aplicación](https://github.com/oscnord/deco-mcp/tree/f9f01fe0964598bded71ef6ccc5751cd6536bbc1/src/deco_mcp/tools)
- [HA, integración local](https://github.com/GuillermoRivero/ha-deco-local/tree/bf97133c021a8cc90605abaa40f2205a12575a1e/custom_components/deco_local)
- [Zoogara, calidad de red](https://github.com/Zoogara/deco-network-optimize/blob/af0323970837330144b4a0ecb3e45987987ec221/deco_tmp.py)
- [deco-vlan, actualización automática en otro modelo](https://github.com/Mewski/deco-vlan/blob/main/docs/architecture.md)

---

## API HTTP local de LuCI
""")
 return '\n'.join(a)
if __name__=='__main__':
 p=Path('API-Deco-X50.md')
 old=p.read_text(encoding='utf8')
 rows=json.loads(Path('tmp-medicion.json').read_text())
 assert list(rows)==codes
 tmp=build(rows)
 text=old.split('\n')[0]+'\n\n'+tmp+'\n'+old[old.index('Referencia de integración para la LAN'):]
 assert text.count('<a id="tmp-')==81 and text.count('<a id="lectura')==119
 for b in re.findall(r'```json\n(.*?)\n```',text,re.S):json.loads(b)
 assert not set(re.findall(r'\]\(#(.*?)\)',text))-set(re.findall(r'id="(.*?)"',text))
 p.write_text(text,encoding='utf8')
