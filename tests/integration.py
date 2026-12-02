"""Проверка настоящего HTTP API с отдельной временной SQLite-базой.
Запуск из корня: python3 tests/integration.py (предварительно dotnet build).
Внешние Python-пакеты не нужны.
"""
import http.cookiejar
import json
import os
from pathlib import Path
import socket
import subprocess
import tempfile
import time
import urllib.error
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
DLL = ROOT / "src/Campus.Api/bin/Debug/net10.0/Campus.Api.dll"
checks = 0


def check(condition, message):
    global checks
    assert condition, message
    checks += 1


class Client:
    def __init__(self, base):
        self.base = base
        self.cookies = http.cookiejar.CookieJar()
        self.http = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(self.cookies))

    def request(self, method, path, data=None, expected=200, client_header=True, origin=None):
        headers = {"Content-Type": "application/json"}
        if client_header:
            headers["X-MTO-Client"] = "1"
        if origin:
            headers["Origin"] = origin
        request = urllib.request.Request(self.base + path, method=method, headers=headers,
                                         data=json.dumps(data).encode() if data is not None else None)
        try:
            response = self.http.open(request, timeout=10)
        except urllib.error.HTTPError as error:
            response = error
        body = response.read()
        check(response.status == expected, f"{method} {path}: {response.status}, expected {expected}: {body[:500]!r}")
        if not body:
            return None
        if "application/json" in response.headers.get("Content-Type", ""):
            return json.loads(body)
        return body.decode()

    def login(self, role="admin", password="admin123"):
        self.request("POST", "/api/login", {"role": role, "password": password})


