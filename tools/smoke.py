"""Start a disposable host without background jobs. Does not load .env."""
import json, socket, subprocess, sys, tempfile, time
from pathlib import Path
from urllib.request import build_opener, ProxyHandler, Request
from urllib.error import HTTPError, URLError

host = Path(sys.argv[1]).resolve()
client = build_opener(ProxyHandler({}))
with tempfile.TemporaryDirectory() as tmp, socket.socket() as a, socket.socket() as b:
    for s in (a,b):
        s.bind(('127.0.0.1',0))
    ui, ports = [f'http://127.0.0.1:{s.getsockname()[1]}' for s in (a,b)]
    a.close()
    b.close()
    args = ['dotnet',str(host),'--offline=true',f'--Monitor:ListenUrl={ui}',f'--PortWatch:ListenUrl={ports}',
            f'--Monitor:DatabasePath={tmp}/ui.db',f'--PortWatch:DatabasePath={tmp}/ports.db']
    proc = subprocess.Popen(args,cwd=tmp)
    def get(url):
        with client.open(url,timeout=3) as response:
            return response.read()
    try:
        for _ in range(100):
            if proc.poll() is not None:
                raise RuntimeError('Host terminated')
            try:
                if get(ui+'/'):
                    break
            except URLError:
                time.sleep(.1)
        assert get(ui+'/')
        assert json.loads(get(ui+'/api/ports'))['available']
        assert 'listenerCount' in json.loads(get(ports+'/api/status'))
        assert json.loads(get(ports+'/api/bans')) == []
        for url in [ui+'/api/bans',ports+'/api/ports',ports+'/',ui+'/port',ports+'/rotate']:
            try:
                get(url)
                raise AssertionError(url)
            except HTTPError as error:
                assert error.code == 404
        print('OK: independent listeners and local status')
    finally:
        proc.kill()
        proc.wait()
