from pathlib import Path
import json,re
from tplink_deco_api.services._read_endpoints import READ_ENDPOINTS
root=Path('.source/docs')
base='https://github.com/roquerodrigo/tplink-deco-api/blob/54bcb588970e77bf2d8da6f0f142eb7158e09657/docs/'
out=[]
a=out.append
a("""# API local del TP-Link Deco X50

Referencia de integración para la LAN de la prueba · Python `tplink-deco-api 2.2.0` · [Paquete](https://pypi.org/project/tplink-deco-api/2.2.0/) · [Código y documentación de referencia]("""+base+"""README.md)

**Qué funcionó en este equipo.** El router en `<ROUTER>` respondió a `auth` y `keys`, aceptó el inicio de sesión y devolvió 11 clientes, todos en línea en ese momento. No se conservaron sus respuestas completas. No se probaron cambios de configuración. El modelo exacto y la versión de firmware no se verificaron mediante la API.

**Cómo leer esta referencia.** Las fichas muestran los cuerpos lógicos antes del cifrado y después del descifrado. Todos los valores son ficticios y los resultados son parciales. «Probada» confirma la operación, no cada campo del ejemplo. El índice y los anexos recogen también funciones de otros modelos. Una operación sin esquema publicado queda sin confirmar. No se puede deducir el cuerpo de escritura a partir de la lectura.

- [Transporte y sesión](#transporte)
- [Fichas con solicitudes y respuestas](#fichas)
- [Índice de controladores y operaciones](#catalogo)
- [Anexos por función](#anexos)
- [Licencia de la documentación incorporada](#licencia)

<a id="transporte"></a>
## Transporte y sesión

Todas las rutas de las fichas usan POST. Para obtener la URL, unir el prefijo y la ruta, sin agregar otra barra. Antes de iniciar sesión se deja vacío el valor de `stok`.

```http
POST /cgi-bin/luci/;stok=/login?form=auth HTTP/1.1
Host: <ROUTER>
Content-Type: application/json

{"operation":"read"}
```

El SDK consulta primero `auth` y luego `keys`. Usa la primera clave RSA y la secuencia para el sobre, y la segunda clave RSA para la contraseña. Genera una clave y un IV de AES por sesión. El inicio de sesión ya va cifrado. A partir de ahí usa el token de `result.stok`. El cuerpo real del SDK tiene este formato, incluso con la cabecera indicada.

```http
POST /cgi-bin/luci/;stok=<TOKEN>/admin/client?form=client_list HTTP/1.1
Host: <ROUTER>
Content-Type: application/json

sign=<HEX_RSA>&data=<BASE64_AES_CODIFICADO_PARA_URL>
```

Respuesta HTTP cifrada de ejemplo

```json
{"data":"<BASE64_AES>"}
```

El anexo de protocolo describe variantes. Para reproducir la versión 2.2.0 prevalecen el transporte y la serialización del SDK instalado. El prefijo completo es `https://<ROUTER>/cgi-bin/luci/;stok=<TOKEN>`. Los formularios marcados como `plain` usan un transporte distinto del sobre cifrado. Las transferencias de archivos tienen su propio formato.

**Errores.** Verificar el estado HTTP y luego `error_code` en el JSON descifrado. Si es distinto de cero, no interpretar el resultado como una lista vacía. Un 404 puede indicar que ese firmware no ofrece la ruta. Ante un error de autenticación, revisar la sesión antes de reintentar. Nunca repetir automáticamente una escritura tras un timeout. Consultar primero el estado.

**Privacidad.** Los nombres y SSID pueden venir en Base64. La consulta WLAN puede devolver contraseñas. Evitar registrar cuerpos, tokens, direcciones MAC y URLs con sesión. El método Python `logout()` invalida el token en memoria. La prueba no confirmó un cierre remoto en el servidor.

<a id="fichas"></a>
## Fichas de integración

En escrituras sin modelo de respuesta se muestra únicamente el indicador de éxito esperado. No implica que el firmware devuelva un objeto vacío o que haya aplicado los cambios. Verificar con la lectura correspondiente.
""")
num=0
def ficha(path,op,desc,res=None,p=None,verified=False):
 global num
 num+=1
 url,form=path.split()
 if url!='login':url='admin/'+url
 req=dict(operation=op)
 if p is not None:req['params']=p
 ans=dict(error_code=0)
 if res is not None:ans['result']=res
 label='Probada en la LAN' if verified else 'Referencia sin prueba local'
 a(f'### {num:02} · {desc}\n\n`POST /{url}?form={form}` · `{op}` · {label}\n')
 for title,obj in [('Solicitud',req),('Respuesta parcial' if res is not None else 'Éxito esperado, sin esquema de result confirmado',ans)]:
  a(title+'\n\n```json\n'+json.dumps(obj,indent=2,ensure_ascii=False)+'\n```\n')
