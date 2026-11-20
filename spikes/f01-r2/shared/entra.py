"""Reuse the round-one loopback PKCE client for both Microsoft drivers."""
import base64
import json
import os
import runpy
import subprocess
import sys
from pathlib import Path
from urllib.parse import quote

keys = ["TSDM_ENTRA_" + key for key in ("SERVER", "DATABASE", "TENANT", "CLIENT_ID")]
if not all(os.environ.get(key) for key in keys):
    print("SKIPPED D11 (four Entra settings required)")
    raise SystemExit
login = runpy.run_path(str(Path(__file__).resolve().parents[2] / "f01/entra.py"))["login"]
authority = "https://login.microsoftonline.com/" + quote(os.environ[keys[2]], safe="") + "/oauth2/v2.0"
token = login(authority, os.environ[keys[3]])
claims = json.loads(base64.urlsafe_b64decode(token.split(".")[1] + "=="))
print("token for", claims.get("upn") or claims.get("unique_name"), "aud", claims.get("aud"), file=sys.stderr)
if "--sqlclient" in sys.argv:
    # Microsoft.Data.SqlClient probe on the host; build it first with dotnet build -c Release.
    root = Path(__file__).resolve().parents[1]
    probe = root / "csharp/bin/Release/net10.0/driver-probe.dll"
    subprocess.run(["dotnet", str(probe), "entra", str(root / "shared/cases/D11.sql")],
                   input=token+"\n", text=True, check=True)
    raise SystemExit
for probe in ("/work/rust/target/release/driver-probe", "/work/c-bin/driver-probe"):
    env = [arg for key in keys for arg in ("-e", key)]
    subprocess.run(["docker", "exec", "-i", *env, "tsdm-r2-client", probe, "entra", "/work/cases/D1.sql"],
                   input=token+"\n", text=True, check=True)
