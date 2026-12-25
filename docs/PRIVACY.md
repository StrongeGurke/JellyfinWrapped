# Privacy

- Everything stays on your server. No telemetry, no external fonts, scripts or images.
- The only exception is the optional AI, and only when somebody uses it. See [AI.md](AI.md) for what is sent.
- Stored in `data/jellyfinwrapped` of Jellyfin: one file per user with what was played, when, for how long and in which app, and `state.json` with the choices of each user and what an AI wrote.
- When a Jellyfin user is deleted, their file stays, but it counts nowhere. Delete it from the folder if you like.
- The API key of the server is kept in the plugin configuration, which only Jellyfin administrators can read. Keys that users enter are not stored.

## What others can see

- Users see only their own review.
- The review of the server and the rank contain no names, and exist only if at least three people take part. In a small group people may still guess who watched something. Each user can stay out of it, and administrators can limit it or turn it off.
- Nobody sees titles in the review of the server that they have no access to.
- The settings page shows totals only. As with every program on a server, whoever has access to its files can read them.

## What each user can do

- **Hide titles**: they no longer count anywhere, not even in the total.
- **Take part in comparisons**: off means that the numbers are used for nobody else.
- **Remember what I watch**: off means that nothing new is recorded or imported.
- **Delete my history here**: removes everything, and it is not imported again.
