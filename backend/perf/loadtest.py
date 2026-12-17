#!/usr/bin/env python3
"""Performancetest (#92): 50 analisten tegelijk op een database met 200.000 alerts.

Eisen uit D2: gewone acties binnen 2 seconden, zoeken binnen 3 seconden (95e percentiel).
Alleen de standaardbibliotheek van Python, dus niets te installeren. Uitleg: backend/perf/README.md

  python backend/perf/loadtest.py --password <wachtwoord> [--users 50] [--minutes 5]

Elke gebruiker is een thread die steeds een actie kiest zoals een analist dat doet, met denktijd
ertussen: alertqueue openen, alert openen, zichzelf aan een alert toewijzen, caselijst en case
openen, globaal zoeken en zoeken in de alertqueue.
"""
import argparse
import json
import random
import statistics
import sys
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
from collections import defaultdict
from datetime import datetime

SEARCH_TERMS = ["ransomware", "powershell", "VPN", "C2 server", "LSASS", "Darktrace", "PERF-12345",
                "impossible travel", "DNS tunneling", "antivirus", "Netskope", "brute force"]
ACTIES = {  # actie -> soort
    "alertlijst": "gewoon", "alert openen": "gewoon", "alert toewijzen": "gewoon", "caselijst": "gewoon",
    "case openen": "gewoon", "case historie": "gewoon", "zoeken": "zoeken", "alerts zoeken": "zoeken",
}
EIS_MS = {"gewoon": 2000, "zoeken": 3000}

results = defaultdict(list)          # actie -> [ms, ...]
failures = defaultdict(int)          # actie -> aantal mislukt
lock = threading.Lock()


class Client:
    def __init__(self, base, session=None):
        self.base, self.session = base, session

    def request(self, method, path, body=None):
        headers = {"Content-Type": "application/json"}
        if self.session:
            # De cookie is Secure; over lokaal http sturen we hem zelf mee.
            headers["Cookie"] = f"soc.session={self.session}"
        req = urllib.request.Request(self.base + path, method=method, headers=headers,
                                     data=None if body is None else json.dumps(body).encode())
        start = time.perf_counter()
        try:
            with urllib.request.urlopen(req, timeout=60) as r:
                raw, status, cookies = r.read(), r.status, r.headers.get_all("Set-Cookie") or []
        except urllib.error.HTTPError as e:
            raw, status, cookies = e.read(), e.code, []
        except (urllib.error.URLError, TimeoutError) as e:
            raw, status, cookies = str(e).encode(), 0, []
        ms = (time.perf_counter() - start) * 1000
        return status, raw, cookies, ms

    def timed(self, actie, method, path, body=None):
        status, raw, _, ms = self.request(method, path, body)
        with lock:
            results[actie].append(ms)
            if status != 200:
                failures[actie] += 1
        try:
            return status, (json.loads(raw) if status == 200 and raw else None)
        except ValueError:
            return status, None


def login(base, email, password):
    status, _, cookies, _ = Client(base).request("POST", "/api/auth/login", {"email": email, "password": password})
    for c in cookies:
        if c.startswith("soc.session="):
            return c.split(";", 1)[0].split("=", 1)[1]
    raise SystemExit(f"Inloggen mislukt voor {email}: HTTP {status}")


def analist(client, user_id, stop_at):
    rnd = random.Random()
    time.sleep(rnd.uniform(0, 3))    # niet iedereen tegelijk beginnen
    while time.time() < stop_at:
        r = rnd.random()
        if r < 0.30:
            page = 1 if rnd.random() < 0.7 else rnd.randint(2, 20)
            flt = rnd.choice(["", "&status=New", "&severity=Critical", "&source=EDR"])
            _, data = client.timed("alertlijst", "GET", f"/api/alerts?page={page}{flt}")
            items = (data or {}).get("items") or []
            if items:
                time.sleep(1)
                alert = rnd.choice(items)
                client.timed("alert openen", "GET", f"/api/alerts/{alert['id']}")
                if rnd.random() < 0.3:
                    client.timed("alert toewijzen", "PATCH", f"/api/alerts/{alert['id']}/assign",
                                 {"assignedUserId": user_id})
        elif r < 0.60:
            _, tickets = client.timed("caselijst", "GET", "/api/tickets")
            if tickets:
                time.sleep(1)
                t = rnd.choice(tickets)
                client.timed("case openen", "GET", f"/api/tickets/{t['id']}")
                client.timed("case historie", "GET", f"/api/tickets/{t['id']}/history")
        elif r < 0.80:
            q = urllib.parse.quote(rnd.choice(SEARCH_TERMS))
            client.timed("zoeken", "GET", f"/api/search?q={q}")
        else:
            q = urllib.parse.quote(rnd.choice(SEARCH_TERMS))
            client.timed("alerts zoeken", "GET", f"/api/alerts?search={q}")
        time.sleep(rnd.uniform(1, 3))  # denktijd van een analist


