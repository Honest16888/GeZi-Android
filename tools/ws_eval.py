import base64, json, os, socket, struct, sys, urllib.request

def find_ws():
    with urllib.request.urlopen("http://127.0.0.1:9222/json", timeout=5) as r:
        pages = json.load(r)
    for p in pages:
        if p.get("type") == "page" and "127.0.0.1" in (p.get("url") or ""):
            return p["webSocketDebuggerUrl"]
    raise SystemExit("no target page")

def ws_recv(sock, n):
    buf = b""
    while len(buf) < n:
        d = sock.recv(n - len(buf))
        if not d:
            raise SystemExit("closed")
        buf += d
    return buf

def ws_frame(sock, payload, opcode=1):
    mask = os.urandom(4)
    header = bytes([0x80 | opcode])
    ln = len(payload)
    if ln < 126:
        header += bytes([0x80 | ln])
    elif ln < 65536:
        header += bytes([0x80 | 126]) + struct.pack("!H", ln)
    else:
        header += bytes([0x80 | 127]) + struct.pack("!Q", ln)
    sock.sendall(header + mask + bytes(b ^ mask[i % 4] for i, b in enumerate(payload)))

def ws_read(sock):
    while True:
        h = ws_recv(sock, 2)
        opcode = h[0] & 0x0F
        ln = h[1] & 0x7F
        if ln == 126:
            ln = struct.unpack("!H", ws_recv(sock, 2))[0]
        elif ln == 127:
            ln = struct.unpack("!Q", ws_recv(sock, 8))[0]
        if h[1] & 0x80:
            mask = ws_recv(sock, 4)
        else:
            mask = None
        data = ws_recv(sock, ln)
        if mask:
            data = bytes(b ^ mask[i % 4] for i, b in enumerate(data))
        if opcode == 1:
            return data.decode("utf-8", "replace")
        if opcode == 8:
            raise SystemExit("ws closed")

def main():
    expr = sys.argv[1]
    ws_url = find_ws()
    host_port = ws_url.split("//")[1].split("/")[0]
    host, port = host_port.split(":")
    path = "/" + ws_url.split("/", 3)[3]
    sock = socket.create_connection((host, int(port)), timeout=10)
    key = base64.b64encode(os.urandom(16)).decode()
    req = (f"GET {path} HTTP/1.1\r\nHost: {host_port}\r\nUpgrade: websocket\r\n"
           f"Connection: Upgrade\r\nSec-WebSocket-Key: {key}\r\nSec-WebSocket-Version: 13\r\n\r\n")
    sock.sendall(req.encode())
    resp = b""
    while b"\r\n\r\n" not in resp:
        resp += sock.recv(4096)
    if b"101" not in resp.split(b"\r\n")[0]:
        raise SystemExit("upgrade failed: " + resp[:120].decode("latin1"))
    call = {"id": 1, "method": "Runtime.evaluate",
            "params": {"expression": expr, "returnByValue": True, "awaitPromise": True}}
    ws_frame(sock, json.dumps(call).encode())
    msg = json.loads(ws_read(sock))
    res = msg.get("result", {}).get("result", {})
    if res.get("subtype") == "error":
        print("JSERROR:", res.get("description", "")[:400])
    else:
        print(json.dumps(res.get("value"), ensure_ascii=False))
    sock.close()

main()
