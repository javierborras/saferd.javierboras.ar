import os
from pathlib import Path
import sys,asyncio,getpass,json,re,time,datetime
root=Path(__file__).resolve().parent
sys.path.insert(0,str(root/'.oscnord/src'))
from deco_mcp.app import DecoAppClient
codes="""4001 4004 4006 4009 400F 4010 4012 4014 4018 401A 4028 4036 403B 403D 4050 4070 4080 40A0 40B0 40C0 40D0 4208 420D 4211 4213 4215 4219 421B 421D 4222 4224 4226 4228 4229 422F 4230 423D 4240 4242 424A 4265 4267 4270 4278 427C 427E 428B 428F 4293 4294 4298 42E0 42F0 42F7 4301 4302 4317 4318 432B 4330 4360 4370 4372 4378 4381 4383 4385 43B0 43BB 43BE 43C0 43C2 43C4 43D0 43E0 4401 4403 4406""".split()
def clean(v,k=''):
 if isinstance(v,dict):
  return {(key if re.fullmatch(r'[A-Za-z_][a-zA-Z0-9_]{0,48}',key) else 'campo_oculto_'+str(i)):clean(x,key) for i,(key,x) in enumerate(v.items())}
 if isinstance(v,list):return [clean(x,k) for x in v]
 if v is None or isinstance(v,bool) or v=='':return v
 if re.search('pass|psk|token|secret|private|pin$|key$|serial|username|account|phone|_id$|^id$|email|addr$|^ip$|_ip$|mac$|ssid|cert|uuid|salt',k,re.I):return '<oculto>'
 if isinstance(v,str):
  if k in ('protocol','device_model','role','status','wire_type','connection_type','workmode','sysmode','interface','mode','service_type','error_code','external_port','internal_port','band','encryption_mode') and re.fullmatch('[a-zA-Z0-9_ /-]{1,32}',v):return v
  if v in ('true','false','off','on','enabled','disabled','0','1','connected','disconnected','online','offline'):return v
  return '<oculto>'
 return v if abs(v)<1000000000 else '<oculto>'
def report(s):
 print(s,flush=True)
 (root/'tmp-estado.txt').write_text(s,encoding='utf8')
async def main():
 report('Esperando credenciales')
 email=input('Correo del propietario TP-Link ID: ').strip().lower()
 pwd=getpass.getpass('Clave actual (oculta): ')
 if not email or not pwd:return report('Cancelado')
 c=DecoAppClient(os.environ['Router'],email,pwd)
 rows={}
 try:
  report('Conectando')
  await asyncio.wait_for(c._connect(),25)
  for code in codes:
   req={'config_version':int(time.time()*1000)}
   if code=='4265':req['params']={'scan_type':['network_quality']}
   err,raw=await asyncio.wait_for(c._request(int(code,16),json.dumps(req).encode()),20)
   try:res=clean(json.loads(raw)) if raw else None
   except ValueError:res='Sin JSON interpretable'
   rows[code]=[req,err,res,len(raw)]
   (root/'tmp-medicion.json').write_text(json.dumps(rows),encoding='utf8')
   report(f'{len(rows)}/{len(codes)} - 0x{code}')
   await asyncio.sleep(.45)
  report('Finalizado '+str(len(rows)))
 except Exception as e:report('Error '+type(e).__name__+' tras '+str(len(rows)))
 finally:await c.close()
if __name__=='__main__':asyncio.run(main())
