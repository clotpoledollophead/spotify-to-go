"""Regenerate the app icon and matching SVG/PNG logo assets."""
from pathlib import Path
import runpy
runpy.run_path(str(Path(__file__).with_name("make-logo.py")), run_name="__main__")
