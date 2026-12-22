"""Refresh the Suite's offline directory from the public AfroSoftware pages."""

from concurrent.futures import ThreadPoolExecutor
from hashlib import sha256
from html import unescape
from html.parser import HTMLParser
from io import BytesIO
from pathlib import Path
from urllib.parse import urljoin, urlsplit
from urllib.request import Request, urlopen
import argparse
import json
import re

from PIL import Image


ORIGIN = "https://afrosoftware.com"
ROOT = Path(__file__).resolve().parents[1]


class Attributes(HTMLParser):
    def __init__(self, markup):
        super().__init__()
        self.tags = []
        self.feed(markup)

    def handle_starttag(self, tag, attrs):
        self.tags.append((tag, dict(attrs)))


def page(path):
    with urlopen(Request(ORIGIN + path, headers={"User-Agent": "AfroSoftware Suite directory"}), timeout=20) as response:
        return response.read().decode("utf-8")


def title(fragment, tag):
    match = re.search(fr"<{tag}\b[^>]*>(.*?)</{tag}>", fragment, re.S)
    return unescape(re.sub(r"<[^>]+>", "", match[1])).strip() if match else ""


def asset(base, path):
    url = urljoin(ORIGIN + base, path)
    return url if urlsplit(url).netloc == "afrosoftware.com" else ""


def read_directory(gallery, website_index):
    logos = {}
    for card in re.findall(r"<article\b[^>]*\bdata-key=.*?</article>", gallery, re.S):
        tags = Attributes(card).tags
        attrs = tags[0][1]
        image = next((a.get("src", "") for t, a in tags if t == "img"), "")
        name = title(card, "h3")
        if name and image and attrs.get("data-key"):
            key = attrs["data-key"]
            logos[key] = {"id": key, "name": name, "description": attrs.get("data-domain", ""),
                          "image": asset("/logos/", image), "url": asset("/logos/", image)}

    sites = {}
    for card in re.findall(r'<article\s+class="project-card"[^>]*>.*?</article>', website_index, re.S):
        tags = Attributes(card).tags
        cover = next((a.get("href", "") for t, a in tags if t == "a" and a.get("class") == "card-cover"), "")
        icon = next((a.get("src", "") for t, a in tags if t == "img" and a.get("class") == "project-logo"), "")
        external = next((a["href"] for t, a in tags if t == "a" and a.get("href", "").startswith("https://")), "")
        desc = re.search(r'<p class="card-idea">(.*?)</p>', card, re.S)
        if not cover or not title(card, "h3"):
            continue
        key = cover.strip("/").split("/")[-1]
        sites[key] = {"id": key, "name": title(card, "h3"), "description": unescape(desc[1]).strip() if desc else "",
                      "image": asset("/", icon) if icon else "", "url": external or asset("/", cover),
                      "details": asset("/", cover), "category": tags[0][1].get("data-group", "")}
    return {"logos": list(logos.values()), "websites": sorted(sites.values(), key=lambda entry: entry["name"].casefold())}


def add_products(directory):
    products = json.loads(page("/api/catalog/products"))["products"]
    directory["games"], directory["mobile"] = [], []
    for item in products:
        slug, kind = item["slug"], item["kind"]
        section = {"App": "apps", "Game": "games", "Software": "software"}.get(kind)
        if not section or not re.fullmatch(r"[a-zA-Z0-9-]+", slug):
            continue
        product_page = f"{ORIGIN}/{section}/{slug}"
        image = item.get("icon") or item.get("cover") or ""
        image = asset("/", image) if image else ""
        releases = {release.get("platform") for release in item.get("releases", [])}
        mobile = ", ".join(platform for platform in ("Android", "iOS") if platform in releases)
        record = {"id": slug, "name": item["name"], "description": item.get("description", ""),
                  "url": product_page, "details": None, "image": image}
        if kind == "Game":
            directory["games"].append({**record, "category": item.get("status")})
        if mobile:
            directory["mobile"].append({**record, "category": mobile})


def make_thumbnail(address):
    path = ROOT / "src" / "Thumbnails" / (sha256(address.encode()).hexdigest() + ".png")
    try:
        with urlopen(Request(address, headers={"User-Agent": "AfroSoftware Suite directory"}), timeout=10) as response:
            if urlsplit(response.geturl()).netloc != "afrosoftware.com":
                return False
            data = response.read(3_000_001)
        if len(data) > 3_000_000:
            return False
        with Image.open(BytesIO(data)) as original:
            if original.width * original.height > 16_000_000:
                return False
            image = original.convert("RGBA")
            image.thumbnail((330, 130), Image.Resampling.LANCZOS)
            image.save(path, optimize=True)
        return True
    except (OSError, ValueError):
        return False


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--logo-page", type=Path)
    parser.add_argument("--website-page", type=Path)
    args = parser.parse_args()
    gallery = args.logo_page.read_text(encoding="utf-8") if args.logo_page else page("/logos/")
    sites = args.website_page.read_text(encoding="utf-8") if args.website_page else page("/websites/")
    directory = read_directory(gallery, sites)
    if not directory["logos"] or not directory["websites"]:
        raise SystemExit("Published directory markup changed. Keep the existing Suite directory.")
    add_products(directory)
    addresses = {entry["image"] for section in directory.values() for entry in section if entry["image"]}
    (ROOT / "src" / "Thumbnails").mkdir(exist_ok=True)
    with ThreadPoolExecutor(max_workers=10) as pool:
        bundled = sum(pool.map(make_thumbnail, sorted(addresses)))
    with (ROOT / "src" / "portfolio.json").open("w", encoding="utf-8") as output:
        json.dump(directory, output, indent=2, ensure_ascii=False)
        output.write("\n")
    print(f"{len(directory['logos'])} logos, {len(directory['websites'])} sites, {len(directory['games'])} games, "
          f"{len(directory['mobile'])} mobile apps, and {bundled}/{len(addresses)} local thumbnails")
