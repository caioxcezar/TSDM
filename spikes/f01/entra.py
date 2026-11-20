"""Interactive Azure SQL login for the spike, using only the Python standard library."""
import base64
import hashlib
import json
import os
import secrets
import subprocess
import time
import webbrowser
from http.server import BaseHTTPRequestHandler, HTTPServer
from urllib.parse import parse_qs, urlencode, urlsplit, quote
from urllib.request import urlopen

def login(authority, client, browser=webbrowser.open):
    verifier = secrets.token_urlsafe(48)
    state = secrets.token_urlsafe(32)
    challenge = base64.urlsafe_b64encode(hashlib.sha256(verifier.encode()).digest()).rstrip(b'=').decode()
    received = {}
    class Callback(BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass
        def do_GET(self):
            url = urlsplit(self.path)
            params = parse_qs(url.query)
            valid = url.path == '/callback' and params.get('state') == [state] and len(params.get('code', [])) == 1
            self.send_response(200 if valid else 400)
            self.end_headers()
            if valid:
                received['code'] = params['code'][0]
                self.wfile.write(b'You may close this window.')
    with HTTPServer(('127.0.0.1', 0), Callback) as server:
        redirect = f'http://127.0.0.1:{server.server_port}/callback'
        common = dict(client_id=client, redirect_uri=redirect, scope='https://database.windows.net/.default')
        query = dict(common, response_type='code', state=state, code_challenge_method='S256',
                     code_challenge=challenge, prompt='select_account')
        if os.environ.get('TSDM_ENTRA_LOGIN_HINT'):
            query['login_hint'] = os.environ['TSDM_ENTRA_LOGIN_HINT']
        browser(authority + '/authorize?' + urlencode(query))
        deadline = time.monotonic() + 180
        while not received and time.monotonic() < deadline:
            server.timeout = 1
            server.handle_request()
    if not received:
        raise TimeoutError('Browser callback expired')
    body = urlencode(dict(common, **received, grant_type='authorization_code', code_verifier=verifier)).encode()
    with urlopen(authority + '/token', body, timeout=15) as response:
        return json.load(response)['access_token']

if __name__ == '__main__':
    for key in ('SERVER', 'DATABASE', 'TENANT', 'CLIENT_ID'):
        if not os.environ.get('TSDM_ENTRA_' + key):
            raise SystemExit('SKIPPED: missing TSDM_ENTRA_' + key)
    tenant = quote(os.environ['TSDM_ENTRA_TENANT'], safe='')
    token = login(f'https://login.microsoftonline.com/{tenant}/oauth2/v2.0', os.environ['TSDM_ENTRA_CLIENT_ID'])
    subprocess.run(['target/release/driver-probe'], env=dict(os.environ, TSDM_ACCESS_TOKEN=token), check=True)
