from pathlib import Path
import json,re,collections
p=Path('API-Deco-X50.md')
old=p.read_text(encoding='utf8')
stamp,rows=json.load(open('lecturas.json'))
errors=json.load(open('errores.json'))
missing=json.load(open('http404.json'))
assert len(rows)==119 and len(missing)==54
summary=[]
detail=[]
for i,(path,form,op,http,status,payload,body) in enumerate(rows,1):
 n=str(i)
 if status=='Sin código' and body.get('success') is True:status='OK' if body.get('data') else 'OK vacío'
 if http==404:body=missing[n]
 elif http==500:body=errors[n]
 elif isinstance(body,dict) and body.get('msg')=='<oculto>':body['msg']=errors[n]
 route=f'/{path}?form={form}'
 summary.append((i,route,op,http,status))
 detail.append(f'<a id="lectura{i}"></a>\n### {i:03} · `{route}` · {op}\n\n**{status}** · [Volver al resumen](#estado119)\n\nSolicitud lógica\n\n```json\n{json.dumps(payload,indent=2)}\n```\n\nRespuesta HTTP {http}\n')
 if isinstance(body,str):detail.append('```text\n'+body+'\n```\n')
 else:detail.append('```json\n'+json.dumps(body,indent=2,ensure_ascii=False)+'\n```\n')
counts=collections.Counter(x[-1] for x in summary)
print(counts)
assert len(set((x[1],x[2])for x in summary))==119
a=[f"""<a id="prueba119"></a>
## Resultados reales de las 119 lecturas

Inicio de la medición local · `{stamp}` · Deco X50.

**35 consultas aceptadas de 119.** En 30 casos el objeto o la lista principal tenía contenido y en 5 estaba vacío. Un objeto con una colección interna vacía cuenta como objeto con contenido. Otras 29 consultas devolvieron HTTP 200 con el error de aplicación `no such callback`, 54 devolvieron HTTP 404 y una devolvió HTTP 500.

[Tabla de resultados](#estado119) · [Reenvíos NAT](#natreal) · [Primera respuesta](#lectura1) · [Referencia general y ejemplos ficticios](#general)

Entre las lecturas que funcionaron están [reservas DHCP](#lectura9), [clientes](#lectura11), [nodos](#lectura20), [CPU y RAM](#lectura65), [WAN IPv4](#lectura70) y [WLAN](#lectura118). El único HTTP 500 fue [mini_device_list](#lectura27). Los textos de diagnóstico de LuCI se reproducen literalmente como datos del equipo. No se aplicaron las sugerencias del mensaje de error.

Se enviaron por HTTPS las 119 combinaciones de ruta, formulario y operación incluidas en `READ_ENDPOINTS` del SDK 2.2.0. Todas usaron `params.device_mac = "default"`. Se volvió a consultar parte de los errores para recuperar el texto del cuerpo. No se enviaron operaciones de configuración. La autenticación crea una sesión y el equipo puede registrar las consultas.

Las fichas muestran el JSON lógico enviado y la respuesta obtenida, sin el sobre cifrado. Se reemplazaron con `<oculto>` los secretos, identificadores, direcciones y, por precaución, numerosos valores de texto. Las respuestas de error recuperadas en otra sesión corresponden a la misma operación y estado HTTP. La prueba cubre estos payloads concretos. Un rechazo puede depender del formato, el modo, la ruta o el firmware.

<a id="natreal"></a>
### Reenvíos NAT y puertos

El Deco devolvió **HTTP 404 en las seis consultas de NAT**, incluida [vs con getlist](#lectura52). Esto no indica que la tabla esté vacía. Tampoco permite afirmar que una escritura funcionaría. La [lectura de UPnP](#lectura68) es independiente del reenvío estático.

La [referencia comunitaria](https://github.com/roquerodrigo/tplink-deco-api/blob/54bcb588970e77bf2d8da6f0f142eb7158e09657/docs/endpoints/nat-port-forwarding.md) describe `add`, `modify`, `remove` y `batch_remove` en `/admin/nat?form=vs` para algunos equipos. No se probaron esos verbos. Para gestionar reglas en este equipo, la vía documentada por [TP-Link](https://www.tp-link.com/latam/support/faq/1797/) es **Deco → Más → Avanzado → Reenvío NAT → Reenvío de puertos**.

<a id="estado119"></a>
### Estado por consulta

En las respuestas con HTTP 200, se considera éxito `error_code: 0` o `success: true`. Los números enlazan a las solicitudes y respuestas. Las rutas se añaden al prefijo `https://<ROUTER>/cgi-bin/luci/;stok=<TOKEN>` y usan POST.

| Nº | Ruta | Operación | HTTP | Resultado |
|---:|---|---|---:|---|"""]
for i,route,op,http,status in summary:a.append(f'| [{i:03}](#lectura{i}) | `{route}` | `{op}` | {http} | {status} |')
a+=['']+detail
first=old.split('**Qué funcionó')[0].split('<a id="prueba119">')[0]
rest=old[old.index('**Cómo leer esta referencia.**'):]
rest=rest.replace('**Cómo leer esta referencia.**','**Cómo leer los ejemplos que siguen.** Las etiquetas de prueba de esta sección corresponden a la primera prueba de concepto. Para la medición posterior consultar la [tabla real](#estado119).')
rest=rest.replace('Es un inventario estático, no un informe de disponibilidad.','Los resultados medidos aparecen en la [tabla real](#estado119).')
doc=first+'\n'.join(a)+'\n<a id="general"></a>\n## Referencia general y ejemplos ilustrativos\n\n'+rest
def valid(m):
 try:json.loads(m[1])
 except ValueError:return m[0].replace('```json','```text',1)
 return m[0]
doc=re.sub(r'```json\n(.*?)\n```',valid,doc,flags=re.S)
for b in re.findall(r'```json\n(.*?)\n```',doc,re.S):json.loads(b)
assert doc.count('<a id="lectura')==119
assert not set(re.findall(r'\]\(#(.*?)\)',doc))-set(re.findall(r'id="(.*?)"',doc))
assert 'upnp' in summary[67][1]
p.write_text(doc,encoding='utf8')
