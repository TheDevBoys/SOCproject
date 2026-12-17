#!/usr/bin/env python3
"""Burndown per sprint, berekend uit GitHub-issues en milestones.

Een sprint is een milestone waarvan de titel met "Sprint" begint en waarvan de
beschrijving een regel "Start: JJJJ-MM-DD" heeft. Het einde staat in de regel
"Einde: JJJJ-MM-DD", of anders in de due date van de milestone.

Per dag (Nederlandse tijd) telt het script:
  open  = issues die aan het einde van die dag in de milestone zaten en nog open waren
  scope = alle issues die aan het einde van die dag in de milestone zaten (open + gesloten)

Story points: heeft minstens één issue in de sprint een waarde in het veld "Size"
op het projectbord (PROJECT_OWNER/PROJECT_NUMBER), dan telt het script punten in
plaats van issues. Een issue zonder Size telt dan als 0 punten. Het bord lezen kan
niet met de standaard GITHUB_TOKEN: daarvoor is PROJECT_TOKEN nodig. Zonder dat
token, of zonder Size-waarden, telt het script gewoon issues. Size mag een getal zijn
of een maat; maten worden omgerekend met SIZE_POINTS (XS=1, S=2, M=3, L=5, XL=8).

Dagen van vóór de overstap naar GitHub kunnen uit seed/<sprint>.csv komen
(kolommen datum,open,scope). Werk dat toen al klaar was, telt daarna mee in de scope.
Een sprint met zo'n seed telt altijd issues, want de seed telt kaarten.

  python burndown.py chart   schrijft per sprint een PNG en CSV naar OUT_DIR
  python burndown.py issue   zet de grafiek van de lopende sprint in de burndown-issue
"""
import csv
import datetime as dt
import json
import os
import pathlib
import re
import sys
import urllib.error
import urllib.request
from zoneinfo import ZoneInfo

TZ = ZoneInfo("Europe/Amsterdam")
REPO = os.environ["GITHUB_REPOSITORY"]
TOKEN = os.environ["GITHUB_TOKEN"]
OUT = pathlib.Path(os.environ.get("OUT_DIR", "out"))
SEED = pathlib.Path(__file__).with_name("seed")
PROJECT_TOKEN = os.environ.get("PROJECT_TOKEN", "")
PROJECT_OWNER = os.environ.get("PROJECT_OWNER", REPO.split("/")[0])
PROJECT_NUMBER = int(os.environ.get("PROJECT_NUMBER", "2"))
SIZE_FIELD = os.environ.get("SIZE_FIELD", "Size")
# Maat op het bord -> story points (Fibonacci). Hoofdletters maken niet uit.
SIZE_POINTS = {"XS": 1, "S": 2, "M": 3, "L": 5, "XL": 8}
ISSUE_TITLE = "📉 Burndown van de lopende sprint"
API = f"https://api.github.com/repos/{REPO}/"
MAANDEN = ["jan", "feb", "mrt", "apr", "mei", "jun", "jul", "aug", "sep", "okt", "nov", "dec"]


def call(url, method="GET", body=None):
    req = urllib.request.Request(
        url if url.startswith("http") else API + url, method=method,
        data=None if body is None else json.dumps(body).encode(),
        headers={"Authorization": f"Bearer {TOKEN}", "Accept": "application/vnd.github+json",
                 "X-GitHub-Api-Version": "2022-11-28", "Content-Type": "application/json"})
    with urllib.request.urlopen(req) as r:
        raw = r.read()
        return (json.loads(raw) if raw else None), r.headers.get("Link", "")


def paged(path):
    out, url = [], API + path
    while url:
        data, link = call(url)
        out += data
        m = re.search(r'<([^>]+)>;\s*rel="next"', link)
        url = m.group(1) if m else None
    return out


SIZE_QUERY = """
query($owner: String!, $number: Int!, $field: String!, $after: String) {
  organization(login: $owner) {
    projectV2(number: $number) {
      items(first: 100, after: $after) {
        pageInfo { hasNextPage endCursor }
        nodes {
          content { ... on Issue { number repository { nameWithOwner } } }
          fieldValueByName(name: $field) {
            ... on ProjectV2ItemFieldNumberValue { number }
            ... on ProjectV2ItemFieldSingleSelectValue { name }
            ... on ProjectV2ItemFieldTextValue { text }
          }
        }
      }
    }
  }
}"""


