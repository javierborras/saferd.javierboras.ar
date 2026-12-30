import os
import argparse
import getpass
import json
import sys
from tplink_deco_api import DecoClient, endpoints
from tplink_deco_api.models.rsa_key import RsaKey

HOST = os.environ["Router"]


def probe():
    api = DecoClient(HOST, "admin", "", timeout=5)
    for form, field in [("auth", "key"), ("keys", "password")]:
        url = endpoints.login_url(HOST, form)
        response = api._transport.post_json(url, {"operation": "read"})
        if response.get("error_code") != 0:
            raise RuntimeError(form)
        data = response["result"]
        if form == "auth":
            int(data["seq"])
        n, e = data[field]
        RsaKey.from_hex(n, e)
    return {"host": HOST, "auth": "OK", "keys": "OK", "login": "sin probar"}


def clients():
    if not sys.stdin.isatty():
        sys.exit("Abri una terminal interactiva para ingresar la clave.")
    password = getpass.getpass("Clave del propietario TP-Link ID: ")
    if not password:
        sys.exit("Cancelado")
    with DecoClient(HOST, "admin", password) as api:
        return [dict(name=c.name, ip=c.ip, mac=c.mac, online=c.online)
                for c in api.get_client_list()]


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--clientes", action="store_true")
    args = parser.parse_args()
    try:
        result = probe()
        if args.clientes:
            result = clients()
        print(json.dumps(result, indent=2))
    except Exception as error:
        sys.exit("Fallo la consulta al Deco: " + type(error).__name__)
