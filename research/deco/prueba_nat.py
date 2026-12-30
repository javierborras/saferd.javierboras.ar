import os
from acceso_nat import *
ip=os.environ['RdpLanIp']
idkey='port_forwarding_id'
def check(ok,msg):
 if not ok:raise ValueError(msg)
def reserve():
 s=socket.socket()
 s.setsockopt(socket.SOL_SOCKET,socket.SO_EXCLUSIVEADDRUSE,1)
 s.bind(('0.0.0.0',0))
 return s
async def run(c):
 log=[]; base={}; touched=False; changed=False; created=False; restored=False
 f=root/('nat-crud-'+datetime.datetime.now().strftime('%Y%m%d-%H%M%S')+'.json')
 def save():f.write_text(json.dumps(log,indent=2),encoding='utf8')
 def clean(v):
  if isinstance(v,list):return [clean(x) for x in v]
  if isinstance(v,dict):return {k:('<oculto>' if k in ('internal_ip','external_ip','external_subnet','password','token','stok') else clean(x)) for k,x in v.items()}
  return v
 async def call(op,label,params=None):
  req={'config_version':int(time.time()*1000)}
  if params is not None:req['params']=params
  rec=dict(step=label,code=f'0x{op:04X}',request=clean(req))
  log.append(rec)
  try:
   if not c._connected():await asyncio.wait_for(c._connect(),20)
   err,raw=await asyncio.wait_for(c._request(op,json.dumps(req).encode()),10)
   rec['tmp']=err
   res=json.loads(raw) if raw else None
   rec['response']=clean(res)
   rec['bytes']=len(raw)
   return err,res
  except Exception as e:
   rec['exception']=type(e).__name__
   c._drop()
   raise
  finally:save()
 async def listing(label):
  err,res=await call(0x40B0,label)
  check(not err and res['error_code']==0,'Listado rechazado')
  items=res['result']['port_forwarding_list']
  table={str(x[idkey]):x for x in items}
  check(len(table)==len(items) and all(k not in ('','None') for k in table),'IDs ambiguos')
  if base:
   log[-1]['originals']=all(table.get(k)==v for k,v in base.items())
   save()
  return table
 def added(table):
  candidates=[v for k,v in table.items() if k not in base and v.get('service_name')==tag and v.get('internal_ip')==ip and str(v.get('internal_port'))==p and str(v.get('external_port')) in (p,q) and v.get('protocol')=='tcp']
  check(len(candidates)==1,'Regla temporal no identificada')
  return candidates[0]
 def exact(table,expected):
  check(len(table)==4 and all(table.get(k)==v for k,v in base.items()),'Diferencias en tabla')
  v=added(table)
  check(all(v.get(k)==x for k,x in expected.items()),'No coincide la regla')
  return v
 a=b=None
 try:
  say('Verificando tabla inicial')
  base=await listing('Tabla inicial')
  check(len(base)==3 and {(str(x['external_port']),str(x['internal_port']),x['internal_ip'],x['protocol']) for x in base.values()}=={('80','80',ip,'all'),('443','443',ip,'all'),(os.environ['ExpectedRdpPort'],'3389',ip,'all')},'La tabla inicial no coincide')
  with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as route:
   route.connect((os.environ['Router'],30001))
   check(route.getsockname()[0]==ip,'IP local distinta')
  a=reserve();b=reserve()
  p,q=[str(s.getsockname()[1]) for s in (a,b)]
  check(min(int(p),int(q))>=49152 and p!=q,'Puertos no aptos')
  tag=base64.b64encode(('Prueba'+secrets.token_hex(5)).encode()).decode()
  new=dict(service_name=tag,service_type='custom',protocol='tcp',internal_ip=ip,internal_port=p,external_port=p)
  touched=True
  try:
   await call(0x40B1,'Alta temporal',new)
   await asyncio.sleep(.7)
   x=exact(await listing('Control del alta'),new)
   created=True
   say('Alta verificada')
   edit=dict(new,external_port=q,port_forwarding_id=x[idkey])
   await call(0x40B2,'Cambio de puerto externo',edit)
   await asyncio.sleep(.7)
   exact(await listing('Control de la edición'),edit)
   changed=True
   say('Edicion verificada')
  finally:
   for attempt in range(3):
    try:
     now=await listing('Control previo a la baja')
     if now==base:break
     target=added(now)
     await call(0x40B3,'Baja temporal',{idkey:target[idkey]})
     await asyncio.sleep(.8)
     if await listing('Control de la baja')==base:break
    except Exception:await asyncio.sleep(1)
   await asyncio.sleep(1)
   restored=await listing('Comprobación final')==base
 except Exception as e:
  print(type(e).__name__)
 finally:
  for s in (a,b):
   if s:s.close()
  await c.close()
  say(f'Alta={created} Edicion={changed} Tabla_original={restored} Intento_alta={touched}')
