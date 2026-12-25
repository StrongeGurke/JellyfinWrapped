# Testing

```sh
dotnet test tests/Unit
dotnet publish src/Jellyfin.Plugin.JellyfinWrapped -c Release -o publish
python3 tests/e2e/run.py --abi 12 --plugin-dir publish
```

For Jellyfin 10.11 add `-p:JellyfinAbi=10.11` to the publish command and use `--abi 10.11`.

`run.py` needs Docker. It starts a real Jellyfin with an invented library, writes an invented year into a Playback Reporting database, and lets a small stand-in play the AI. Everything is removed afterwards.

## Browser test

Needs [Playwright](https://playwright.dev/python/) with Chromium.

```sh
python3 tests/e2e/posters.py posters                                             # optional, nicer pictures
python3 tests/e2e/run.py --abi 12 --plugin-dir publish --posters posters --keep  # prints address and password
python3 tests/e2e/ui.py --url ... --password ... --out shots
```

It opens every slide, theme and dialog, and saves screenshots. Look at them: they show what a test cannot. The parts (`--part story`, `yours`, `phone`, `periods`, `special`) may run at the same time; `settings` changes the server and goes last. Every run needs a fresh server.

Remove the two `jellyfinwrapped-e2e-*` containers and their network when done.