m='02-00-00-00-00-01'
ip='192.0.2.15'
node=dict(device_mac='default')
client=dict(mac=m,name='UEM=',client_type='pc')
r=dict(mac=m,ip=ip)
ficha('login auth','read','Obtener la clave de firma y la secuencia',dict(key=['<n_hex>','<e_hex>'],seq=1234),verified=True)
ficha('login keys','read','Obtener la clave para cifrar la contraseña',dict(password=['<n_hex>','<e_hex>']),verified=True)
ficha('login login','login','Abrir una sesión',dict(stok='<TOKEN>'),dict(password='<RSA_HEX>'),True)
ficha('client client_list','read','Listar clientes de la malla',dict(client_list=[dict(**client,ip=ip,online=True,wire_type='wireless',connection_type='band5',interface='main',access_host='<id_nodo>',up_speed=12,down_speed=50)]),node,True)
a('Con `default` se solicitan todos los nodos. Para filtrar, usar la MAC del Deco en `device_mac`. El nombre `UEM=` representa «PC». Contar los registros con `online=true` para distinguir conexiones activas de equipos conocidos. El SDK calcula los totales localmente.\n')
ficha('device device_list','read','Identificar nodos y versiones',dict(device_list=[dict(mac=m,device_model='X50',device_ip='192.0.2.1',role='master',software_ver='<firmware>')]))
ficha('device mode','read','Consultar el modo de funcionamiento',dict(workmode='router',sysmode='Router',region=dict(device='<region>')))
ficha('network performance','read','Consultar uso de CPU y memoria',dict(cpu_usage=0.18,mem_usage=0.52))
a('Comprobar la escala con el panel del firmware antes de convertir estos valores a porcentajes.\n')
ficha('network internet','read','Consultar conectividad IPv4 e IPv6',dict(link_status='up',ipv4=dict(inet_status='connected'),ipv6=dict(inet_status='disconnected')))
lan=dict(ip='192.0.2.1',mask='255.255.255.0')
ficha('network wan_ipv4','read','Consultar direccionamiento WAN y LAN',dict(wan=dict(dial_type='dynamic_ip',ip_info=dict(ip='198.51.100.2')),lan=dict(ip_info=lan)),node)
ficha('network lan_ip','read','Consultar dirección local y DNS',dict(lan_ip=lan,mac_addr=m,dns_server_ip=['192.0.2.53']),node)
ficha('network dsl_status','read','Consultar sincronización en equipos DSL compatibles',dict(status='up',downstream_rate=12000,upstream_rate=800),node)
ficha('client addr_reservation','getlist','Listar reservas DHCP',dict(reservation_list=[r],reservation_list_max_count=64))
ficha('client black_list','list','Consultar clientes bloqueados',dict(client_list=[client]))
ficha('wireless wlan','read','Consultar redes principales y de invitados',dict(band5_1=dict(host=dict(ssid='UmVk',channel=36,enable=True),guest=dict(enable=False))))
for form,title,res in [('ieee80211r','roaming rápido',dict(enable=True)),('bandwidth_enhance','canales de 160 MHz',dict(enable_ht160=True)),('operation_mode','modo inalámbrico',dict(mode='<modo>')),('bridge','puente inalámbrico',dict(status='<estado>',location='<ubicacion>',support_plc=False)),('power','parámetros de radio',dict(support_dfs=True))]:
 ficha('wireless '+form,'read','Consultar '+title,res,node if form=='power' else None)
