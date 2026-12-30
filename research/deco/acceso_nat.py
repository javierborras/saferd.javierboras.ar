import os
import getpass,time,asyncio,sys,json,socket,secrets,base64,datetime
from pathlib import Path
root=Path(__file__).resolve().parent
sys.path.insert(0,str(root/'.oscnord/src'))
from deco_mcp.app import DecoAppClient
state=root/'nat-prueba-estado.txt'
def say(x):
 print(x,flush=True)
 state.write_text(x,encoding='utf8')
def credentials():
 say('Esperando credenciales')
 email=input('Correo del propietario TP-Link ID: ').strip().lower()
 pwd=getpass.getpass('Clave actual (oculta): ')
 if not email or not pwd:return
 from prueba_nat import run
 asyncio.run(run(DecoAppClient(os.environ['Router'],email,pwd)))
if __name__=='__main__':credentials()
