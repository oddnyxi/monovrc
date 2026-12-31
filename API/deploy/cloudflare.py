#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
"""Adds the two DNS records if they are missing. Never changes an existing record.

usage: CF_API_TOKEN=... cloudflare.py <domain> <ip> <web host> <photon host>
The token needs Zone > DNS > Edit for the domain.
"""
import json
import os
import sys
import urllib.error
import urllib.request

API = os.environ.get("CF_API_BASE", "https://api.cloudflare.com/client/v4")


def call(path, body=None):
    request = urllib.request.Request(
        API + path,
        data=None if body is None else json.dumps(body).encode(),
        headers={
            "Authorization": "Bearer " + os.environ["CF_API_TOKEN"],
            "Content-Type": "application/json",
        },
    )
    try:
        with urllib.request.urlopen(request, timeout=15) as response:
            answer = json.load(response)
    except urllib.error.HTTPError as error:
        answer = json.load(error)
    if not answer.get("success"):
        raise RuntimeError((answer.get("errors") or [{"message": "the request failed"}])[0]["message"])
    return answer["result"]


def proxy_word(proxied):
    return "proxied" if proxied else "DNS only"


def main():
    domain, ip, web, photon = sys.argv[1:]
    zones = call(f"/zones?name={domain}")
    if not zones:
        raise RuntimeError(f"this token can't see {domain}")
    records = f"/zones/{zones[0]['id']}/dns_records"
    right = True
    for name, proxied in ((web, True), (photon, False)):
        have = [r for r in call(f"{records}?name={name}") if r["type"] in ("A", "AAAA", "CNAME")]
        if not have:
            call(records, {"type": "A", "name": name, "content": ip, "proxied": proxied, "ttl": 1})
            print(f"  added {name}")
        elif [(r["type"], r["content"], r["proxied"]) for r in have] == [("A", ip, proxied)]:
            print(f"  {name} is already right")
        else:
            right = False
            now = ", ".join(f"{r['type']} {r['content']} ({proxy_word(r['proxied'])})" for r in have)
            print(f"  {name} exists as {now}. It was left alone; it should be A {ip} ({proxy_word(proxied)}).")
    return 0 if right else 1


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (RuntimeError, OSError) as error:
        print(f"  Cloudflare: {error}")
        sys.exit(1)
