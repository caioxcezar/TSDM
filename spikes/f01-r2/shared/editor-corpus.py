"""Generate the two E2 documents shared by the release editor probes."""
from pathlib import Path
out = Path(__file__).resolve().parents[1] / "artifacts" / "editor"
out.mkdir(parents=True, exist_ok=True)
for lines in (10000, 100000):
    (out / f"{lines}.sql").write_bytes(b"SELECT 1;\n" * lines)
