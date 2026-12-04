"""Check docs/store/google-play/listing.md against Google Play's text limits.

Usage: python tools/store/check_listing.py
Exits 1 if any field is over its limit.
"""
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parents[2]
LISTING = ROOT / "docs" / "store" / "google-play" / "listing.md"

# Heading (any language) -> (field, limit)
FIELDS = {
    "App name": ("name", 30), "Uygulama adı": ("name", 30),
    "Short description": ("short", 80), "Kısa açıklama": ("short", 80),
    "Full description": ("full", 4000), "Tam açıklama": ("full", 4000),
    "What's new": ("notes", 500), "Yenilikler": ("notes", 500),
}


def main() -> int:
    text = LISTING.read_text(encoding="utf-8")
    failed = False
    for lang in re.split(r"^## ", text, flags=re.M)[1:]:
        lang_name = lang.splitlines()[0].strip()
        if lang_name == "Graphics":
            continue
        for block in re.split(r"^### ", lang, flags=re.M)[1:]:
            heading, _, body = block.partition("\n")
            key = next((k for k in FIELDS if heading.startswith(k)), None)
            if key is None:
                continue
            field, limit = FIELDS[key]
            body = body.split("\n---")[0].strip()
            n = len(body)
            ok = n <= limit
            failed |= not ok
            print(f"{'OK  ' if ok else 'OVER'} {lang_name:<22} {field:<6} {n:>5}/{limit}")
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
