import os
import asyncio,base64,getpass,json,sys,re
from pathlib import Path
root=Path(__file__).resolve().parent
sys.path.insert(0,str(root/'.oscnord'/'src'))
from deco_mcp.app import DecoAppClient
status=root/'nat-estado.txt'
def report(text):
    print(text)
    status.write_text(text,encoding='utf8')
async def main():
    report('Esperando credenciales')
    email=input('Correo del propietario TP-Link ID: ').strip().lower()
    pwd=getpass.getpass('Clave actual TP-Link ID (oculta): ')
    if not email or not pwd:
        report('Cancelado')
        return
    c=DecoAppClient(os.environ['Router'],email,pwd)
    try:
        report('Consultando TMP')
        result=await c.call(0x40B0)
        rules=result.get('port_forwarding_list') if isinstance(result,dict) else None
        if not isinstance(rules,list):
            report('Respuesta sin lista reconocible')
            return
        print('Nombre | Protocolo | Puerto externo | IP interna | Puerto interno')
        for r in rules:
            try:name=base64.b64decode(r.get('service_name',''),validate=True).decode()
            except Exception:name='(sin nombre legible)'
            print(' | '.join(''.join(ch for ch in str(v) if ch.isprintable()) for v in [name,r.get('protocol'),r.get('external_port'),r.get('internal_ip'),r.get('internal_port')]))
        report('OK - reglas: '+str(len(rules)))
    except Exception as e:
        print(str(e)[:200])
        report('Error: '+type(e).__name__+' / '+type(e.__cause__).__name__)
    finally:await c.close()
if __name__=='__main__':asyncio.run(main())
