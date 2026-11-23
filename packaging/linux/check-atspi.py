#!/usr/bin/env python3
"""Check that the packaged main window and New Query toolbar button are exposed on AT-SPI."""
import sys
import time

import gi

gi.require_version("Atspi", "2.0")
from gi.repository import Atspi, GLib


def descendants(node):
    for index in range(node.get_child_count()):
        child = node.get_child_at_index(index)
        if child is not None:
            yield child
            yield from descendants(child)


pid = int(sys.argv[1])
deadline = time.monotonic() + 15
while time.monotonic() < deadline:
    desktop = Atspi.get_desktop(0)
    for index in range(desktop.get_child_count()):
        try:
            app = desktop.get_child_at_index(index)
            if app is None or app.get_process_id() != pid:
                continue
            for node in descendants(app):
                if node.get_role() != Atspi.Role.FRAME or node.get_name() != "TSDM":
                    continue
                if any(child.get_role() == Atspi.Role.PUSH_BUTTON and child.get_name() == "New Query"
                       for child in descendants(node)):
                    print("AT-SPI exposes the TSDM frame and New Query button.")
                    sys.exit(0)
        except GLib.Error:
            continue
    time.sleep(0.25)

sys.exit("AT-SPI did not expose the TSDM frame and New Query button.")
