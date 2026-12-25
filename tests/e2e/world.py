"""An invented library and an invented year of watching it. All titles and people are made up."""
import datetime
import hashlib
import os
import random
import shutil
import sqlite3

# title, year, genres, two colors of the poster
SERIES = [
    ("Lanternfall", 2023, ["Fantasy", "Drama"], ("1f1147", "ff9d5c")),
    ("Station Below", 2021, ["Science Fiction", "Mystery"], ("04222e", "3ddbd9")),
    ("Small Hours Diner", 2018, ["Comedy"], ("7a1230", "ffd166")),
    ("The Tidewrights", 2025, ["Adventure", "Drama"], ("03304f", "9be7ff")),
    ("Copperline", 2016, ["Crime", "Thriller"], ("2b1608", "e07a3f")),
    ("Glasshouse Nine", 2024, ["Thriller", "Science Fiction"], ("0d2b1d", "b6f09c")),
    ("Paper Moons Inc.", 2012, ["Comedy", "Romance"], ("4c2a85", "ffb3d9")),
    ("The Night Ferry Club", 2026, ["Mystery"], ("10131f", "8fa5ff")),
]
MOVIES = [
    ("Orbit of Dust", 2024, ["Science Fiction"], ("170a2b", "ff6f3c")),
    ("Last Train to Vesper", 1974, ["Drama", "Romance"], ("3b1c1c", "f2c57c")),
    ("The Clockmakers Fox", 2019, ["Animation", "Fantasy"], ("173d2b", "ff9f1c")),
    ("Neon Harvest", 1986, ["Science Fiction", "Action"], ("16002e", "ff2fa0")),
    ("Salt and Starlight", 2022, ["Romance"], ("0b2447", "f7d6e0")),
    ("Murder at Low Tide", 1958, ["Crime", "Mystery"], ("1c2b2d", "d9d2c0")),
    ("Paper Lions", 2026, ["Adventure"], ("5c1a00", "ffd23f")),
    ("Goodbye Mister Comet", 1994, ["Comedy"], ("0a3d62", "fad390")),
    ("The Quiet Avalanche", 2011, ["Thriller"], ("263849", "eef6ff")),
    ("Moonlight Repair Co", 2026, ["Comedy", "Fantasy"], ("2d1e5f", "a6f0ff")),
]
ACTORS = ["Mara Lindqvist", "Theo Okonkwo", "Ines Varga", "Jonas Hallberg", "Priya Raman", "Caleb Stroud", "Yuki Arden", "Rosa Delmonte"]
DIRECTORS = ["Hanne Voss", "Emil Castellan", "Noor Akande"]
EPISODES = 8


def _people(index):
    chosen = [ACTORS[(index + n * 3) % len(ACTORS)] for n in range(3)]
    return "".join("<actor><name>%s</name><type>Actor</type></actor>" % n for n in chosen) + "<director>%s</director>" % DIRECTORS[index % 3]


def _write(path, text):
    with open(path, "w") as handle:
        handle.write(text)


def build_library(media, ffmpeg_shell, posters):
    """`ffmpeg_shell` runs shell lines in a container that sees the media folder as /out."""
    lines = ["set -e", 'F="/usr/lib/jellyfin-ffmpeg/ffmpeg -v error -y"',
             "$F -f lavfi -i testsrc=size=160x90:rate=2 -t 90 -c:v libx264 -preset ultrafast -pix_fmt yuv420p /out/video.mkv"]
    folders = []
    for index, (title, year, genres, colors) in enumerate(SERIES + MOVIES):
        series = index < len(SERIES)
        folder = os.path.join("shows" if series else "movies", "%s (%d)" % (title, year))
        os.makedirs(os.path.join(media, folder), exist_ok=True)
        folders.append((folder, title, year, series))
        root = "tvshow" if series else "movie"
        _write(os.path.join(media, folder, root + ".nfo"), "<%s><title>%s</title><year>%d</year>%s%s</%s>" % (
            root, title, year, "".join("<genre>%s</genre>" % g for g in genres), _people(index), root))
        ready = os.path.join(posters, title + ".jpg") if posters else ""
        if ready and os.path.exists(ready):
            shutil.copy(ready, os.path.join(media, folder, "poster.jpg"))
        else:
            lines.append("$F -f lavfi -i gradients=size=400x600:c0=0x%s:c1=0x%s:duration=1:speed=0.00001 -frames:v 1 '/out/%s/poster.jpg'" % (*colors, folder))
    ffmpeg_shell("\n".join(lines))
    video = os.path.join(media, "video.mkv")
    for folder, title, year, series in folders:
        if not series:
            shutil.copy(video, os.path.join(media, folder, "%s (%d).mkv" % (title, year)))
            continue
        season = os.path.join(media, folder, "Season 01")
        os.makedirs(season, exist_ok=True)
        for number in range(1, EPISODES + 1):
            base = os.path.join(season, "%s S01E%02d" % (title, number))
            shutil.copy(video, base + ".mkv")
            _write(base + ".nfo", "<episodedetails><title>Chapter %d</title><season>1</season><episode>%d</episode></episodedetails>" % (number, number))
    os.remove(video)


