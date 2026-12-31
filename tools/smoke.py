"""Start a disposable host without background jobs. Does not load .env."""
import shutil, json, socket, subprocess, sys, tempfile, time
from pathlib import Path
from urllib.request import build_opener, ProxyHandler, Request
from urllib.error import HTTPError, URLError

client = build_opener(ProxyHandler({}))
def check(host, tmp, *, legacy=False):
    a, b = socket.socket(), socket.socket()
    for s in (a,b):
        s.bind(('127.0.0.1',0))
    ui, ports = [f'http://127.0.0.1:{s.getsockname()[1]}' for s in (a,b)]
    a.close()
    b.close()
    token = 'synthetic-smoke-credential'
    args = ['dotnet',str(host),'--offline=true',f'--Monitor:ListenUrl={ui}',f'--PortWatch:ListenUrl={ports}',
            f'--Monitor:RemoteApiToken={token}',f'--Monitor:DatabasePath={tmp}/ui.db',f'--PortWatch:DatabasePath={tmp}/ports.db']
    proc = subprocess.Popen(args,cwd=tmp)
    def get(url):
        if isinstance(url, str):
            url = Request(url, headers={'X-Api-Token': token})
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
        if not legacy:
            with client.open(ui+'/mobile.html', timeout=3) as mobile:
                assert "script-src 'self'" in mobile.headers['Content-Security-Policy']
                assert b'/mobile.js' in mobile.read()
            assert b'localStorage.removeItem' in get(ui+'/mobile.js')
        assert json.loads(get(ui+'/api/status'))
        public_key = json.loads(get(ui+'/api/push/public-key'))['publicKey']
        assert public_key
        for url, status, headers in [] if legacy else [
            (ports+'/api/bans', 403, {'X-Forwarded-For': '192.0.2.2'}),
            (ui+'/api/status', 401, {}),
            (ports+'/api/status', 401, {}),
            (ui+'/api/status?token='+token, 401, {}),
        ]:
            try:
                get(Request(url, headers=headers))
                raise AssertionError('forwarded request accepted')
            except HTTPError as error:
                assert error.code == status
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
        return public_key
    finally:
        proc.kill()
        proc.wait()

if __name__ == '__main__':
    with tempfile.TemporaryDirectory() as temp:
        root = Path(temp)
        data = root/'data'
        data.mkdir()
        current = Path(sys.argv[1]).resolve()
        if len(sys.argv) == 2:
            check(current, data)
        else:
            previous = Path(sys.argv[2]).resolve()
            def install(src, slot):
                shutil.copytree(src.parent, root/slot)
                return root/slot/src.name

            old = install(previous, 'v1')
            key = check(old, data, legacy=True)
            shutil.copytree(data, root/'backup')
            updated = install(current, 'v2')
            assert check(updated, data) == key
            assert check(old, root/'backup', legacy=True) == key
            print('OK: staged upgrade and rollback retained VAPID identity')