def points():
    """Story points per issuenummer uit het veld Size op het projectbord. Leeg zonder PROJECT_TOKEN."""
    if not PROJECT_TOKEN:
        print("geen PROJECT_TOKEN: de burndown telt issues")
        return {}
    res, after, seen = {}, None, 0
    while True:
        req = urllib.request.Request(
            "https://api.github.com/graphql", method="POST",
            data=json.dumps({"query": SIZE_QUERY, "variables": {
                "owner": PROJECT_OWNER, "number": PROJECT_NUMBER, "field": SIZE_FIELD, "after": after}}).encode(),
            headers={"Authorization": f"Bearer {PROJECT_TOKEN}", "Content-Type": "application/json"})
        try:
            with urllib.request.urlopen(req) as r:
                data = json.loads(r.read())
        except urllib.error.URLError as e:              # bv. 401: token verlopen of ingetrokken
            print("projectbord niet te lezen, de burndown telt issues:", e)
            return {}
        if data.get("errors") or not (data.get("data") or {}).get("organization"):
            print("projectbord niet te lezen, de burndown telt issues:", (data.get("errors") or [{}])[0].get("message"))
            return {}
        items = data["data"]["organization"]["projectV2"]["items"]
        seen += len(items["nodes"])
        for node in items["nodes"]:
            content, value = node.get("content") or {}, node.get("fieldValueByName") or {}
            if (content.get("repository") or {}).get("nameWithOwner") != REPO:
                continue
            pts = size_to_points(value.get("number", value.get("name", value.get("text"))))
            if pts is not None:                          # leeg of onbekend: telt niet mee
                res[content["number"]] = pts
        if not items["pageInfo"]["hasNextPage"]:
            print(f"projectbord gelezen: {seen} kaarten, {len(res)} issues met een {SIZE_FIELD}")
            return res
        after = items["pageInfo"]["endCursor"]


def size_to_points(raw):
    """Waarde van het veld Size naar punten: een maat (XS..XL) of een getal. None als het geen van beide is."""
    if raw is None:
        return None
    text = str(raw).strip()
    if text.upper() in SIZE_POINTS:
        return float(SIZE_POINTS[text.upper()])
    try:
        return float(text.replace(",", "."))
    except ValueError:
        return None


def getal(x):
    return f"{x:g}" if isinstance(x, float) else str(x)


def ts(s):
    return dt.datetime.fromisoformat(s.replace("Z", "+00:00"))


def dag(d):
    return f"{d.day} {MAANDEN[d.month - 1]}"


def sprints():
    res = []
    for m in paged("milestones?state=all&per_page=100"):
        desc = m.get("description") or ""
        start = re.search(r"Start:\s*(\d{4}-\d{2}-\d{2})", desc)
        einde = re.search(r"Einde:\s*(\d{4}-\d{2}-\d{2})", desc)
        if not m["title"].lower().startswith("sprint") or not start:
            continue
        if einde:
            end = dt.date.fromisoformat(einde.group(1))
        elif m.get("due_on"):
            end = ts(m["due_on"]).date()
        else:
            continue
        res.append({"title": m["title"], "number": m["number"], "url": m["html_url"],
                    "start": dt.date.fromisoformat(start.group(1)), "end": end,
                    "slug": re.sub(r"[^a-z0-9]+", "-", m["title"].lower()).strip("-")})
    return sorted(res, key=lambda s: s["start"])


def history():
    """Per issue: aanmaaktijd, wijzigingen in milestone en in open/dicht."""
    issues = {i["number"]: i for i in paged("issues?state=all&per_page=100") if "pull_request" not in i}
    hist = {n: {"created": ts(i["created_at"]), "ms": [], "open": []} for n, i in issues.items()}
    for e in paged("issues/events?per_page=100"):
        n = (e.get("issue") or {}).get("number")
        if n not in hist:
            continue
        t = ts(e["created_at"])
        if e["event"] in ("milestoned", "demilestoned"):
            hist[n]["ms"].append((t, e["milestone"]["title"], e["event"] == "milestoned"))
        elif e["event"] in ("closed", "reopened"):
            hist[n]["open"].append((t, e["event"] == "reopened"))
    for n, i in issues.items():
        h = hist[n]
        cur = (i.get("milestone") or {}).get("title")
        if cur and not any(title == cur for _, title, _ in h["ms"]):
            h["ms"].append((h["created"], cur, True))      # aangemaakt met milestone
        if i["state"] == "closed" and not h["open"]:
            h["open"].append((ts(i["closed_at"]), False))
        h["ms"].sort(key=lambda x: x[0])
        h["open"].sort(key=lambda x: x[0])
    return hist


