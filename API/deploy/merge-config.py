#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
"""Writes the installer's settings into config.json and keeps every other setting in it.

usage: merge-config.py <config.json> name=value ...
"""
import json
import sys
from pathlib import Path

path = Path(sys.argv[1])
config = json.loads(path.read_text()) if path.exists() else {}
for setting in sys.argv[2:]:
    name, value = setting.split("=", 1)
    config[name] = int(value) if value.isdigit() else value
path.write_text(json.dumps(config, indent=2) + "\n")
