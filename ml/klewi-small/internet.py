"""Keyless web search and permission-aware text collection for Klewi Small.

Usage:
  python ml/klewi-small/internet.py search "Rust ownership"
  python ml/klewi-small/internet.py collect "Rust programming basics" --max-pages 3

Search uses DuckDuckGo via the ddgs package. Collection fetches public pages only,
checks robots.txt, limits response sizes, and stores plain text as JSONL.
"""
import argparse
import ipaddress
import json
import socket
import time
from pathlib import Path
from urllib.parse import urlparse
from urllib.robotparser import RobotFileParser

import requests
from bs4 import BeautifulSoup
from ddgs import DDGS

USER_AGENT = "KlewiResearchBot/1.0 (+https://github.com/veniaminminaj-tech/Klewi-desktop)"
MAX_BYTES = 350_000
MAX_TEXT_CHARS = 12_000
TIMEOUT = 12


def public_http_url(url):
    parsed = urlparse(url)
    if parsed.scheme != "https" or not parsed.hostname or parsed.username or parsed.password:
        return False
    try:
        addresses = socket.getaddrinfo(parsed.hostname, 443, type=socket.SOCK_STREAM)
        return bool(addresses) and all(
            ipaddress.ip_address(item[4][0]).is_global for item in addresses
        )
    except (OSError, ValueError):
        return False


def allowed_by_robots(url):
    parsed = urlparse(url)
    robots_url = f"https://{parsed.netloc}/robots.txt"
    try:
        response = requests.get(
            robots_url, headers={"User-Agent": USER_AGENT}, timeout=TIMEOUT,
            allow_redirects=False,
        )
        if response.status_code == 404:
            return True
        if response.status_code != 200:
            return False
        parser = RobotFileParser()
        parser.set_url(robots_url)
        parser.parse(response.text.splitlines())
        return parser.can_fetch(USER_AGENT, url)
    except requests.RequestException:
        return False


def search_web(query, limit=5):
    results = []
    with DDGS() as ddgs:
        for item in ddgs.text(query, max_results=limit):
            url = item.get("href", "")
            if not public_http_url(url):
                continue
            results.append({
                "title": item.get("title", "")[:300],
                "url": url,
                "snippet": item.get("body", "")[:1200],
            })
    return results


def fetch_page(url):
    if not public_http_url(url) or not allowed_by_robots(url):
        return ""
    try:
        response = requests.get(
            url, headers={"User-Agent": USER_AGENT}, timeout=TIMEOUT,
            allow_redirects=False, stream=True,
        )
        if response.status_code != 200:
            return ""
        if "text/html" not in response.headers.get("Content-Type", "").lower():
            return ""
        chunks, total = [], 0
        for chunk in response.iter_content(16_384):
            total += len(chunk)
            if total > MAX_BYTES:
                break
            chunks.append(chunk)
        html = b"".join(chunks)
        soup = BeautifulSoup(html, "html.parser")
        for node in soup(["script", "style", "nav", "footer", "header", "form", "noscript"]):
            node.decompose()
        title = soup.title.get_text(" ", strip=True) if soup.title else url
        text = " ".join(soup.get_text(" ", strip=True).split())
        text = text[:MAX_TEXT_CHARS]
        if len(text) < 300:
            return ""
        return f"Source: {title}\nURL: {url}\n\n{text}"
    except (requests.RequestException, UnicodeError, ValueError):
        return ""


def main():
    parser = argparse.ArgumentParser(description="Klewi internet tools (no API key)")
    sub = parser.add_subparsers(dest="command", required=True)
    search = sub.add_parser("search", help="Search the public web")
    search.add_argument("query")
    search.add_argument("--limit", type=int, default=5)
    collect = sub.add_parser("collect", help="Collect public web text into training JSONL")
    collect.add_argument("query")
    collect.add_argument("--max-pages", type=int, default=3)
    collect.add_argument("--output", default="ml/klewi-small/data/web.jsonl")
    args = parser.parse_args()

    if args.command == "search":
        for index, item in enumerate(search_web(args.query, max(1, min(args.limit, 10))), 1):
            print(f"{index}. {item['title']}\n   {item['url']}\n   {item['snippet']}\n")
        return

    pages = search_web(args.query, limit=max(1, min(args.max_pages * 2, 10)))
    output = Path(args.output)
    output.parent.mkdir(parents=True, exist_ok=True)
    existing = set()
    if output.exists():
        for line in output.read_text(encoding="utf-8").splitlines():
            try:
                existing.add(json.loads(line).get("url", ""))
            except json.JSONDecodeError:
                continue

    added = 0
    with output.open("a", encoding="utf-8") as file:
        for item in pages:
            if added >= max(1, min(args.max_pages, 5)) or item["url"] in existing:
                continue
            text = fetch_page(item["url"])
            if not text:
                continue
            file.write(json.dumps({"text": text, "url": item["url"]}, ensure_ascii=False) + "\n")
            existing.add(item["url"])
            added += 1
            time.sleep(1)
    print(f"Added {added} public pages to {output}. Review sources before training.")


if __name__ == "__main__":
    main()
