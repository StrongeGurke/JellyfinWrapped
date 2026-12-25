#!/usr/bin/env python3
"""End-to-end test: a real Jellyfin in Docker with the built plugin, an invented library and a stand-in for an AI.

    python3 tests/e2e/run.py --abi 12    --plugin-dir publish
    python3 tests/e2e/run.py --abi 10.11 --plugin-dir publish-1011

--keep leaves the server running (for tests/e2e/ui.py) and prints how to reach it.
"""
import argparse
import collections
import datetime
import json
import os
import shutil
import subprocess
import tempfile
import time
import urllib.error
import urllib.request
import uuid

import world

HERE = os.path.dirname(os.path.abspath(__file__))
GUID = "8fe080a2-a180-4e08-ba50-9788d8f52a7b"
IMAGES = {"12": "jellyfin/jellyfin:latest", "10.11": "jellyfin/jellyfin:10.11.11"}
PASSWORD = uuid.uuid4().hex


def docker(*args):
    return subprocess.run(["docker", *args], check=True, capture_output=True, text=True).stdout.strip()


class Answer(dict):
    """Jellyfin leaves out what is null."""

    def __missing__(self, key):
        return None


def camel(value):
    """Jellyfin writes the names of typed answers in PascalCase."""
    if isinstance(value, list):
        return [camel(v) for v in value]
    if isinstance(value, dict):
        return Answer({k[:1].lower() + k[1:]: camel(v) for k, v in value.items()})
    return value


class Jellyfin:
    def __init__(self, base):
        self.base, self.token, self.user, self.known = base, None, None, {}

    def raw(self, path, method="GET", body=None, token=True):
        headers = {}
        if token:
            headers["Authorization"] = 'MediaBrowser Client="e2e", Device="e2e", DeviceId="%s", Version="1"' % (self.user or "e2e")
            if self.token:
                headers["Authorization"] += ', Token="%s"' % self.token
        data = None
        if body is not None:
            data, headers["Content-Type"] = json.dumps(body).encode(), "application/json"
        request = urllib.request.Request(self.base + path, data, headers, method=method)
        try:
            with urllib.request.urlopen(request, timeout=120) as response:
                return response.status, response.read()
        except urllib.error.HTTPError as error:
            return error.code, error.read()

    def api(self, path, method="GET", body=None):
        status, data = self.raw(path, method, body)
        if status >= 300:
            raise AssertionError("%s %s -> %s %s" % (method, path, status, data[:300]))
        return json.loads(data) if data else None

    def login(self, name):
        if name not in self.known:
            self.token = self.user = None
            result = self.api("/Users/AuthenticateByName", "POST", {"Username": name, "Pw": PASSWORD})
            self.known[name] = result["AccessToken"], result["User"]["Id"]
        self.token, self.user = self.known[name]
        return self

    def mine(self, path="", method="GET", body=None):
        return camel(self.api("/JellyfinWrapped/Me" + path, method, body))


def wait(what, check, seconds=180):
    end = time.time() + seconds
    while True:
        try:
            value = check()
            if value:
                return value
        except (AssertionError, OSError, KeyError):
            pass
        if time.time() > end:
            raise AssertionError("timed out waiting for " + what)
        time.sleep(1)


def ok(what, condition, detail=""):
    print(("  ok   " if condition else "  FAIL ") + what + ("" if condition else "  " + str(detail)[:600]), flush=True)
    if not condition:
        raise AssertionError(what)


