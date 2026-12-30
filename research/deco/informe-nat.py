from pathlib import Path
import json,re,datetime
p=Path('API-Deco-X50.md')
old=p.read_text(encoding='utf8')
f=sorted(Path('.').glob('nat-crud-*.json'))[-1]
rows=json.loads(f.read_text(encoding='utf8'))
def rules(r):return r['response']['result']['port_forwarding_list']
def table(r):return {str(x['port_forwarding_id']):x for x in rules(r)}
base=table(rows[0])
assert len(base)==3 and rows[-1]['step']=='Comprobación final' and rows[-1]['originals'] and table(rows[-1])==base
assert all(r.get('originals',True) for r in rows)
states=[r for r in rows if r['code']=='0x40B0']
created=next(r for r in states if r['step']=='Control del alta')
temp,=set(table(created))-set(base)
add=table(created)[temp]
edit=next((r for r in states if r['step']=='Control de la edición'),None)
req=next(r['request']['params'] for r in rows if r['code']=='0x40B2')
ok=edit and temp in table(edit) and table(edit)[temp]['external_port']==req['external_port']!=add['external_port']
assert any(r['code']=='0x40B3' for r in rows)
print('Edited',ok,add['external_port'],req['external_port'])
aliases={x:'original-'+str(i) for i,x in enumerate(base,1)}
aliases[temp]=add['port_forwarding_id']
def redact(x):
 if isinstance(x,list):return [redact(v) for v in x]
 if isinstance(x,dict):return {k:(aliases[str(v)] if k=='port_forwarding_id' else redact(v)) for k,v in x.items()}
 return x
def block(x):return '```json\n'+json.dumps(redact(x),ensure_ascii=False,indent=2)+'\n```'
stamp=datetime.datetime.fromtimestamp(rows[0]['request']['config_version']/1000).astimezone().isoformat(timespec='seconds')
ver='Verificada' if ok else 'No verificada'
section=[f"""<a id="nat-crud"></a>
## Prueba de escritura NAT mediante TMP

[Consultas TMP](#tmp) · [Catálogo de acciones](#tmp-acciones) · [Medición HTTP](#prueba119)

Inicio local `{stamp}`. La tabla final coincidió con la inicial, comparando por identificador todos los campos de las tres reglas antes de ocultar información. Cada lectura intermedia conservó las tres reglas originales. La prueba comprobó la tabla de configuración, sin probar conectividad desde Internet.

| Operación | Código | Verificación |
|---|---|---|
| Alta | `0x40B1` | Apareció una cuarta regla TCP con puerto externo {add['external_port']} e interno {add['internal_port']} |
| Edición | `0x40B2` | {ver}. Puerto externo solicitado {req['external_port']}, conservando el puerto interno y el ID |
| Baja | `0x40B3` | Desapareció la temporal y quedaron las tres originales |

Se reservaron dos puertos TCP altos en Windows sin iniciar servicios de escucha. La prueba usó un nombre único en Base64 y verificó que el identificador nuevo no perteneciera a la tabla inicial. Antes de eliminar, volvió a comprobar el nombre, la IP, el protocolo y los puertos.

Las capturas muestran los cuerpos JSON lógicos y el estado de la cabecera TMP. Se ocultaron direcciones y se sustituyeron los identificadores de las tres reglas originales por alias constantes. Se conservó el ID real de la regla temporal ya eliminada. Los alias no son valores válidos para reenviar. Cuando faltó el cuerpo, se indica expresamente.

### Secuencia observada

| Paso | Código | Estado TMP | error_code | Reglas | Originales |
|---|---|---:|---:|---:|---|"""]
for i,r in enumerate(rows,1):
 read=r['code']=='0x40B0'
 count=len(rules(r)) if read else '—'
 orig=('Intactas' if i>1 else 'Referencia') if read else '—'
 section.append(f"| [{r['step']}](#natpaso{i}) | {r['code']} | {r.get('tmp','—')} | {(r.get('response') or {}).get('error_code','—')} | {count} | {orig} |")
for i,r in enumerate(rows,1):
 section.append(f"\n<a id=\"natpaso{i}\"></a>\n### {i} · {r['step']} · {r['code']}\n\nSolicitud\n\n"+block(r['request'])+f"\n\nRespuesta · TMP {r.get('tmp','sin estado')} · {r.get('bytes','—')} bytes\n\n"+(block(r['response']) if r.get('bytes') else 'No se recibió cuerpo JSON.')+'\n')
doc=old.split('\n')[0]+'\n\n'+'\n'.join(section)+'\n---\n\n<a id="tmp"></a>'+old.split('<a id="tmp"></a>',1)[1]
doc=doc.replace('Acciones sin ejecutar','Catálogo de acciones').replace('Acciones documentadas sin ejecutar','Acciones documentadas').replace('No hay capturas de escritura.','Las capturas de escritura están en la [prueba NAT](#nat-crud).').replace('No se probó la edición.','La [prueba NAT posterior](#nat-crud) documenta la edición.').replace('La edición con `0x40B2` figura como no confirmada en pydeco.','Ver la [verificación local de edición](#nat-crud).')
for code in ['40B1','40B2','40B3']:
 doc=re.sub(r'(?m)^\| `0x'+code+r'` \|.*$',lambda m:m[0].replace('pydeco · sin confirmar','[Prueba local](#nat-crud)'),doc)
for b in re.findall(r'```json\n(.*?)\n```',doc,re.S):json.loads(b)
assert not set(re.findall(r'\]\(#(.*?)\)',doc))-set(re.findall(r'id="(.*?)"',doc))
p.write_text(doc,encoding='utf8')
