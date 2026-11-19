#!/usr/bin/env python3
"""Check a running TSDM window on the current AT-SPI bus (PyGObject + Atspi 2.0)."""
import argparse
import sys
import time

import gi

gi.require_version("Atspi", "2.0")
from gi.repository import Atspi, GLib


def children(node):
    for index in range(node.get_child_count()):
        child = node.get_child_at_index(index)
        if child is not None:
            yield child


def inspect(node, depth, in_explorer, lines, found):
    role = node.get_role()
    name = node.get_name()
    states = node.get_state_set()
    expandable = states.contains(Atspi.StateType.EXPANDABLE)
    expanded = states.contains(Atspi.StateType.EXPANDED)
    collapsed = states.contains(Atspi.StateType.COLLAPSED)
    state = "expanded" if expanded else "collapsed" if collapsed or expandable else ""
    lines.append(f"{'  ' * depth}{node.get_role_name()} {name!r} {state}".rstrip())
    if role == Atspi.Role.PUSH_BUTTON and name == "Execute":
        found.add("Execute")
    in_explorer |= role == Atspi.Role.TREE and name == "Object Explorer"
    if in_explorer and role == Atspi.Role.TREE_ITEM and name == "TsdmSpike" and state:
        found.add("TsdmSpike")
    for child in children(node):
        inspect(child, depth + 1, in_explorer, lines, found)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--pid", type=int, help="restrict to this probe process")
    parser.add_argument("--timeout", type=float, default=10)
    args = parser.parse_args()
    deadline = time.monotonic() + args.timeout
    last = "TSDM window absent"
    while True:
        for app in children(Atspi.get_desktop(0)):
            try:
                if args.pid and app.get_process_id() != args.pid:
                    continue
                for window in children(app):
                    if window.get_name() != "TSDM" or window.get_role() not in (
                        Atspi.Role.FRAME, Atspi.Role.WINDOW, Atspi.Role.DIALOG
                    ):
                        continue
                    lines, found = [], set()
                    inspect(window, 0, False, lines, found)
                    last = "\n".join(lines)
                    if found == {"Execute", "TsdmSpike"}:
                        print(last)
                        return 0
            except GLib.Error as exc:
                if args.pid:
                    last = str(exc)
        if time.monotonic() >= deadline:
            print(last, file=sys.stderr)
            return 1
        time.sleep(0.25)


if __name__ == "__main__":
    sys.exit(main())
