"""Verify outputs that depend on the server version, session ID or local locale."""
import json
import re
import sys
from pathlib import Path
from compare import events

root = Path(sys.argv[1])
cases = Path(__file__).parent / "cases"


def read(name):
    return [json.loads(s) for s in (root / f"{lang}-{name}.jsonl").read_text().splitlines()]


def rows(trace):
    return [e["cells"] for e in trace if e["ev"] == "row"]


failures_by_test = []


def check(label, condition):
    if not condition:
        failures_by_test.append((lang, label))
    print(lang, label, "PASS" if condition else "FAIL")
    return condition


for lang in ("R", "C"):
    for year in (2017, 2022, 2025):
        check(f"D1-{year}", str(year) in rows(read(f"D1-sql{year}"))[0][0])
    for case in ("D5", "D6"):
        with (cases / f"{case}.jsonl").open() as expected, (root / f"{lang}-{case}.jsonl").open() as actual:
            check(case, list(events(expected)) == list(events(actual)))
    for case in ("D4-delay", "D4-stream"):
        trace = read(case)
        cells = rows(trace)
        ends = [e["ok"] for e in trace if e["ev"] == "batch_end"]
        times = re.findall(r"batch 1 ([\d.]+) ms", (root / f"{lang}-{case}.log").read_text())
        check(case, ends == [True, False, True] and cells[0] == cells[-1] and float(times[0]) < 2000)
    check("D8", rows(read("D8"))[0][1] == "TsdmSpike")
    for case in ("D9-loss", "D9-timeout"):
        trace = read(case)
        check(case, any(e["ev"] == "error" for e in trace) and trace[-1] == {"ev": "batch_end", "ok": False})
    for case in ("D12", "D12-estimated"):
        check(case, any("ShowPlanXML" in str(row) for row in rows(read(case))))
    nulls, values = rows(read("D7"))
    names = [c["name"] for c in read("D7")[0]["cols"]]
    reference = dict(i="-2147483648", b="1", t="255", s="-32768", l="9223372036854775807",
                     d="9999999999999999999999999999.9999999999", m="-12,34", sm="0,01",
                     r="-1,25", dt="0001-01-01", tm="23:59:59.9999999", dt2="9999-12-31 00:00:00.0000000",
                     c="a  ", v="", nc="á  ", nv="漢", vm="x"*9000, nm="λ", bin="0x000100", vb="0x00FF",
                     sv="42", h="/1/", gg="0xE6100000010C000000000000F03F0000000000000040",
                     gm="0x00000000010C000000000000F03F0000000000000040")
    v = dict(zip(names, values, strict=True))
    failures = [name for name in reference if v[name] != reference[name]]
    for name, matches in {
        "g": re.fullmatch(r"[A-F0-9]{8}(?:-[A-F0-9]{4}){3}-[A-F0-9]{12}", v["g"]),
        "f": v["f"].upper() in {"1E+100","1E100"},
        "dto": v["dto"].startswith("2020-01-01 01:02:03") and v["dto"].endswith("+05:30"),
        "legacy": v["legacy"]=="1753-01-01 00:00:00.000",
        "sd": v["sd"]=="1900-01-01 00:00:00",
        "x": v["x"].replace(" ", "") == "<r/>",
        "j": json.loads(v["j"]) == {"edge": True},
        "embedding": json.loads(v["embedding"]) == [0, -1, 1],
    }.items():
        if not matches: failures.append(name)
    check("D7", len(names) == len(nulls) == 32 and all(x is None for x in nulls) and not failures)
    print("D7 mismatches", failures)

if failures_by_test:
    raise SystemExit(f"Unmet checks: {failures_by_test}")
