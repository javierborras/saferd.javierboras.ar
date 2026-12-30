static class Dashboard
{
    public const string Html = """
<!doctype html><html lang="es"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Acceso RDP</title>
<style>
body{background:#0d1b2a;color:#eaf2f8;font:17px/1.55 system-ui;margin:10vh auto;width:min(90%,34rem)}
main{background:#152a3d;border:1px solid #375064;padding:clamp(1rem,5vw,3rem);border-radius:20px}
h1{font-size:1.25rem;margin:0}output{font:600 clamp(3rem,14vw,6rem) monospace;color:#72e4cb}
button{background:#72e4cb;border:0;padding:1em 1.5em;border-radius:9px;font:inherit;font-weight:600;cursor:pointer}
button:disabled{opacity:.45}small{color:#aac0d4}#notice{color:#ffcb89}
</style>
<main><small>DECO X50 · ACCESO REMOTO</small><h1>Puerto WAN de RDP</h1>
<output id="port">—</output><div id="info"></div><p id="notice" role="status"></p>
<button disabled id="rotate">Cambiar puerto ahora</button>
<p><small>La reconexión puede interrumpir la sesión. Se conserva el puerto interno 3389.</small></p></main>
<script src="/app.js"></script></html>
""";
    public const string Script = """
const el=id=>document.getElementById(id);
let current=0,busy=false;
async function refresh(){
 try{
 const r=await fetch('/status',{cache:'no-store'});
 if(!r.ok)throw Error();
 const s=await r.json();current=s.port;
 el('port').textContent=current||'—';
 el('info').textContent=(s.demo?'SIMULACIÓN · ':'')+(s.enabled?'Intervalo de '+s.minutes+' min':'Solo lectura')+' · Última verificación '+new Date(s.verifiedAt).toLocaleString();
 el('notice').textContent=s.suspended?'Rotación suspendida. Revisá el Deco antes de reiniciar.':s.lastError?'No se pudo verificar el cambio.':'';
 el('rotate').disabled=busy||!current||!s.enabled||s.suspended;
 }catch{el('port').textContent='—';el('rotate').disabled=true;el('notice').textContent='Sin conexión al servicio';}
}
el('rotate').onclick=async()=>{
 if(!confirm('¿Cambiar el puerto '+current+' y reconectar Terminals?'))return;
 busy=true;el('rotate').disabled=true;
 try{const res=await fetch('/rotate?expected='+current,{method:'POST',headers:{'X-Deco-Action':'rotate'}});if(!res.ok)throw Error();}
 catch{alert('Cambio sin confirmar. Verificá el estado antes de repetir.');}
 finally{busy=false;await refresh();}
};
refresh();setInterval(()=>{if(!busy)refresh()},5000);
""";
}
