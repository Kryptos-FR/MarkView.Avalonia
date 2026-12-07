"""Puts the versions of the documentation site built by site-deploy.yml together into one site.

Usage: MATRIX='{"include": [{"version": "12.5", "latest": true}, ...]}' \
       python3 assemble.py <artifacts dir with site-<version>.tar> <output dir>

- The latest version goes at the root of the output, each other version under <version>/ (each
  was built with that base path).
- Every page loads version-switcher.js from the root, which reads the root's versions.json.
- In an older version, links to the site's absolute URL (menus and pages link the demo and the
  API reference that way) are pointed at the same version, and each page whose path the latest
  version also has names that page as its canonical URL, so search engines send readers to the
  latest documentation.
"""

import html
import json
import os
import re
import shutil
import sys
import tarfile
from pathlib import Path

SITE_URL = os.environ.get("SITE_URL", "https://kryptos-fr.github.io/MarkView.Avalonia").rstrip("/")
SITE_BASEPATH = os.environ.get("SITE_BASEPATH", "/MarkView.Avalonia").rstrip("/")
SWITCHER = Path(__file__).with_name("version-switcher.js")


def page_url(relative: Path) -> str:
    """The URL Lunet gives a page: guides/math/index.html is guides/math, index.html is the root."""
    parts = relative.parts
    if parts[-1] == "index.html":
        parts = parts[:-1]
    return "/".join(parts)


def pages(root: Path, skip=()):
    for path in root.rglob("*.html"):
        relative = path.relative_to(root)
        if relative.parts[0] in skip or relative.parts[0] == "demo":
            continue
        yield path, relative


def insert_in_head(text: str, tags: str) -> str:
    index = text.lower().find("</head>")
    return text if index < 0 else text[:index] + tags + text[index:]


def main(artifacts: Path, output: Path) -> None:
    versions = json.loads(os.environ["MATRIX"])["include"]
    versions.sort(key=lambda v: [int(n) for n in v["version"].split(".")], reverse=True)
    latest = next(v for v in versions if v["latest"])
    older = [v for v in versions if not v["latest"]]

    if output.exists():
        shutil.rmtree(output)
    output.mkdir(parents=True)
    with tarfile.open(artifacts / f"site-{latest['version']}.tar") as tar:
        tar.extractall(output, filter="data")
    for version in older:
        target = output / version["version"]
        if target.exists():
            sys.exit(f"The latest version already has {version['version']}/: rename it or drop that version.")
        target.mkdir()
        with tarfile.open(artifacts / f"site-{version['version']}.tar") as tar:
            tar.extractall(target, filter="data")
        # Only the root's robots.txt and sitemap.xml count; the latest version's sitemap is enough.
        for name in ("robots.txt", "sitemap.xml"):
            (target / name).unlink(missing_ok=True)

    switcher = f'<script src="{SITE_BASEPATH}/version-switcher.js" defer></script>\n'
    skip = {v["version"] for v in older}
    for path, _ in pages(output, skip):
        path.write_text(insert_in_head(path.read_text(encoding="utf-8"), switcher), encoding="utf-8")

    latest_pages = {page_url(relative) for _, relative in pages(output, skip)}
    absolute_link = re.compile(r'href="' + re.escape(SITE_URL) + r'(?=[/"#?])/?')
    for version in older:
        root = output / version["version"]
        version_base = f'href="{SITE_BASEPATH}/{version["version"]}/'
        for path, relative in pages(root):
            text = absolute_link.sub(version_base, path.read_text(encoding="utf-8"))
            tags = switcher
            url = page_url(relative)
            if url in latest_pages:
                canonical = f"{SITE_URL}/{url}" if url else f"{SITE_URL}/"
                tags = f'<link rel="canonical" href="{html.escape(canonical)}">\n' + tags
            path.write_text(insert_in_head(text, tags), encoding="utf-8")

    manifest = [
        {"version": v["version"], "path": f"{SITE_BASEPATH}/" if v["latest"] else f"{SITE_BASEPATH}/{v['version']}/", "latest": v["latest"]}
        for v in versions
    ]
    (output / "versions.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    shutil.copy(SWITCHER, output / "version-switcher.js")
    print("Assembled " + ", ".join(f"{m['version']} at {m['path']}" for m in manifest))


if __name__ == "__main__":
    main(Path(sys.argv[1]), Path(sys.argv[2]))