def invent_year(users, episodes, movies, today):
    """Rows for the database of Playback Reporting: (local time, user, item, type, name, client, seconds)."""
    dice = random.Random(7)
    names = [s[0] for s in SERIES]
    films = [m[0] for m in MOVIES]
    rows = []
    start = datetime.date(today.year - 2, 12, 1)
    for number, user in enumerate(users):
        taste = sorted(range(len(names)), key=lambda i: (i * (number + 1) * 3 + number) % len(names))
        share = (0.62, 0.45, 0.3, 0.5)[number % 4]
        at = {name: 0 for name in names}
        day = start
        while day < today:
            clock = datetime.datetime.combine(day, datetime.time(19 + dice.randrange(3), dice.randrange(60), dice.randrange(60)))
            weekend = day.weekday() >= 5
            if dice.random() < share + (0.25 if weekend else 0):
                name = names[taste[min(int(dice.expovariate(0.7)), len(names) - 1)]]
                for _ in range(dice.choice([1, 1, 2, 2, 3]) + (dice.randrange(4) if weekend else 0)):
                    part = at[name] % 60
                    at[name] += 1
                    # Most of what was watched is no longer in the library.
                    season, episode = part // 10 + 1, part % 10 + 1
                    item = episodes[name].get(episode) if season == 1 else None
                    item = item or hashlib.md5(("%s %d" % (name, part)).encode()).hexdigest()
                    seconds = dice.randrange(2100, 3300)
                    rows.append((clock, user, item, "Episode", "%s - s%02de%02d - Chapter %d" % (name, season, episode, part + 1), dice.choice(["Android TV", "Android TV", "Jellyfin Web"]), seconds))
                    clock += datetime.timedelta(seconds=seconds + 420)
            if weekend and dice.random() < 0.4:
                film = films[min(int(dice.expovariate(0.35)), len(films) - 1)]
                rows.append((datetime.datetime.combine(day, datetime.time(14, dice.randrange(60))), user, movies[film], "Movie", film, "Android TV", dice.randrange(5400, 8400)))
            if dice.random() < 0.15:
                rows.append((datetime.datetime.combine(day, datetime.time(8, dice.randrange(60))), user, "f" * 32, "Audio", "The Velvet Static - Slow Signal (Afterglow)", "Finamp", 214))
            day += datetime.timedelta(days=1)
    return rows


def write_reporting(path, rows):
    connection = sqlite3.connect(path)
    connection.execute("CREATE TABLE IF NOT EXISTS PlaybackActivity (DateCreated DATETIME NOT NULL, UserId TEXT, ItemId TEXT, ItemType TEXT,"
                       " ItemName TEXT, PlaybackMethod TEXT, ClientName TEXT, DeviceName TEXT, PlayDuration INT)")
    connection.executemany("INSERT INTO PlaybackActivity VALUES (?, ?, ?, ?, ?, 'DirectPlay', ?, 'TV', ?)",
                           [(t.strftime("%Y-%m-%d %H:%M:%S.0000000"), *rest) for t, *rest in rows])
    connection.commit()
    connection.close()
