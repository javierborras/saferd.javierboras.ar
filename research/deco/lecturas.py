import os
import json,re,time,getpass,datetime,urllib.request,urllib.error
from pathlib import Path
from tplink_deco_api import DecoClient
from tplink_deco_api.services._read_endpoints import READ_ENDPOINTS
from tplink_deco_api.client import parse_result
decrypt=parse_result.__globals__['aes_decrypt']
assert len(set(READ_ENDPOINTS))==len(READ_ENDPOINTS)==119
assert all(op in ('get','read','list','getlist','view','load') for _,_,op in READ_ENDPOINTS)
safe=set('status mode workmode sysmode device_model hardware_ver software_ver role inet_status link_status dial_status connection_type wire_type interface protocol service_type error_code errorcode region channel_width band encryption_mode device_type power_mode connect_type type'.split())
def clean(x,key=''):
 if isinstance(x,dict):
  return {(k if re.fullmatch('[a-zA-Z_][a-zA-Z_0-9-]{0,48}',k) else 'campo_oculto_'+str(i)):clean(v,k) for i,(k,v) in enumerate(x.items())}
 if isinstance(x,list):return [clean(v,key) for v in x]
 if x is None or isinstance(x,bool) or x=='':return x
 if re.search('pass|secret|token|pin$|account|phone|key$|user_id|owner_id|serial|credential|^ip$|_ip$|^mac$|^wan_ip|^dns_server',key,re.I):return '<oculto>'
 if isinstance(x,str):
  if key in safe and re.fullmatch(r'[a-zA-Z0-9_ .()/-]{1,60}',x) and not re.search(r'\d+\.\d+\.\d+\.\d+',x) or x in ('on','off','true','false','0','1'):return x
  return '<oculto>'
 return x
orig=urllib.request.urlopen
def capture(req,**kw):
 global http
 if not req.full_url.startswith('https://' + os.environ['Router'] + '/'):raise ValueError()
 res=orig(req,**kw)
 http=res.status
 return res
urllib.request.urlopen=capture
def run(password):
 global http
 rows=[]
 stamp=datetime.datetime.now().astimezone().isoformat(timespec='seconds')
 with DecoClient(os.environ['Router'],'admin',password,timeout=6) as c:
  for i,(path,form,op) in enumerate(READ_ENDPOINTS,1):
   time.sleep(.42)
   http=None
   payload={'operation':op,'params':{'device_mac':'default'}}
   try:
    raw,k=c._post_encrypted(path,form,payload)
    body=json.loads(decrypt(k.aes_key,k.aes_iv,raw['data'])) if isinstance(raw.get('data'),str) and raw['data'] else raw
    code=body.get('error_code',body.get('errorcode'))
    status='Sin código' if code is None else 'Error API' if str(code)!='0' else 'OK' if body.get('result',body.get('data')) not in (None,{},[],'') else 'OK vacío'
    body=clean(body)
   except Exception as e:
    http=getattr(e,'status_code',None) or http
    status='HTTP '+str(http) if getattr(e,'status_code',None) else type(e).__name__
    body=None
    if isinstance(e.__cause__,urllib.error.HTTPError):
     raw=e.__cause__.read()
     body='Sin cuerpo' if not raw else 'Respuesta no JSON omitida por privacidad ('+str(len(raw))+' bytes)'
     try:body=clean(json.loads(raw))
     except ValueError:pass
   rows.append([path,form,op,http,status,payload,body])
   Path('lecturas.json').write_text(json.dumps([stamp,rows]),encoding='utf8')
   if i%20==0 or path=='admin/nat':print(i,form,status,flush=True)
if __name__=='__main__':
 try:run(getpass.getpass())
 except Exception as e:print(type(e).__name__)
