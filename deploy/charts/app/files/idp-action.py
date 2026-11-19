import json
import logging
import os
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path


MAX_BODY = 5 * 1024 * 1024


def text(value):
    return value.strip() if isinstance(value, str) else ""


def mapping(value):
    return value if isinstance(value, dict) else {}


def prefill_profile(response, provider_id):
    info = mapping(response.get("idpInformation"))
    if not provider_id or info.get("idpId") != provider_id:
        return False

    raw = mapping(info.get("rawInformation"))
    raw = mapping(raw.get("User")) or raw
    login = text(raw.get("login")) or text(info.get("userName")) or text(info.get("username"))
    name = text(raw.get("name"))
    parts = (name or login).split(maxsplit=1)
    if not parts:
        return False

    names = {
        "givenName": parts[0],
        "familyName": parts[-1] if len(parts) > 1 else (login or parts[0]),
        "displayName": name or login,
        "nickName": login,
    }
    new_user = mapping(response.get("createUser")).get("human")
    legacy_user = response.get("addHumanUser")
    changed = False
    for user in (new_user, legacy_user):
        if not isinstance(user, dict):
            continue
        profile = mapping(user.get("profile"))
        user["profile"] = profile
        for key, value in names.items():
            if value and not text(profile.get(key)):
                profile[key] = value[:200]
                changed = True
    return changed


def github_provider_id():
    path = os.environ.get("GITHUB_IDP_ID_FILE")
    if path:
        return Path(path).read_text(encoding="utf-8").strip()
    return os.environ.get("GITHUB_IDP_ID", "")


class Handler(BaseHTTPRequestHandler):
    def send_json(self, code, body):
        data = json.dumps(body).encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        if self.path == "/health":
            self.send_json(200, {"status": "ok"})
        else:
            self.send_error(404)

    def do_POST(self):
        if self.path != "/call":
            self.send_error(404)
            return

        try:
            length = int(self.headers.get("Content-Length", "0"))
            if not 0 < length <= MAX_BODY:
                raise ValueError("invalid body length")
            payload = json.loads(self.rfile.read(length))
            response = payload["response"]
            changed = prefill_profile(response, github_provider_id())
        except (ValueError, KeyError, TypeError, AttributeError):
            self.send_error(400, "Invalid action payload")
            return
        except OSError:
            self.send_error(503, "GitHub provider configuration unavailable")
            return

        logging.info("GitHub registration profile filled=%s", changed)
        self.send_json(200, response)


if __name__ == "__main__":
    logging.basicConfig(level=logging.INFO)
    port = int(os.environ.get("PORT", "8090"))
    ThreadingHTTPServer(("0.0.0.0", port), Handler).serve_forever()
