"""Stands in for an AI server that speaks the OpenAI chat format. The last question is kept in /data/asked.json."""
import json
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

ANSWER = {
    "persona": {"emoji": "\U0001f56f\ufe0f", "title": "Keeper of the Last Lantern", "text": "You never leave a story before the lights go out."},
    "headlines": {"series": "Five worlds you kept coming back to", "nonsense": "is ignored"},
    "slides": [
        {"emoji": "\U0001f3c6", "title": "The Golden Remote", "text": "Awarded for finishing one more chapter when you had promised to sleep."},
        {"emoji": "\U0001f52e", "title": "Next year", "text": "A diner, a ferry and far too much coffee. <img src=x onerror=alert(1)>"},
    ],
    "theme": {"name": "Lantern light", "accent": "#ffb454", "accent2": "#e0507a", "background": "#1b1030", "text": "#fff6e9", "effect": "stars", "font": "serif"},
    "closing": "Leave a light on for next year.",
}


class Handler(BaseHTTPRequestHandler):
    def reply(self, status, body):
        data = json.dumps(body).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def allowed(self):
        if self.headers.get("Authorization") == "Bearer e2e-key":
            return True
        self.reply(401, {"error": {"message": "bad key " + str(self.headers.get("Authorization"))}})
        return False

    def do_GET(self):
        if self.allowed():
            self.reply(200, {"data": [{"id": "storyteller"}, {"id": "broken"}]})

    def do_POST(self):
        body = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        if not self.allowed():
            return
        with open("/data/asked.json", "w") as handle:
            json.dump(body, handle)
        text = "Sorry, no idea." if body["model"] == "broken" else "Here you go!\n```json\n" + json.dumps(ANSWER) + "\n```"
        self.reply(200, {"choices": [{"message": {"role": "assistant", "content": text}}]})

    def log_message(self, *args):
        pass


ThreadingHTTPServer(("0.0.0.0", 8000), Handler).serve_forever()