ficha('device led','read','Consultar iluminación del nodo',dict(leds=dict(settings=dict(enable=True))))
ficha('device timesetting','read','Consultar hora y zona horaria',dict(time='12:00:00',date='2026-01-01',timezone='<zona>'),node)
ficha('log_export types','read','Enumerar tipos de registro',[dict(name='<tipo>',value=1)])
ficha('log_export feedback_log','build','Preparar registros por severidad',p=dict(level=3))
ficha('log_export feedback_log','read','Leer una página de registros',dict(totalNum=1,logList=[dict(time='12:00:00',content='<evento>')]),dict(index=1,limit=100))
a('## Cambios de configuración y acciones\n\nLos siguientes ejemplos no se ejecutaron. Cambiar la LAN, reiniciar nodos o apagar la red activa puede interrumpir el acceso. Las direcciones son de documentación.\n')
for form,op,title,data in [('client_list','write','Renombrar un cliente',[dict(**client,user_set_name_type=True)]),('client_list','remove','Olvidar un cliente conocido',[dict(mac=m)]),('black_list','block','Bloquear Internet para un cliente',[client]),('black_list','unblock','Retirar un bloqueo',[m])]:
 ficha('client '+form,op,title,p=dict(client_list=data))
for op,title,data in [('add','Agregar',dict(reservation_list=[r])),('modify','Modificar',dict(**r,original_mac=m,original_ip='192.0.2.14')),('remove','Eliminar',dict(reservation_list=[m]))]:
 ficha('client addr_reservation',op,title+' una reserva DHCP',p=data)
ficha('wireless wlan','write','Activar invitados en la primera banda de 5 GHz',p=dict(band5_1=dict(guest=dict(enable=True))))
a('Para la red principal el SDK usa `host` y cambia el campo según la banda. Las parejas son `band2_4/enable_2g`, `band5_1/enable_5g`, `band5_2/enable_5g2`, `band6/enable_6g` y `band6_2/enable_6g2`. Solo usar bandas presentes.\n')
ficha('network lan_ip','write','Cambiar la puerta de enlace local',p=dict(**node,lan_ip=lan))
ficha('device system','reboot','Reiniciar los nodos seleccionados',p=dict(mac_list=[dict(mac=m)]))
a("""<a id="catalogo"></a>
## Índice de controladores y operaciones

Cada fila relaciona una ruta con sus formularios y operaciones. Cuando la ruta aparece encima de la tabla se aplica a toda la sección, salvo que la fila indique otra. `both` indica web y aplicación. `enc` indica cifrado. Una raya significa que no se documentó el verbo. El índice comunitario y el SDK tienen coberturas distintas. Por ejemplo, el SDK incluye además `admin/network?form=dsl_status`.

Para buscar una función, abrir su sección y seguir el enlace al detalle. En los anexos, las palabras *request*, *params*, *returns* y *result* identifican los cuerpos y campos disponibles. Cuando solo figura un verbo, se conoce el nombre de la operación pero no necesariamente sus parámetros obligatorios.
""")
names='Acceso y sesión|WAN LAN IPv6 y VLAN|Rutas estáticas|Servidor DHCP|Redes Wi-Fi|Nodos y pruebas de velocidad|Sistema|Ahorro de energía y hora|Clientes y reservas|Control parental y QoS|Seguridad HomeShield|Actualización de firmware|Cuenta y nube|Hogar inteligente|Emparejamiento WPS|VPN|NAT y reenvío de puertos|DNS dinámico|Firewall IPv6|Televisión IPTV|Almacenamiento USB|Administración local y remota|Configuración inicial|Registros y diagnóstico|Servicios adicionales'.split('|')
def read(f):return (root/f).read_text(encoding='utf8').replace('</content>','').replace('<content>','').strip()
parts=re.split('(?m)^## ',read('endpoints/README.md'))[1:-1]
assert len(parts)==len(names)
files={}
for i,(title,t) in enumerate(zip(names,parts),1):
 h,body=t.split('\n',1)
 file=re.search(r'\(\./(.*?\.md)\)',h)[1]
 files['endpoints/'+file]=(i,title)
 a(f'### {i} · {title}\n\n[Ver detalles y campos](#ref{i})\n\n'+body.strip().replace('Served at','Ruta base').replace('web + app merged','web y app')+'\n')