def p(values, pct):
    if not values:
        return 0.0
    s = sorted(values)
    return s[min(len(s) - 1, int(round(pct / 100 * len(s) + 0.5)) - 1)]


def regel(naam, v):
    return (f"| {naam} | {len(v)} | {statistics.mean(v):.0f} | {p(v, 50):.0f} | {p(v, 95):.0f} | {max(v):.0f} |"
            if v else f"| {naam} | 0 | - | - | - | - |")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--base-url", default="http://localhost:5099")
    ap.add_argument("--password", required=True, help="wachtwoord van de perfNN@soc.example-gebruikers")
    ap.add_argument("--users", type=int, default=50)
    ap.add_argument("--minutes", type=float, default=5)
    ap.add_argument("--login-pause", type=float, default=6.2,
                    help="seconden tussen logins; de API staat 10 logins per minuut per IP toe")
    ap.add_argument("--out", default="perf-resultaat.md")
    a = ap.parse_args()
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")   # Windows-console kent geen ✅

    print(f"Inloggen van {a.users} gebruikers (± {a.users * a.login_pause / 60:.0f} min vanwege de rate limit)...")
    users = []
    for i in range(1, a.users + 1):
        s = login(a.base_url, f"perf{i:02d}@soc.example", a.password)
        c = Client(a.base_url, s)
        status, me = c.timed("_me", "GET", "/api/auth/me")
        if status != 200 or not me:
            raise SystemExit(f"/api/auth/me mislukt voor perf{i:02d}: HTTP {status}")
        users.append((c, me["id"]))
        if i < a.users:
            time.sleep(a.login_pause)
    results.clear()
    failures.clear()

    start = datetime.now()
    stop_at = time.time() + a.minutes * 60
    print(f"Belasting: {a.users} gebruikers tegelijk, {a.minutes:g} minuten...")
    threads = [threading.Thread(target=analist, args=(c, uid, stop_at)) for c, uid in users]
    for t in threads:
        t.start()
    for t in threads:
        t.join()

    per_soort = defaultdict(list)
    for actie, v in results.items():
        per_soort[ACTIES.get(actie, "gewoon")] += v
    totaal = sum(len(v) for v in results.values())
    mislukt = sum(failures.values())

    lines = [f"# Resultaat performancetest {start:%Y-%m-%d %H:%M}", "",
             f"{a.users} gebruikers tegelijk, {a.minutes:g} minuten, {totaal} requests, "
             f"{mislukt} mislukt ({(mislukt / totaal * 100) if totaal else 0:.2f}%).", "",
             "Tijden in milliseconden.", "",
             "| Soort | Aantal | Gemiddeld | Mediaan | p95 | Max |", "|---|---|---|---|---|---|",
             regel("Gewone acties", per_soort["gewoon"]), regel("Zoeken", per_soort["zoeken"]), "",
             "| Actie | Aantal | Gemiddeld | Mediaan | p95 | Max |", "|---|---|---|---|---|---|"]
    lines += [regel(actie, results.get(actie, [])) for actie in ACTIES]
    lines += ["", "| Eis | p95 | Uitkomst |", "|---|---|---|"]
    ok_all = True
    for soort, eis in EIS_MS.items():
        v = p(per_soort[soort], 95)
        ok = bool(per_soort[soort]) and v < eis
        ok_all &= ok
        lines.append(f"| {'Gewone acties' if soort == 'gewoon' else 'Zoeken'} binnen {eis / 1000:g} s | {v:.0f} ms | "
                     f"{'✅ gehaald' if ok else '❌ niet gehaald'} |")
    if failures:
        lines += ["", "Mislukte requests per actie: " + ", ".join(f"{k}: {n}" for k, n in failures.items())]
    report = "\n".join(lines) + "\n"
    with open(a.out, "w", encoding="utf-8") as fh:
        fh.write(report)
    print("\n" + report)
    print(f"Opgeslagen in {a.out}")
    raise SystemExit(0 if ok_all else 1)


if __name__ == "__main__":
    main()
