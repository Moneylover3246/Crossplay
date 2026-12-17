#!/usr/bin/env python3
"""Fake Terraria client: checks that Crossplay rewrites the ConnectRequest."""
import socket
import struct
import sys
import time


def write_7bit(n: int) -> bytes:
    """Encode an int the way BinaryWriter.Write(int) does (7-bit varint)."""
    out = b""
    while True:
        b = n & 0x7F
        n >>= 7
        if n:
            out += bytes([b | 0x80])
        else:
            out += bytes([b])
            return out


def packet(msg_id: int, payload: bytes) -> bytes:
    """Build a raw Terraria packet: ushort length + byte msgId + payload."""
    body = bytes([msg_id]) + payload
    return struct.pack("<H", 2 + len(body)) + body


def read_packets(sock, budget=3.0):
    """Return [(msg_id, payload)] while reading for 'budget' seconds."""
    sock.settimeout(0.5)
    buf = b""
    end = time.time() + budget
    packets = []
    while time.time() < end:
        try:
            chunk = sock.recv(65536)
            if not chunk:
                break
            buf += chunk
        except socket.timeout:
            continue
        while len(buf) >= 3:
            (length,) = struct.unpack_from("<H", buf, 0)
            if length < 3 or len(buf) < length:
                break
            msg_id = buf[2]
            packets.append((msg_id, buf[3:length], length))
            buf = buf[length:]
    return packets


def connect_and_send(version: str, port: int):
    """Connect, send a ConnectRequest with the given version, collect replies."""
    s = socket.create_connection(("127.0.0.1", port), timeout=10)
    payload = write_7bit(len(version)) + version.encode()
    s.sendall(packet(1, payload))
    packets = read_packets(s)
    s.close()
    return packets


def main():
    port = int(sys.argv[1]) if len(sys.argv) > 1 else 7778
    ok = True

    print("=== A: 1.4.6.2 client (Terraria329) ===")
    packets = connect_and_send("Terraria329", port)
    ids = [p[0] for p in packets]
    print("  packets received:", ids)
    disconnect = [p for p in packets if p[0] == 2]
    status = [p for p in packets if p[0] == 9]
    if disconnect:
        print("  DISCONNECTED by the server (msg 2):", disconnect[0][1][:40])
        ok = False
    else:
        print("  no disconnect ✓")
    if status:
        print("  received msg 9 ('Fixing Version...' notice) ✓")
    else:
        print("  msg 9 was NOT received ✗")
        ok = False

    time.sleep(0.5)

    print("=== B: client that is too old (Terraria200) ===")
    packets = connect_and_send("Terraria200", port)
    ids = [p[0] for p in packets]
    print("  packets received:", ids)
    disconnect = [p for p in packets if p[0] == 2]
    if disconnect:
        print("  rejected by the server (msg 2) ✓  (the 269 floor works)")
    else:
        print("  was NOT rejected ✗")
        ok = False

    print("RESULT:", "OK" if ok else "FAILED")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
