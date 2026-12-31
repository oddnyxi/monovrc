import http.server,ssl,threading
class H(http.server.BaseHTTPRequestHandler):
    def do_GET(s): s.send_response(200); s.send_header("Content-Length","2"); s.end_headers(); s.wfile.write(b"ok")
    def log_message(s,*a): pass
a=http.server.ThreadingHTTPServer(("127.0.0.1",8099),H); threading.Thread(target=a.serve_forever,daemon=True).start()
def tls(port,pem,key,last=False):
    b=http.server.ThreadingHTTPServer(("127.0.0.1",port),H); c=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER); c.load_cert_chain(pem,key); b.socket=c.wrap_socket(b.socket,server_side=True); threading.Thread(target=b.serve_forever,daemon=not last).start()
tls(8444,"/tmp/tc.pem","/tmp/tk.pem"); tls(8443,"/tmp/good.pem","/tmp/good.key",True)