def counts(hist, title, moment, weight=None):
    """Open en scope op een moment; met weight (punten per issue) telt elk issue zijn punten."""
    open_, scope = 0, 0
    for n, h in hist.items():
        if h["created"] > moment:
            continue
        inside = False
        for t, tt, on in h["ms"]:
            if t > moment:
                break
            if tt == title:
                inside = on
            elif on:
                inside = False          # naar een andere milestone verplaatst
        if not inside:
            continue
        is_open = True
        for t, val in h["open"]:
            if t > moment:
                break
            is_open = val
        w = 1 if weight is None else weight.get(n, 0)
        scope += w
        open_ += w if is_open else 0
    return open_, scope


def sprint_weight(sp, hist, pts):
    """Punten per issue als deze sprint story points gebruikt, anders None (issues tellen)."""
    if not pts or read_seed(sp["slug"]):
        return None
    inside = {n for n, h in hist.items() if h["ms"] and h["ms"][-1][1] == sp["title"] and h["ms"][-1][2]}
    return pts if any(n in pts for n in inside) else None


def read_seed(slug):
    f = SEED / f"{slug}.csv"
    if not f.exists():
        return {}
    with f.open(encoding="utf-8") as fh:
        return {dt.date.fromisoformat(r["datum"]): (int(r["open"]), int(r["scope"])) for r in csv.DictReader(fh)}


def series(sp, hist, now, weight=None):
    today = now.astimezone(TZ).date()
    seed = read_seed(sp["slug"])
    last_seed = max(seed) if seed else None
    carry = 0
    if last_seed:
        eod = dt.datetime.combine(last_seed, dt.time(23, 59, 59), TZ)
        gh_open, gh_scope = counts(hist, sp["title"], eod)
        carry = (seed[last_seed][1] - seed[last_seed][0]) - (gh_scope - gh_open)
    rows, d = [], sp["start"]
    while d <= min(today, sp["end"]):
        if last_seed and d <= last_seed and d in seed:
            o, s = seed[d]
            src = "trello"
        else:
            moment = now if d == today else dt.datetime.combine(d, dt.time(23, 59, 59), TZ)
            o, s = counts(hist, sp["title"], moment, weight)
            s += carry
            src = "github"
        rows.append({"datum": d, "open": o, "scope": s, "bron": src})
        d += dt.timedelta(days=1)
    if rows:
        total = (sp["end"] - sp["start"]).days + 1        # aantal sprintdagen
        start_open = rows[0]["open"]
        for r in rows:                                     # ideaal aan het einde van die dag
            r["ideaal"] = round(start_open * (1 - ((r["datum"] - sp["start"]).days + 1) / total), 1)
    return rows, last_seed


