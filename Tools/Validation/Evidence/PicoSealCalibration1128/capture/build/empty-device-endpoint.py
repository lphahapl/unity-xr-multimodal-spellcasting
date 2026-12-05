"""Device-free local build endpoint. Answers only version/empty device list, rejects other requests."""
import socketserver, sys
class ReadOnly(socketserver.BaseRequestHandler):
    def handle(self):
        try:
            data = self.request.recv(4)
            if not data: return
            size = int(data,16)
            command=self.request.recv(size).decode("ascii")
            print(command,flush=True)
            if command=="host:version": self.request.sendall(b"OKAY00040029")
            elif command.startswith(("host:devices","host:track-devices")): self.request.sendall(b"OKAY0000")
            else: self.request.sendall(b"FAIL0013No attached devices")
        except (OSError, ValueError): pass
class Server(socketserver.ThreadingTCPServer): allow_reuse_address=True
with Server(("127.0.0.1",int(sys.argv[1]) if len(sys.argv)>1 else 38467),ReadOnly) as s:
    print("ready",flush=True)
    s.serve_forever()