def main():
    if not DLL.exists():
        raise SystemExit("Сначала выполните dotnet build Campus.sln")
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = sock.getsockname()[1]
    base = f"http://127.0.0.1:{port}"
    with tempfile.TemporaryDirectory(prefix="campus-tests-") as temp:
        env = dict(os.environ, MTO_DATA_DIR=temp, MTO_EMPTY="0")
        env.pop("MTO_ADMIN_PASSWORD", None)
        env.pop("MTO_VIEWER_PASSWORD", None)
        log = open(Path(temp) / "server.log", "w+")
        server = None

        def start():
            nonlocal server
            server = subprocess.Popen(["dotnet", str(DLL), "--urls", base], cwd=ROOT / "src/Campus.Api",
                                      env=env, stdout=log, stderr=subprocess.STDOUT)
            deadline = time.monotonic() + 30
            while time.monotonic() < deadline:
                try:
                    with urllib.request.urlopen(base + "/api/session", timeout=1):
                        return
                except (OSError, urllib.error.URLError):
                    if server.poll() is not None:
                        break
                    time.sleep(0.1)
            raise RuntimeError("Сервер не запустился")

        def stop():
            if server and server.poll() is None:
                server.terminate()
                server.wait(timeout=10)

        try:
            start()
            anonymous, viewer, admin = Client(base), Client(base), Client(base)
            anonymous.request("GET", "/api/state", expected=401)
            check("Добро пожаловать" in anonymous.request("GET", "/login"), "Страница входа")
            check(len(anonymous.request("GET", "/_content/Campus.Front/styles.css")) > 10000, "CSS не должен быть пустым")
            check(len(anonymous.request("GET", "/_framework/blazor.web.js")) > 10000, "Клиент Blazor должен загружаться")
            viewer.login("viewer", "viewer123")
            viewer.request("POST", "/api/people", {}, expected=403)
            viewer.request("PUT", "/api/people/00000000-0000-0000-0000-000000000001", {}, expected=403)
            viewer.request("DELETE", "/api/rooms/00000000-0000-0000-0000-000000000001", expected=403)
            admin.request("POST", "/api/login", {"role": "admin", "password": "wrong"}, expected=401)
            admin.login()
            original = admin.request("GET", "/api/state")
            check(len(original["rooms"]) == 6 and len(original["resources"]) == 17, "Демонстрационные записи")
            admin.request("POST", "/api/people", {}, expected=400)
            person = {"name": "Тестовый сотрудник", "position": "Инженер", "phone": "+7 999 000-00-00"}
            pid = admin.request("POST", "/api/people", person, expected=201)["id"]
            person["name"] = "Тестовый инженер"
            admin.request("PUT", f"/api/people/{pid}", person)
            check(admin.request("GET", f"/api/people/{pid}")["name"] == person["name"], "Обновление сотрудника")
            room = {"number": "Т-100", "building": "Тестовый корпус", "type": "lab", "capacity": 20, "area": 42.5, "personId": pid}
            rid = admin.request("POST", "/api/rooms", room, expected=201)["id"]
            admin.request("POST", "/api/rooms", room, expected=400)
            admin.request("POST", "/api/rooms", dict(room, number="Т-200", capacity=0), expected=400)
            admin.request("POST", "/api/rooms", dict(room, number="Т-200", personId="00000000-0000-0000-0000-000000000001"), expected=400)
            resource = {"name": "Тестовый компьютер", "inventory": "TEST-001", "category": "equipment", "condition": "working", "commissioned": "2026-01-20", "roomId": rid, "model": "Test PC", "serial": "SN-001"}
            eid = admin.request("POST", "/api/resources", resource, expected=201)["id"]
            admin.request("POST", "/api/resources", resource, expected=400)
            admin.request("POST", "/api/resources", dict(resource, inventory="TEST-BAD", commissioned="2026-02-30"), expected=400)
            admin.request("POST", "/api/resources", dict(resource, inventory="TEST-BAD", condition="unknown"), expected=400)
            furniture = dict(resource, category="furniture", name="Тестовый стол", inventory="TEST-002", material="Дерево", dimensions="100 × 60 × 75 см")
            fid = admin.request("POST", "/api/resources", furniture, expected=201)["id"]
            software = {"name": "Тестовое ПО", "version": "1.0", "license": "free", "expires": "", "equipmentIds": [eid]}
            sid = admin.request("POST", "/api/software", software, expected=201)["id"]
            check(admin.request("GET", f"/api/software/{sid}")["equipmentIds"] == [eid], "Связь ПО с оборудованием")
            admin.request("PUT", f"/api/software/{sid}", dict(software, equipmentIds=[fid]), expected=400)
            check(admin.request("GET", f"/api/software/{sid}")["equipmentIds"] == [eid], "Откат невалидной установки")
            admin.request("POST", "/api/software", dict(software, equipmentIds=[eid, eid]), expected=400)
            moved = dict(resource, roomId=original["rooms"][0]["id"], condition="repair")
            admin.request("PUT", f"/api/resources/{eid}", moved)
            actual = admin.request("GET", f"/api/resources/{eid}")
            check(actual["roomId"] == moved["roomId"] and actual["condition"] == "repair", "Перемещение и состояние")
            admin.request("PUT", f"/api/resources/{eid}", dict(furniture, inventory="TEST-001"), expected=400)
            admin.request("DELETE", f"/api/people/{pid}", expected=400)
            admin.request("DELETE", f"/api/rooms/{rid}", expected=400)
            admin.request("POST", "/api/people", person, expected=403, client_header=False)
            admin.request("POST", "/api/people", person, expected=403, origin="https://example.org")
            admin.request("DELETE", f"/api/resources/{eid}", expected=204)
            check(admin.request("GET", f"/api/software/{sid}")["equipmentIds"] == [], "Каскадное удаление установки")
            admin.request("DELETE", f"/api/resources/{fid}", expected=204)
            admin.request("DELETE", f"/api/software/{sid}", expected=204)
            admin.request("DELETE", f"/api/rooms/{rid}", expected=204)
            admin.request("DELETE", f"/api/people/{pid}", expected=204)
            check(len(admin.request("GET", "/api/events")) > 10, "Журнал изменений")
            keep = admin.request("POST", "/api/people", person, expected=201)["id"]
            stop()
            start()
            admin.request("GET", "/api/state", expected=401)
            admin.login()
            check(admin.request("GET", f"/api/people/{keep}")["name"] == person["name"], "Сохранение после перезапуска")
            check(len(admin.request("GET", "/api/rooms")) == 6, "Нет повторного заполнения демоданных")
            old_cookie = next(c.value for c in admin.cookies if c.name == "Campus.Session")
            admin.request("POST", "/api/logout", {})
            replay = urllib.request.Request(base + "/api/state", headers={"Cookie": "Campus.Session=" + old_cookie})
            try:
                urllib.request.urlopen(replay)
                raise AssertionError("Отозванная сессия всё ещё работает")
            except urllib.error.HTTPError as error:
                check(error.code == 401, "Сессия отозвана после выхода")
            print(f"Успешно: {checks} проверок API, прав доступа и сохранения SQLite.")
        except Exception:
            log.flush(); log.seek(0)
            print(log.read()[-6000:])
            raise
        finally:
            stop(); log.close()


if __name__ == "__main__":
    main()
