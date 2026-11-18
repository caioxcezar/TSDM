"""Compare JSONL events in wire order with exact JSON value types."""
import argparse
import json
from itertools import zip_longest


def events(stream):
    for line in stream:
        event = json.loads(line)
        event.pop("elapsed_ms", None)
        yield json.dumps(event, sort_keys=True, ensure_ascii=False)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("expected", "actual"):
        parser.add_argument(name, type=argparse.FileType("r", encoding="utf-8"))
    args = parser.parse_args()
    for n, (want, got) in enumerate(zip_longest(events(args.expected), events(args.actual)), 1):
        if want != got:
            raise SystemExit(f"event {n}\nexpected {want}\nreceived {got}")
