#!/usr/bin/env python3
"""Verify that marketplace/catalog.json matches the DLL artifacts shipped in the repo."""
import hashlib
import json
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[1]
market = root / "marketplace"
catalog = json.loads((market / "catalog.json").read_text(encoding="utf-8"))
assert catalog.get("schema") == 1, "schema must be 1"
seen = set()
names = {}
errors = []
for item in catalog.get("items", []):
    ident = item.get("id", "")
    if not ident or ident in seen:
        errors.append(f"duplicate or empty id: {ident!r}")
    seen.add(ident)
    name_key = str(item.get("name", "")).strip().casefold()
    if not name_key:
        errors.append(f"{ident}: empty name")
    elif name_key in names:
        errors.append(f"{ident}: duplicate display name {item.get('name')!r} (already used by {names[name_key]})")
    else:
        names[name_key] = ident
    target = market / str(item.get("path", ""))
    if not target.is_file():
        errors.append(f"{ident}: missing {target}")
        continue
    data = target.read_bytes()
    actual_hash = hashlib.sha256(data).hexdigest()
    if actual_hash != str(item.get("sha256", "")).lower():
        errors.append(f"{ident}: SHA-256 mismatch ({actual_hash})")
    if int(item.get("size", 0) or 0) != len(data):
        errors.append(f"{ident}: size mismatch ({len(data)})")
    if item.get("file") != target.name or target.suffix.lower() != ".dll":
        errors.append(f"{ident}: file/path mismatch")
    if item.get("kind") not in ("effect", "expansion"):
        errors.append(f"{ident}: invalid kind")
    print(f"OK {ident:24s} {len(data):5d} bytes  {actual_hash[:12]}…  -> {item.get('path')}")
if not seen:
    errors.append("catalog has no items")
if errors:
    print("\n".join(errors), file=sys.stderr)
    sys.exit(1)
print(f"Verified {len(seen)} marketplace items.")
