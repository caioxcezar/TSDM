import unittest
import threading
from unittest.mock import patch
from io import BytesIO
from urllib.request import urlopen
from urllib.error import HTTPError
from entra import login, parse_qs, urlsplit, urlencode, base64, hashlib

class Flow(unittest.TestCase):
    def test_callback_and_exchange(self):
        params = {}
        def browser(url):
            params.update(parse_qs(urlsplit(url).query))
            def callback():
                target = params['redirect_uri'][0]
                for state in ['invalid', params['state'][0]]:
                    try:
                        urlopen(target+'?'+urlencode(dict(code='mock', state=state))).close()
                    except HTTPError as error:
                        self.assertEqual(error.code, 400)
            threading.Thread(target=callback, daemon=True).start()
        def exchange(url, body, timeout):
            data = parse_qs(body.decode())
            digest = hashlib.sha256(data['code_verifier'][0].encode()).digest()
            self.assertEqual(params['code_challenge'], [base64.urlsafe_b64encode(digest).rstrip(b'=').decode()])
            self.assertEqual(data['redirect_uri'], params['redirect_uri'])
            self.assertEqual(data['code'], ['mock'])
            return BytesIO(b'{"access_token":"test"}')
        with patch('entra.urlopen', exchange):
            self.assertEqual(login('https://mock.invalid','test-client',browser),'test')
