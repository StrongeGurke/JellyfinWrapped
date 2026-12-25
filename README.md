<p align="center"><img src="assets/icon.svg" alt="JellyfinWrapped icon" width="112"></p>

# JellyfinWrapped

**Your year in movies and series, told by your own Jellyfin.**

[![Build](https://github.com/StrongeGurke/JellyfinWrapped/actions/workflows/build.yml/badge.svg?branch=main)](https://github.com/StrongeGurke/JellyfinWrapped/actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/StrongeGurke/JellyfinWrapped)](https://github.com/StrongeGurke/JellyfinWrapped/releases/latest)
[![License: GPL v3](https://img.shields.io/badge/license-GPL--3.0-blue.svg)](LICENSE)
![Jellyfin 12.x and 10.11.x](https://img.shields.io/badge/Jellyfin-12.x%20%7C%2010.11.x-7c6cff.svg)

<p align="center"><img src="assets/story.png" alt="Four slides in four themes" width="900"></p>

Every user gets a personal, animated review: most watched series, hours, favorite genres, records and more. Everyone can restyle it, choose the slides and share a picture. If you like, an AI of your choice writes a version of its own.

> Unofficial project, not affiliated with Jellyfin. It is also not related to [johnpc/jellyfin-wrapped](https://github.com/johnpc/jellyfin-wrapped), a separate web app with a similar name.

## Setup

1. In Jellyfin open **Dashboard > Plugins > Repositories** and add
   `https://raw.githubusercontent.com/StrongeGurke/JellyfinWrapped/main/manifest.json`
2. Install **JellyfinWrapped** from the catalog and restart Jellyfin.
3. Click the sparkles in the header.

That is all. The history is imported about two minutes after the start, or at once with **Import now** in the settings (**Wrapped** in the dashboard menu).

## Where the numbers come from

| Source | What it knows |
| --- | --- |
| This plugin | Every play from now on, without pauses |
| [Playback Reporting](https://github.com/jellyfin/jellyfin-plugin-playbackreporting), if installed | Everything it has recorded so far. It is copied, so it stays even when that plugin deletes old data |
| Jellyfin itself | Only the last time a title was watched. Used for the time before, and marked as an estimate |

## Features

- **23 kinds of slides**: total time, comparison with last year, a quiz, top series and movies, genres, time of day, calendar, records, first and last play, actors and directors, decades, music, apps, achievements, your viewer type and a summary. Slides with nothing to tell are skipped.
- **Years, months and all time.** Every new year is found by itself. It opens on December 1, or whenever you say, with a small announcement that ends with the year.
- **Made for you**: 14 themes or your own colors, 7 backgrounds, 5 letterings, 5 transitions, podium, list or poster wall, hours, minutes or days, speed, and the order of the slides. You set the default, users may change it for themselves.
- **Your own slides** for everybody, such as a thank you at the end.
- **The whole server**: a review of everybody together, and a rank among the others. Never with names, and only if at least three people take part.
- **Pictures to share** in three formats.
- **Privacy for each user**: hide guilty pleasures, stay out of comparisons, stop the recording, delete everything.
- **Phones, keyboard and reduced motion** are supported.
- Nothing is loaded from other sites, and no file of your Jellyfin installation is changed.

<p align="center"><img src="assets/customize.png" alt="Customizing the review" width="560"> <img src="assets/share.png" alt="A picture to share" width="236"></p>

## Let an AI direct it (optional)

An AI can invent slides, headlines, a viewer type and a color theme that fit what you watched. There are three ways, and all of them can be turned off:

| Way | Who sets it up | Costs |
| --- | --- | --- |
| **Copy and paste** with any chat: ChatGPT, Claude, Gemini and others | Nobody, it just works | Nothing extra |
| **AI of the server**: Claude, OpenAI, Gemini, OpenRouter, Ollama or another compatible server | Administrator | Your API account, or free with a local model. With a daily limit per user |
| **Own API key** | Each user | The API account of that user |

The AI gets titles and totals, but neither your name nor when you watched something. More in [docs/AI.md](docs/AI.md).

## Where it works

The review is part of the web interface: browsers, and apps that show the web interface (Jellyfin for Android and iOS, Jellyfin Media Player and Desktop). Native TV apps cannot show it, but what you watch there counts.

To send people straight to it, add `?wrapped` to the address, for example `https://your.server/web/index.html?wrapped=2026`.

## Requirements

- Jellyfin 12.x or 10.11.x

Automatically tested on Linux with the official Docker images. The AI providers are tested with a stand-in server, so if one of them causes trouble, please open an issue.

## Troubleshooting

| Problem | What to do |
| --- | --- |
| No button in the header | It appears once something was watched. Else reload with Ctrl+F5 and check that **Add the review to the web interface** is on. A proxy that caches `index.html` must be refreshed. |
| The current year is missing | It opens on the day set in the settings. Administrators can always look ahead. |
| A title has no picture or genres | It is no longer in the library under this name, or several movies share it. |
| Hours seem too low | Before the installation only Playback Reporting knows real times. Without it, Jellyfin remembers just the last play of each title. |
| No comparison with last year | It is shown once last year was recorded from its beginning. |
| No review of the server | At least three people must have watched something and take part. |
| The AI takes too long | Some proxies end requests after a minute. The result is kept: open the review again a little later. |

## More

[AI](docs/AI.md) · [Privacy](docs/PRIVACY.md) · [Testing](docs/TESTING.md) · [Contributing](CONTRIBUTING.md) · [Changelog](CHANGELOG.md)

## License

[GNU General Public License v3.0](LICENSE). Provided "as is", without warranty. See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
