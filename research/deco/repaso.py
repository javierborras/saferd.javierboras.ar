import os
from lecturas import *
import lecturas
def repeat(password):
 stamp,rows=json.load(open('lecturas.json'))
 assert len(rows)==119
 results={}
 with DecoClient(os.environ['Router'],'admin',password,timeout=6) as c:
  for i,(path,form,op,http,status,payload,body) in enumerate(rows,1):
   assert (path,form,op)==READ_ENDPOINTS[i-1] and payload==dict(operation=op,params=dict(device_mac='default'))
   if not (isinstance(body,str) and body.startswith('Respuesta no JSON') or isinstance(body,dict) and body.get('msg')=='<oculto>'):continue
   time.sleep(.35)
   try:
    raw,k=c._post_encrypted(path,form,payload)
    val=json.loads(decrypt(k.aes_key,k.aes_iv,raw['data'])) if raw.get('data') else raw
    if val.get('msg') and clean(val)==body and re.fullmatch(r'[A-Za-z .,!?_-]{1,90}',val['msg']):results[i]=val['msg']
   except Exception as e:
    if isinstance(e.__cause__,urllib.error.HTTPError) and e.__cause__.code==http:
     raw=e.__cause__.read()
     if len(raw)<1500:
      html=raw.decode('utf8','replace')
      html=re.sub(r';stok=[^/\s<"]*',';stok=<oculto>',html)
      html=re.sub(r'[A-Za-z0-9]{16,}|(?:\d{1,3}\.){3}\d{1,3}','<oculto>',html)
      results[i]=html
   Path('errores.json').write_text(json.dumps(results))
 print(len(results))