def run(abi, plugin_dir, posters, work, tag, keep):
    data, config, media = (os.path.join(work, x) for x in ("data", "config", "media"))
    plugin = os.path.join(config, "plugins", "JellyfinWrapped_1.0.0")
    for folder in (data, plugin, media):
        os.makedirs(folder, exist_ok=True)
    shutil.copy(os.path.join(plugin_dir, "Jellyfin.Plugin.JellyfinWrapped.dll"), plugin)
    image, me = IMAGES[abi], "%d:%d" % (os.getuid(), os.getgid())
    world.build_library(media, lambda script: docker("run", "--rm", "--user", me, "-v", media + ":/out", "--entrypoint", "sh", image, "-c", script), posters)

    docker("network", "create", tag)
    docker("run", "-d", "--name", tag + "-fake", "--network", tag, "--network-alias", "fake", "--user", me, "-v", data + ":/data",
           "-v", HERE + ":/app:ro", "python:3.12-alpine", "python3", "-I", "/app/fake_ai.py")
    docker("run", "-d", "--name", tag + "-jf", "--network", tag, "-p", "127.0.0.1::8096", "--user", me,
           "-v", config + ":/config", "-v", media + ":/media", "--tmpfs", "/cache:mode=1777", image)
    jf = Jellyfin("http://" + docker("port", tag + "-jf", "8096/tcp").splitlines()[0])

    print("Jellyfin " + abi)
    wait("Jellyfin", lambda: jf.api("/System/Info/Public")["Version"])

    def wizard():
        jf.api("/Startup/Configuration", "POST", {"UICulture": "en-US", "MetadataCountryCode": "US", "PreferredMetadataLanguage": "en"})
        jf.api("/Startup/User")
        jf.api("/Startup/User", "POST", {"Name": "admin", "Password": PASSWORD})
        jf.api("/Startup/Complete", "POST")
        return True

    wait("the setup wizard", wizard)
    wait("the login", lambda: jf.login("admin"))
    for name in ("alice", "bob", "carol"):
        jf.api("/Users/New", "POST", {"Name": name, "Password": PASSWORD})
    ids = {u["Name"]: u["Id"] for u in jf.api("/Users")}

    for name, kind, folder, types in (("Movies", "movies", "movies", ["Movie"]), ("Shows", "tvshows", "shows", ["Series", "Season", "Episode"])):
        jf.api("/Library/VirtualFolders?name=%s&collectionType=%s&refreshLibrary=false" % (name, kind), "POST", {"LibraryOptions": {
            "EnableRealtimeMonitor": False, "PathInfos": [{"Path": "/media/" + folder}],
            "TypeOptions": [{"Type": t, "MetadataFetchers": [], "ImageFetchers": []} for t in types]}})
    jf.api("/Library/Refresh", "POST")

    def items(kind):
        return jf.api("/Items?userId=%s&Recursive=true&IncludeItemTypes=%s&fields=Genres" % (jf.user, kind))["Items"]

    wait("the library", lambda: len(items("Movie")) == len(world.MOVIES) and len([e for e in items("Episode") if e["Name"].startswith("Chapter")]) == len(world.SERIES) * world.EPISODES)
    wait("the genres", lambda: all(i["Genres"] for i in items("Series") + items("Movie")))
    movies = {m["Name"]: m["Id"] for m in items("Movie")}
    episodes = collections.defaultdict(dict)
    for episode in items("Episode"):
        episodes[episode["SeriesName"]][episode["IndexNumber"]] = episode["Id"]

    code, page = jf.raw("/web/index.html", token=False)
    ok("the web page carries the client script", code == 200 and page.count(b"JellyfinWrapped/client.js") == 1, (code, page[-300:]))
    for name in ("client.js", "client.css"):
        ok(name + " is served", jf.raw("/JellyfinWrapped/" + name, token=False)[0] == 200)

    path = "/Plugins/%s/Configuration" % GUID
    settings = jf.api(path)
    ok("personal data needs a login", all(jf.raw("/JellyfinWrapped/" + p, token=False)[0] == 401 for p in ("Me", "Me/Wrapped?period=all")))
    jf.login("alice")
    ok("admin endpoints are closed to users", jf.raw("/JellyfinWrapped/Admin/Status")[0] == 403 and jf.raw("/JellyfinWrapped/Admin/Ai/Test", "POST", {})[0] == 403)
    ok("plugin settings are closed to users", jf.raw(path)[0] == 403)
    ok("a new user has no periods yet", jf.mine()["periods"] == [])
    jf.login("admin")

    def configure(**values):
        user = jf.token, jf.user
        jf.login("admin")
        settings.update(values)
        jf.api(path, "POST", settings)
        jf.token, jf.user = user

    def status():
        return jf.api("/JellyfinWrapped/Admin/Status")

    # History from the time before the plugin.
    today = datetime.date.today()
    year = str(today.year)
    rows = world.invent_year([ids[n] for n in ("alice", "bob", "carol", "admin")], episodes, movies, today)
    rows.append((datetime.datetime(today.year, 1, 1, 0, 30), ids["alice"], "e" * 32, "Episode", "Deleted Show - s01e01 - Gone", "Web", 1800))
    rows.append((datetime.datetime(today.year, 1, 1, 3, 0), ids["alice"], "d" * 32, "Movie", "Too short", "Web", 20))
    rows.append((datetime.datetime(today.year, 1, 1, 3, 0), "c" * 32, "d" * 32, "Movie", "Somebody else", "Web", 2000))
    # Files that were moved to another folder: Jellyfin gave them new ids, only the names are the same.
    some_series = next(iter(episodes))
    rows.append((datetime.datetime(today.year - 3, 3, 1, 20, 0), ids["admin"], "a" * 32, "Movie", "Neon Harvest", "Web", 3000))
    rows.append((datetime.datetime(today.year - 3, 3, 2, 20, 0), ids["admin"], movies["Neon Harvest"], "Movie", "Neon Harvest", "Web", 3000))
    rows.append((datetime.datetime(today.year - 3, 3, 3, 20, 0), ids["admin"], "b" * 32, "Episode", some_series + " - s01e01 - Old name", "Web", 1800))
    world.write_reporting(os.path.join(config, "data", "playback_reporting.db"), rows)
    # Bulk marking of a series does not count as watching, a single film does.
    jf.api("/UserPlayedItems/%s?userId=%s&datePlayed=%s" % (movies["Neon Harvest"], ids["alice"], "2020-05-05T20:00:00Z"), "POST")
    result = camel(jf.api("/JellyfinWrapped/Admin/Import", "POST"))
    ok("the history is imported", result == {"playbackReporting": len(rows) - 1, "library": 1}, (result, len(rows)))
    result = camel(jf.api("/JellyfinWrapped/Admin/Import", "POST"))
    ok("importing again adds nothing twice", result == {"playbackReporting": 0, "library": 0}, result)
    state = status()
    ok("the settings page sees the totals", state["plays"] == len(rows) and state["viewers"] == 4 and state["playbackReporting"], {k: state[k] for k in ("plays", "viewers")})

    def expected(name, kind=None, when=year):
        return [r for r in rows if r[1] == ids[name] and str(r[0].year) == when and r[6] >= 60 and (kind is None or r[3] == kind)]

    configure(OpenFrom="01-01", IncludeMusic=True)
    jf.login("alice")

    def review(period=year, scope="me"):
        return jf.mine("/Wrapped?period=%s&zone=UTC&scope=%s" % (period, scope))

    stats = review()["stats"]
    ok("the total time is right", stats["seconds"] == sum(r[6] for r in expected("alice")), (stats["seconds"], sum(r[6] for r in expected("alice"))))
    count = collections.Counter()
    for r in expected("alice", "Episode"):
        count[r[4].split(" - ")[0]] += r[6]
    best = [name for name, _ in count.most_common(3)]
    ok("the top series are right", [t["title"] for t in stats["topSeries"][:3]] == best, (stats["topSeries"][:3], best))
    ok("a deleted title still counts", "deleted show" in json.dumps(stats["topSeries"]).lower(), stats["topSeries"])
    ok("music is counted", stats["topArtists"] and stats["topArtists"][0]["title"] == "The Velvet Static", stats["topArtists"])
    ok("genres, people, persona and badges are there", stats["genres"] and stats["actors"] and stats["directors"] and stats["persona"] and stats["badges"], stats)
    jf.login("admin")
    moved = review(str(today.year - 3))["stats"]
    ok("moved files still have pictures, genres and a year", moved["topSeries"][0]["id"] and moved["topMovies"][0]["year"] and moved["topMovies"][0]["id"] and len(moved["genres"]) > 1, (moved["topSeries"], moved["topMovies"], moved["genres"]))
    ok("and are the same movie as before", len(moved["topMovies"]) == 1 and moved["topMovies"][0]["seconds"] == 6000, moved["topMovies"])
    jf.login("alice")
    ok("the rank among the others is shown", stats["comparison"]["of"] == 4, stats["comparison"])
    ok("the library history is an estimate", review("2020")["stats"]["estimated"] and not stats["estimated"])
    ok("times are shown in the zone of the reader", jf.mine("/Wrapped?period=%s&zone=Asia/Tokyo" % year)["stats"]["hours"] != stats["hours"])

    kinds = [p["kind"] for p in jf.mine()["periods"]]
    ok("years, months and all time can be opened", {"year", "month", "all"} <= set(kinds), kinds)
    ok("nonsense periods are refused", all(jf.raw("/JellyfinWrapped/Me/Wrapped?period=" + p)[0] == 404 for p in ("", "1999", "x", "2026-13", "..%2F")))
    tomorrow = today + datetime.timedelta(days=1)
    if tomorrow.year == today.year:
        configure(OpenFrom=tomorrow.strftime("%m-%d"))
        ok("a year that is not open yet is closed", jf.raw("/JellyfinWrapped/Me/Wrapped?period=" + year)[0] == 404 and jf.mine()["periods"][0]["opens"] == str(tomorrow))
        ok("and nothing of it leaks to the AI prompt", jf.raw("/JellyfinWrapped/Me/Ai/Prompt", "POST", {"period": year})[0] == 404)
        jf.login("admin")
        ok("administrators may look ahead", review()["stats"]["seconds"] > 0)
        jf.login("alice")
    configure(OpenFrom=today.strftime("%m-%d"), AllowMonthly=False, AllowAllTime=False)
    me = jf.mine()
    first_day = (today.month, today.day) == (1, 1)   # then the year counts as always open and is announced in December
    ok("it is announced on the opening day", me["announce"] == (None if first_day else year), me["announce"])
    jf.mine("/Seen", "POST", {"period": year})
    ok("but only once", jf.mine()["announce"] is None)
    ok("months and all time can be turned off", {p["kind"] for p in me["periods"]} == {"year"} and jf.raw("/JellyfinWrapped/Me/Wrapped?period=all")[0] == 404)
    configure(OpenFrom="01-01", AllowMonthly=True, AllowAllTime=True, ExcludedGenres="Fantasy")
    ok("genres can be left out", all(g["name"] != "Fantasy" for g in review()["stats"]["genres"]))
    configure(ExcludedGenres="", ExcludedUsers=ids["alice"])
    ok("users can be left out", jf.mine() == {"enabled": False} and jf.raw("/JellyfinWrapped/Me/Wrapped?period=" + year)[0] == 404)
    libraries = {f["name"]: f["id"] for f in jf.login("admin").api("/JellyfinWrapped/Admin/Status")["libraries"]}
    jf.login("alice")
    configure(ExcludedUsers="", ExcludedLibraries=libraries["Movies"])
    ok("libraries can be left out", review()["stats"]["movies"] == 0, review()["stats"]["topMovies"])
    configure(ExcludedLibraries="")

    # What users decide for themselves.
    top = review()["stats"]["topSeries"][0]
    jf.mine("/Preferences", "POST", {"theme": "neon", "font": "serif", "accent": "#ff0000", "topCount": 10, "slides": ["intro", "summary"], "hidden": [{"key": top["key"], "title": top["title"]}]})
    me = jf.mine()
    ok("users keep their own look", (me["look"]["theme"], me["look"]["font"], me["look"]["accent"], me["look"]["slides"]) == ("neon", "serif", "#ff0000", ["intro", "summary"]), me["look"])
    ok("a hidden title is gone everywhere", top["title"] not in json.dumps(review()["stats"]), top)
    jf.mine("/Preferences", "POST", {"theme": "<script>", "font": "x", "accent": "red;}", "topCount": 9999, "slideSeconds": 1, "slides": ["evil"]})
    look = jf.mine()["look"]
    ok("invalid choices fall back to the defaults", (look["theme"], look["font"], look["accent"], look["topCount"], look["slideSeconds"]) == ("aurora", "modern", None, 5, 4) and len(look["slides"]) > 15, look)
    jf.mine("/Preferences", "POST", {"theme": "neon"})
    configure(AllowUserLook=False)
    ok("the server can insist on its look", jf.mine()["look"]["theme"] == "aurora")
    configure(AllowUserLook=True)

    # The review of the whole server.
    server = review(scope="server")["stats"]
    ok("the server review counts everybody", server["seconds"] > stats["seconds"] * 2 and server["topSeries"], server["seconds"])
    ok("and says nothing about single people", server["persona"] is None and not server["badges"] and server["first"] is None and not any(n in json.dumps(server) for n in ("alice", "bob", "carol")))
    policy = jf.login("admin").api("/Users/" + ids["bob"])["Policy"]
    jf.api("/Users/%s/Policy" % ids["bob"], "POST", dict(policy, EnableAllFolders=False, EnabledFolders=[libraries["Shows"]]))
    jf.login("bob")
    seen = review(scope="server")["stats"]
    ok("it does not reveal titles a user has no access to", seen["topSeries"] and not seen["topMovies"] and not any(m[0] in json.dumps(seen) for m in world.MOVIES), seen["topMovies"])
    jf.mine("/Preferences", "POST", {"participate": False})
    ok("who does not take part gets no rank", review()["stats"]["comparison"] is None)
    jf.login("carol").mine("/Preferences", "POST", {"participate": False})
    ok("three people are needed", review(scope="server")["stats"] is None)
    jf.login("alice")
    ok("and no rank is given with fewer", review()["stats"]["comparison"] is None)
    for name in ("bob", "carol"):
        jf.login(name).mine("/Preferences", "POST", {"participate": True})
    configure(ServerWrapped="admins")
    ok("the server review can be kept to administrators", jf.raw("/JellyfinWrapped/Me/Wrapped?scope=server&period=" + year)[0] == 404 and not jf.mine()["server"])
    configure(ServerWrapped="everyone")
    jf.login("admin").api("/Users/%s/Policy" % ids["bob"], "POST", policy)

    # AI: by copy and paste, then through the server.
    jf.login("alice")
    ok("no AI is connected by default", not jf.mine()["ai"]["server"])
    refused = jf.mine("/Ai", "POST", {"period": year})
    ok("and asking for one says so", not refused["ok"] and "No AI" in refused["message"], refused)
    prompt = jf.mine("/Ai/Prompt", "POST", {"period": year, "zone": "UTC", "wish": "Make it rhyme", "language": "Dutch"})["prompt"]
    ok("the prompt has facts and wishes but no name", best[0] in prompt and "Make it rhyme" in prompt and "Dutch" in prompt and "alice" not in prompt.lower(), prompt)
    wrong = jf.mine("/Ai/Paste", "POST", {"period": year, "text": "I cannot do that."})
    ok("a useless answer is explained", not wrong["ok"] and "curly brackets" in wrong["message"], wrong)
    pasted = jf.mine("/Ai/Paste", "POST", {"period": year, "text": 'Sure! {"slides":[{"emoji":"x","title":"Hi","text":"There"}],"theme":{"accent":"#111111","background":"#121212","text":"#131313"}}'})
    ok("a pasted answer is used and made readable", pasted["ok"] and pasted["design"]["theme"]["text"] == "#ffffff", pasted)
    ok("it is kept", review()["design"]["slides"][0]["title"] == "Hi")

    target = {"provider": "custom", "url": "http://fake:8000/v1", "key": "e2e-key", "model": "storyteller"}
    jf.login("admin")
    ok("models can be listed", camel(jf.api("/JellyfinWrapped/Admin/Ai/Models", "POST", target)) == {"ok": True, "models": ["broken", "storyteller"]})
    bad = camel(jf.api("/JellyfinWrapped/Admin/Ai/Test", "POST", dict(target, key="wrong-key")))
    ok("a wrong key is reported without repeating it", not bad["ok"] and "not accepted" in bad["message"] and "wrong-key" not in bad["message"], bad)
    ok("the connection test works", camel(jf.api("/JellyfinWrapped/Admin/Ai/Test", "POST", target))["ok"])
    configure(AiProvider="custom", AiUrl=target["url"], AiKey=target["key"], AiModel="broken", AiDailyLimit=2, AiInstructions="Keep it kind.")
    jf.login("alice")
    ok("users never see the key of the server", "e2e-key" not in json.dumps(jf.mine()))
    first = jf.mine("/Ai", "POST", {"period": year, "zone": "UTC"})
    ok("a model that does not follow is explained", not first["ok"], first)
    configure(AiModel="storyteller")
    made = jf.mine("/Ai", "POST", {"period": year, "zone": "UTC", "wish": "Like a fairy tale"})
    ok("the AI writes a review", made["ok"] and made["design"]["persona"]["title"] == "Keeper of the Last Lantern" and len(made["design"]["slides"]) == 2 and "nonsense" not in made["design"]["headlines"], made)
    with open(os.path.join(data, "asked.json")) as handle:
        asked = handle.read()
    ok("it was told the wishes and the house style, but no name", "Like a fairy tale" in asked and "Keep it kind." in asked and "alice" not in asked.lower())
    ok("the daily limit holds", made["remaining"] == 0 and not jf.mine("/Ai", "POST", {"period": year})["ok"])
    ok("users cannot send the server to other addresses", jf.raw("/JellyfinWrapped/Me/Ai/Models", "POST", {"provider": "custom", "key": "x", "url": "http://fake:8000/v1"})[0] == 404)
    ok("an unknown provider does not use up the AI of the server", jf.raw("/JellyfinWrapped/Me/Ai", "POST", {"provider": "custom", "key": "x", "period": year})[0] == 404)
    ok("the design of one user is not shown to others", jf.login("bob").mine("/Wrapped?period=" + year)["design"] is None)

    # Recording. Players tell the server when they start, how far they are and when they stop.
    def play(name, item, seconds):
        jf.login(name)
        body = {"ItemId": item, "PlaySessionId": uuid.uuid4().hex, "CanSeek": True, "PositionTicks": 0}
        jf.api("/Sessions/Playing", "POST", body)
        time.sleep(seconds)
        jf.api("/Sessions/Playing/Progress", "POST", dict(body, PositionTicks=seconds * 10**7, IsPaused=False))
        jf.api("/Sessions/Playing/Stopped", "POST", dict(body, PositionTicks=seconds * 10**7))

    jf.login("carol").mine("/Preferences", "POST", {"record": False})
    play("carol", movies["Orbit of Dust"], 11)
    ok("who does not want to be recorded is not", jf.login("admin") and status()["recorded"] == 0, status()["recorded"])
    play("alice", movies["Orbit of Dust"], 12)
    jf.login("admin")
    ok("a play is recorded", wait("the record", lambda: status()["recorded"] == 1, 15))
    with open(os.path.join(config, "data", "jellyfinwrapped", "plays", ids["alice"] + ".jsonl")) as handle:
        last = json.loads(handle.read().strip().splitlines()[-1])
    ok("with the time it really played", 11 <= last["s"] <= 14 and last["n"] == "Orbit of Dust" and last["c"] == "e2e", last)

    # Deleting is final.
    jf.login("bob").mine("/History", "DELETE")
    ok("a user can delete the own history", jf.mine()["periods"] == [])
    jf.login("admin").api("/JellyfinWrapped/Admin/Import", "POST")
    ok("and it is not imported again", jf.login("bob").mine()["periods"] == [])
    ok("others keep theirs", jf.login("alice").mine()["periods"] != [])

    # Back to how a new server looks, for the browser test.
    jf.login("carol").mine("/Preferences", "POST", {})
    jf.login("alice").mine("/Preferences", "POST", {})
    jf.mine("/Ai?period=" + year, "DELETE")
    configure(AiDailyLimit=50, AiInstructions="", OpenFrom=today.strftime("%m-%d"))

    log = docker("logs", tag + "-jf")
    bad = [line for line in log.splitlines() if ("[ERR]" in line or "[WRN]" in line) and "Wrapped" in line]
    ok("no plugin errors in the server log", not bad, bad[:3])

    if keep:
        print("KEEP url=%s password=%s tag=%s work=%s" % (jf.base, PASSWORD, tag, work))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--abi", choices=sorted(IMAGES), required=True)
    parser.add_argument("--plugin-dir", required=True)
    parser.add_argument("--posters", help="folder with <title>.jpg, made by posters.py; else plain gradients")
    parser.add_argument("--keep", action="store_true")
    args = parser.parse_args()
    work = tempfile.mkdtemp(prefix="jellyfinwrapped-e2e-")
    tag = "jellyfinwrapped-e2e-" + uuid.uuid4().hex[:8]
    passed = False
    try:
        run(args.abi, os.path.abspath(args.plugin_dir), args.posters and os.path.abspath(args.posters), work, tag, args.keep)
        passed = True
        print("All checks passed.")
    finally:
        if not passed:
            subprocess.run(["docker", "logs", "--tail", "60", tag + "-jf"], check=False)
        if not (args.keep and passed):
            for name in (tag + "-jf", tag + "-fake"):
                subprocess.run(["docker", "rm", "-f", name], capture_output=True, check=False)
            subprocess.run(["docker", "network", "rm", tag], capture_output=True, check=False)
            shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    main()
