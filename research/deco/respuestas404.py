import os
from lecturas import *
def collect(password):
 _,rows=json.load(open('lecturas.json'))
 results={}
 with DecoClient(os.environ['Router'],'admin',password,timeout=6) as c:
  for i,(path,form,op,http,status,payload,body) in enumerate(rows,1):
   if http!=404:continue
   assert (path,form,op)==READ_ENDPOINTS[i-1] and payload==dict(operation=op,params=dict(device_mac='default'))
   time.sleep(.42)
   try:c._post_encrypted(path,form,payload)
   except Exception as e:
    if isinstance(e.__cause__,urllib.error.HTTPError) and e.__cause__.code==404:
     raw=e.__cause__.read().decode()
     k=c._require_auth().keys
     try:
      content=decrypt(k.aes_key,k.aes_iv,raw)
      if isinstance(content,bytes):content=content.decode()
      content=re.sub(r';stok=[^/\s<"]*',';stok=<oculto>',content)
      content=re.sub(r'[a-fA-F0-9]{16,}|(?:\d{1,3}\.){3}\d{1,3}','<oculto>',content)
      results[i]=content
     except Exception:
      results[i]='Cuerpo codificado omitido ('+str(len(raw))+' bytes)'
   Path('http404.json').write_text(json.dumps(results))
   if len(results)==1 and results[i].startswith('Cuerpo'):break
