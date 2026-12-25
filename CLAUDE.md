# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

JellyfinWrapped is a Jellyfin plugin (C# with a plain JavaScript web client) that shows every user a personal year in review. The repository is public, and `main` serves the plugin manifest that installed servers read.

## Commands

The .NET 10 SDK builds both Jellyfin generations.

```
# Plugin: must build for both generations without warnings
dotnet build src/Jellyfin.Plugin.JellyfinWrapped -c Release
dotnet build src/Jellyfin.Plugin.JellyfinWrapped -c Release -p:JellyfinAbi=10.11

# Unit tests (Jellyfin 12 only), all or one class
dotnet test tests/Unit
dotnet test tests/Unit --filter "FullyQualifiedName~StatsTests"

# End to end with a real Jellyfin in Docker; a stand-in plays the AI
dotnet publish src/Jellyfin.Plugin.JellyfinWrapped -c Release -o publish
python3 tests/e2e/run.py --abi 12 --plugin-dir publish
```

For Jellyfin 10.11 add `-p:JellyfinAbi=10.11` to the publish command and use `--abi 10.11`. `docs/TESTING.md` describes the browser test, which is the only test of `client.js`: run it after changes there and look at the screenshots.

## Architecture

1. `Recorder` listens to the playback events of Jellyfin, `Importer` reads the Playback Reporting database and the last-played dates. Both write `Play` records to `PlayStore` (one JSON Lines file per user).
2. `WrappedService` turns plays into `Watched` entries in the time zone of the reader. All filters (hidden titles, excluded libraries, genres and users) and the cache live there.
3. `StatsBuilder` makes the numbers. It knows nothing about Jellyfin, so it is easy to test. `Character` picks the viewer type and achievements.
4. `AiService` writes the prompt and checks the answer, `AiClient` talks to the providers.
5. `Store` keeps the choices of the users in one JSON file, replaced atomically. All access goes through its `Read` and `Write`.
6. `Web/client.js` draws everything: header button, story player, settings panel, sharing. `SLIDES` holds one builder per slide. `ScriptInjection` adds the script to the web page while it is served, without changing a file on disk.

## Things to know

- Importing again must never add a play twice, and never bring back what a user deleted (`HistoryFrom`).
- Titles are matched by name (`KeyOf`), not by id, because replaced files get a new id. Plays with an unknown id are looked up in the library by name (`ItemCatalog.Named`).
- Anything about other people needs `FewestPeople` participants, contains no names, and shows only titles the reader may see.
- The AI must never get user names or times of single plays. Its answer is untrusted.
- Users may only reach the fixed provider addresses. A free address for them would let them send requests from the server.
- Choices live in `Choices.cs`. Themes, effects, letterings and transitions also need rules in `client.css`; slides need a builder in `client.js`.
- Jellyfin leaves out `null` in JSON and writes the names of typed records in PascalCase. `camel()` in the client evens that out.
- On the settings page, create `is="emby-..."` elements from markup: Jellyfin replaces `document.createElement`.
- `client.js` uses no external code and no build step. `window.__jellyfinWrapped.preview()` is used by the settings page.
- Differences between Jellyfin generations are handled with `JELLYFIN_1011`. The last part of the plugin version is 0 for Jellyfin 10.11 and 1 for Jellyfin 12.

## Releases

A new `PluginBaseVersion` in `Jellyfin.Plugin.JellyfinWrapped.csproj` is released as soon as it reaches `main`: the workflow tests, builds, creates the tag and release, and commits the new `manifest.json`, which offers the update to every installed server. So raise the version only when it should ship. The same change needs a `## [x.y.z]` section in `CHANGELOG.md`, which becomes the release notes. Merges that keep the version release nothing. Do not edit `manifest.json` by hand and do not push tags.