def draw(sp, rows, last_seed, now, unit="issues"):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt
    import matplotlib.dates as mdates

    blue, gray, light, ink = "#257de0", "#666666", "#b8b8b8", "#191919"
    plt.rcParams.update({"font.family": "DejaVu Sans", "font.size": 10, "axes.edgecolor": "#cccccc",
                         "axes.labelcolor": gray, "xtick.color": gray, "ytick.color": gray})
    fig, ax = plt.subplots(figsize=(8, 4.5), dpi=150)
    today = now.date()
    x = [dt.datetime.combine(r["datum"], dt.time()) for r in rows]
    o = [r["open"] for r in rows]
    s = [r["scope"] for r in rows]
    # laatste stap doortrekken: tot nu (vandaag) of tot het einde van de dag
    tail = now.replace(tzinfo=None) if rows[-1]["datum"] == today else x[-1] + dt.timedelta(days=1)
    x, o, s = x + [tail], o + [o[-1]], s + [s[-1]]
    ax.plot([sp["start"], sp["end"] + dt.timedelta(days=1)], [o[0], 0], color=gray, lw=1.5, ls=(0, (4, 3)), zorder=2)
    ax.step(x, s, where="post", color=light, lw=1.5, zorder=2)
    ax.step(x, o, where="post", color=blue, lw=2.2, zorder=3)
    ax.plot(x[-1], o[-1], "o", color=blue, ms=6, markeredgecolor="white", markeredgewidth=1.5, zorder=4)
    ax.set_xlim(sp["start"] - dt.timedelta(hours=12), sp["end"] + dt.timedelta(days=3.5))
    ax.set_ylim(0, max(s + [o[0]]) * 1.2 + 1)
    ticks = [sp["start"] + dt.timedelta(days=i) for i in range(0, (sp["end"] - sp["start"]).days + 1, 2)]
    if ticks[-1] != sp["end"]:
        ticks.append(sp["end"])
    ax.set_xticks(ticks)
    ax.xaxis.set_major_formatter(mdates.DateFormatter("%d-%m"))
    ax.grid(axis="y", color="#ececec", lw=0.8)
    ax.set_axisbelow(True)
    for side in ("top", "right"):
        ax.spines[side].set_visible(False)
    ax.set_ylabel("Story points nog open" if unit == "punten" else "Issues nog open")
    off = dt.timedelta(hours=4)
    ax.text(x[-1] + off, o[-1], f" Open: {getal(o[-1])}", color=ink, va="center", fontsize=9)
    ax.text(x[-1] + off, s[-1] + max(s) * 0.04, f" Scope: {getal(s[-1])}", color=gray, va="center", fontsize=9)
    ax.text(sp["end"] + dt.timedelta(days=1) + off, max(s) * 0.02, " Ideaal", color=gray, va="bottom", fontsize=9)
    if last_seed and sp["start"] <= last_seed < sp["end"]:
        ax.axvline(last_seed + dt.timedelta(days=1), color=light, lw=0.8, ls=":")
        ax.text(last_seed + dt.timedelta(days=1, hours=4), ax.get_ylim()[1] * 0.97, "overstap naar GitHub",
                color=gray, fontsize=8, va="top")
    klaar = s[-1] - o[-1]
    af = today >= sp["end"]
    title = (f"{sp['title']}: {getal(o[-1])} van de {getal(s[-1])} {unit} open aan het einde" if af
             else f"{sp['title']}: {getal(o[-1])} van de {getal(s[-1])} {unit} nog open")
    sub = (f"{dag(sp['start'])} – {dag(sp['end'])} {sp['end'].year} · stand {dag(min(today, sp['end']))}"
           f" · {getal(klaar)} klaar")
    fig.text(0.075, 0.95, title, fontsize=12.5, fontweight="bold", color=ink)
    fig.text(0.075, 0.905, sub, fontsize=9, color=gray)
    bron = f"Bron: GitHub-issues in milestone '{sp['title']}'"
    if unit == "punten":
        bron += f", story points uit het veld '{SIZE_FIELD}' op het projectbord"
    if last_seed:
        bron += f"; t/m {dag(last_seed)} uit de Trello-geschiedenis (kaarten)"
    fig.text(0.075, 0.015, bron + ".", fontsize=7, color=gray)
    plt.subplots_adjust(left=0.075, right=0.97, top=0.84, bottom=0.13)
    OUT.mkdir(parents=True, exist_ok=True)
    fig.savefig(OUT / f"{sp['slug']}.png")
    plt.close(fig)


def current(sps, today):
    started = [s for s in sps if s["start"] <= today]
    running = [s for s in started if today <= s["end"]]
    return (running or started or [None])[-1]


def cmd_chart():
    now = dt.datetime.now(TZ)
    sps = sprints()
    hist = history()
    pts = points()
    summary = []
    for sp in sps:
        if sp["start"] > now.date():
            continue
        weight = sprint_weight(sp, hist, pts)
        unit = "issues" if weight is None else "punten"
        rows, last_seed = series(sp, hist, now, weight)
        if not rows:
            continue
        draw(sp, rows, last_seed, now, unit)
        with (OUT / f"{sp['slug']}.csv").open("w", newline="", encoding="utf-8") as fh:
            w = csv.DictWriter(fh, fieldnames=["datum", "open", "scope", "ideaal", "bron"])
            w.writeheader()
            w.writerows(rows)
        last = rows[-1]
        summary.append({"title": sp["title"], "slug": sp["slug"], "url": sp["url"], "start": str(sp["start"]),
                        "end": str(sp["end"]), "open": last["open"], "scope": last["scope"], "ideaal": last["ideaal"],
                        "eenheid": unit})
        print(f"{sp['title']}: {getal(last['open'])} {unit} open, scope {getal(last['scope'])}, ideaal {last['ideaal']}")
    cur = current(sps, now.date())
    (OUT / "summary.json").write_text(json.dumps({"current": cur and cur["slug"], "sprints": summary,
                                                  "generated": now.isoformat(timespec="minutes")}, indent=1))


