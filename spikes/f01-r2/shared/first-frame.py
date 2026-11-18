"""Upper bound on launch to first non-uniform X framebuffer, sampled externally."""
import os
import subprocess
import sys
import time

start = time.monotonic()
with subprocess.Popen(sys.argv[1:], env=os.environ.copy()) as process:
    try:
        while time.monotonic() - start < 20:
            if process.poll() is not None:
                raise SystemExit(f"UI exited {process.returncode}")
            colors = subprocess.check_output(["import", "-silent", "-window", "root",
                                              "-resize", "32x20!", "-format", "%k", "info:"])
            if int(colors) > 4:
                print(f"first visible frame <= {1000*(time.monotonic()-start):.1f} ms", flush=True)
                break
            time.sleep(0.01)
        else:
            raise SystemExit("No visible frame in 20 seconds")
    finally:
        process.terminate()
