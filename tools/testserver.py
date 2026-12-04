# -*- coding: utf-8 -*-
"""Range-capable + globally throttled static server for resume/stream E2E test.
Usage: python testserver.py <dir> <port> <bytes_per_sec>
"""
import http.server, os, sys, threading, time

ROOT = os.path.abspath(sys.argv[1])
PORT = int(sys.argv[2])
RATE = int(sys.argv[3])
_lock = threading.Lock()
_sent = [0.0]
_t0 = [time.time()]

def throttle(n):
    sleep_for = 0.0
    with _lock:
        now = time.time()
        if now - _t0[0] > 1.0:
            _t0[0] = now
            _sent[0] = 0.0
        _sent[0] += n
        due = _sent[0] / RATE
        wall = now - _t0[0]
        if due > wall:
            sleep_for = min(due - wall, 0.5)
    if sleep_for > 0:
        time.sleep(sleep_for)

class H(http.server.BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(self, *a):
        pass

    def handle_one_request(self):
        try:
            http.server.BaseHTTPRequestHandler.handle_one_request(self)
        except OSError:
            self.close_connection = True

    def do_HEAD(self):
        self._serve(True)

    def do_GET(self):
        self._serve(False)

    def _serve(self, head):
        try:
            self._serve_inner(head)
        except OSError:
            self.close_connection = True

    def _serve_inner(self, head):
        path = os.path.normpath(os.path.join(ROOT, self.path.lstrip("/").split("?")[0]))
        if not path.startswith(ROOT) or not os.path.isfile(path):
            self.send_error(404)
            return
        size = os.path.getsize(path)
        start, end = 0, size - 1
        rng = self.headers.get("Range")
        if rng and rng.startswith("bytes="):
            spec = rng[6:]
            a, _, b = spec.partition("-")
            try:
                if a:
                    start = int(a)
                    if b:
                        end = min(int(b), size - 1)
                elif b:
                    start = max(0, size - int(b))
            except ValueError:
                start, end = 0, size - 1
        if start > end or start >= size:
            self.send_response(416)
            self.send_header("Content-Range", "bytes */%d" % size)
            self.end_headers()
            return
        length = end - start + 1
        self.send_response(206 if rng else 200)
        self.send_header("Content-Type", "application/octet-stream")
        self.send_header("Accept-Ranges", "bytes")
        if rng:
            self.send_header("Content-Range", "bytes %d-%d/%d" % (start, end, size))
        self.send_header("Content-Length", str(length))
        self.end_headers()
        if head:
            return
        with open(path, "rb") as f:
            f.seek(start)
            remaining = length
            while remaining > 0:
                n = min(65536, remaining)
                data = f.read(n)
                if not data:
                    break
                throttle(len(data))
                self.wfile.write(data)
                remaining -= len(data)

class S(http.server.ThreadingHTTPServer):
    daemon_threads = True
    allow_reuse_address = True
    request_queue_size = 256

S(("0.0.0.0", PORT), H).serve_forever()