a("""### Consultas adicionales del SDK

La siguiente tabla reproduce las variantes de lectura de `CapabilityService`. Es un inventario estático, no un informe de disponibilidad. El método genérico de detección utiliza este patrón, que puede diferir del método específico mostrado en las fichas.

```json
{"operation":"read","params":{"device_mac":"default"}}
```

Sustituir `read` por el verbo exacto de la fila. No hay un cuerpo de respuesta común más allá del sobre descrito al inicio. Para las rutas sin modelo, el resultado queda sujeto al firmware.

| Ruta relativa | Operación |
|---|---|""")
for path,form,op in READ_ENDPOINTS:a(f'| `/{path}?form={form}` | `{op}` |')
a('\n<a id="anexos"></a>\n## Anexos por función\n\nDocumentación técnica en inglés de Rodrigo Roque, incorporada bajo licencia MIT. Se adaptaron títulos y enlaces. Los ejemplos de otros firmwares no son capturas de esta red. Los anexos 26 y 27 describen el protocolo. La API remota de la nube queda fuera del alcance.\n')
files['protocol/transport-and-dispatch.md']=(26,'Transporte y formato de datos')
files['auth-protocol.md']=(27,'Autenticación y cifrado')
for i,title in files.values():a(f'- [{title}](#ref{i})')
for f,(i,title) in files.items():
 a(f'\n<a id="ref{i}"></a>\n## Anexo {i} · {title}\n\n[Índice](#catalogo) · [Fuente original]({base}{f})\n')
 import posixpath
 def link(m):
  target=posixpath.normpath(posixpath.join(posixpath.dirname(f),m[1].split('#')[0]))
  return '](#ref'+str(files[target][0])+')' if target in files else ']('+base+target+')'
 s=re.sub(r'\]\(([^): ]+\.md(?:#[^)]*)?)\)',link,read(f))
 s=re.sub(r'(?m)^(#+) ',r'#\1 ',s)
 a(s+'\n')
a('\n<a id="licencia"></a>\n## Licencia del material incorporado\n\n```text\n'+read('../LICENSE')+'\n```')
doc='\n'.join(out)
print(num,len(READ_ENDPOINTS),len(doc),doc.count('```'))
for b in re.findall(r'```json\n(.*?)\n```',doc.split('<a id="catalogo"')[0],re.S):json.loads(b)
print(set(re.findall(r'\]\(#(.*?)\)',doc))-set(re.findall(r'id="(.*?)"',doc)))
Path('API-Deco-X50.md').write_text(doc,encoding='utf8')
count=0
def check(m):
 global count
 try:json.loads(m[1])
 except ValueError:return m[0].replace('```json','```text',1)
 count+=1
 return m[0]
doc=re.sub(r'```json\n(.*?)\n```',check,doc,flags=re.S)
doc=doc.replace('### Plaintext endpoints','<a id="plain26"></a>\n### Plaintext endpoints',1).replace('](#plaintext-endpoints)','](#plain26)',1)
doc=doc.replace('\n### Plaintext endpoints\n','\n### Plaintext endpoints\n',1)
for target,head in [('patrol_cli','### `patrol_cli`'),('client_list--write','#### `client_list` · write'),('adminnetwork_optimize','### `/admin/network_optimize`')]:
 doc=doc.replace('\n'+head+'\n','\n<a id="section-'+target+'"></a>\n'+head+'\n').replace('](#'+target+')','](#section-'+target+')')
idx=doc.rfind('### Plaintext endpoints')
doc=doc[:idx]+'<a id="plain27"></a>\n'+doc[idx:]
doc=doc.replace('](#plaintext-endpoints)','](#plain27)')
assert not set(re.findall(r'\]\(#(.*?)\)',doc))-set(re.findall(r'id="(.*?)"',doc))
print(count,len(doc))
Path('API-Deco-X50.md').write_text(doc,encoding='utf8')
