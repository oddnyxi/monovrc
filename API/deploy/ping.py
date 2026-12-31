#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
"""Checks whether the Photon server is reachable.  python3 ping.py pun.example.com 5055"""
import socket
import sys
import time

ATTEMPTS = 6
FILLER = b"\x7d" * 12  # the game's region ping: filler and a counter, echoed unchanged


def main() -> int:
    if len(sys.argv) != 3:
        print("usage: python3 ping.py <host> <port>")
        return 2
    host, port = sys.argv[1], int(sys.argv[2])
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as sock:
        sock.settimeout(0.7)
        for attempt in range(1, ATTEMPTS + 1):
            start = time.monotonic()
            try:
                sock.sendto(FILLER + bytes([attempt]), (host, port))
                if len(sock.recv(64)) == len(FILLER) + 1:
                    print(f"  reply from {host}:{port} in {(time.monotonic() - start) * 1000:.0f} ms")
                    return 0
            except OSError:
                pass  # timed out; send another
    print(f"  no reply from {host}:{port}")
    return 1


if __name__ == "__main__":
    sys.exit(main())