def cmd_issue():
    data = json.loads((OUT / "summary.json").read_text())
    if not data["current"]:
        print("geen sprint gestart")
        return
    sp = next(s for s in data["sprints"] if s["slug"] == data["current"])
    stamp = data["generated"][:16].replace(":", "").replace("-", "").replace("T", "")
    img = f"https://raw.githubusercontent.com/{REPO}/burndown/{sp['slug']}.png?v={stamp}"
    when = dt.datetime.fromisoformat(data["generated"])
    unit = sp.get("eenheid", "issues")
    if unit == "punten":
        uitleg = [
            f"- **Open** = story points van de issues in de milestone [{sp['title']}]({sp['url']}) "
            "die nog niet gesloten zijn.",
            f"- De punten komen uit het veld **{SIZE_FIELD}** op het projectbord. Een issue zonder {SIZE_FIELD} telt als 0.",
            "- **Scope** (grijs) = alle punten in de milestone, open en gesloten. Stijgt hij, dan is er werk bijgekomen.",
            "- **Ideaal** (stippellijn) = van het aantal open punten op de eerste dag naar 0 op de laatste dag.",
        ]
    else:
        uitleg = [
            f"- **Open** = issues in de milestone [{sp['title']}]({sp['url']}) die nog niet gesloten zijn.",
            "- **Scope** (grijs) = alle issues in de milestone, open en gesloten. Stijgt hij, dan is er werk bijgekomen.",
            "- **Ideaal** (stippellijn) = van het aantal open issues op de eerste dag naar 0 op de laatste dag.",
        ]
    lines = [
        f"## 📉 Burndown {sp['title']}", "",
        f"![Burndown {sp['title']}]({img})", "",
        f"**Stand {dag(when.date())} {when:%H:%M}:** {getal(sp['open'])} van de {getal(sp['scope'])} {unit} open, "
        f"{getal(sp['scope'] - sp['open'])} klaar. Volgens de ideale lijn zouden er nu {sp['ideaal']:.0f} open zijn.", "",
        *uitleg,
        "- Een issue telt als klaar zodra hij gesloten is (via een PR met `Closes #nummer`, of met de hand).",
    ]
    older = [s for s in data["sprints"] if s["slug"] != sp["slug"]]
    if older:
        lines += ["", "### Eerdere sprints", "", "| Sprint | Periode | Open aan het einde | Grafiek |", "|---|---|---|---|"]
        for s in older:
            lines.append(f"| {s['title']} | {s['start']} – {s['end']} | {getal(s['open'])} van {getal(s['scope'])} "
                         f"{s.get('eenheid', 'issues')} | "
                         f"[grafiek](https://github.com/{REPO}/blob/burndown/{s['slug']}.png) |")
    run = f"https://github.com/{REPO}/actions/workflows/burndown.yml"
    lines += ["", f"_Elke avond en bij elke wijziging aan een issue bijgewerkt door de workflow [Burndown]({run}). "
                  "Niet sluiten en niet met de hand aanpassen._"]
    body = "\n".join(lines)
    found = [i for i in paged("issues?state=open&per_page=100") if i["title"] == ISSUE_TITLE and "pull_request" not in i]
    if found:
        call(f"issues/{found[0]['number']}", "PATCH", {"body": body})
        print("issue bijgewerkt:", found[0]["number"])
    else:
        res, _ = call("issues", "POST", {"title": ISSUE_TITLE, "body": body})
        print("issue aangemaakt:", res["number"])


if __name__ == "__main__":
    {"chart": cmd_chart, "issue": cmd_issue}[sys.argv[1] if len(sys.argv) > 1 else "chart"]()
