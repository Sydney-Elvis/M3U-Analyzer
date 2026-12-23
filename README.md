# M3U Analyzer

**A desktop app for Windows and macOS that compares IPTV providers, so you can see what one gives you that another doesn't.**

> **Status: early development.** Importing and storage work and are covered by tests. There is no app to download yet. See [Progress](#progress).

## What it answers

- Which channels, movies, and series does each provider have that the others don't?
- Which of my local channels does each one carry?
- Which has the better TV guide?
- How many streams can I watch at once, and when does the account expire?
- Is the picture really 4K, and does the stream start quickly and stay up?

Provider catalogs are large and messy: names are inconsistent, duplicates are common, and a big number of channels says little about whether it has the ones you watch. M3U Analyzer sorts through that and shows its reasoning.

## What it compares

### Catalog

- Live channels, movies, and series: shared, unique to one source, and likely matches under different names
- Local channels, using call sign, city, and network where the names provide them
- Distinct titles as well as raw counts, so duplicates don't make a provider look bigger
- Groups and categories, with search and filtering

### Account

- Maximum connections, account status, and expiry date
- Catch-up availability, where the provider lists it
- Price and plan notes that you enter yourself

Account details need an Xtream login. A plain M3U playlist usually doesn't include them.

### Guide

- How many channels have guide data, and how far ahead it runs
- Gaps, missing programmes, and channels that don't line up with the guide

### Streams

You choose a short list of channels, and the app tests the same ones on each provider:

- Actual resolution, video codec, frame rate, HDR, and audio format
- Bitrate, startup time, stalls, and dead channels
- Repeat tests at different times, because evenings are often worse

Testing opens real streams. It runs one at a time, only when you ask, and can use up a connection on your account while it runs. It needs `ffprobe` (part of FFmpeg), either installed on your computer or run through Docker.

## How to read the results

- **Advertised and measured are kept apart.** "4K" in a channel name is the provider's claim until a stream test confirms the resolution. Even then, a test can't tell whether the video was upscaled.
- **Matches come with a reason and a confidence level.** Uncertain matches are shown as uncertain.
- **Unknown is not zero.** If a section fails to import, the app says so and doesn't report it as empty.
- **There is no overall score.** You see a scorecard and decide what matters to you.
- **Stream results describe your connection at that moment.** Your internet provider, location, and the time of day all affect them.

## Privacy

- Everything runs on your computer. There is no account to create and no hosted service.
- Playable stream URLs are never stored, because they often contain your login.
- Your logins stay on your computer and are never sent to a cloud service.
- Logs, errors, and exports have logins removed.

### Optional local AI

A later version may use an AI model running on your own computer to help with uncertain matches and to sort foreign-language movies and series. It will be off by default. It will only see details such as titles, groups, and years, never your logins, provider addresses, or stream URLs. Its answers will be labeled as suggestions, and you decide whether to accept them.

## What it is not

M3U Analyzer is not a media player, stream proxy, playlist editor, or DVR, and it never changes anything at your provider. It doesn't supply or recommend IPTV content or providers.

## Progress

| Area | State |
|---|---|
| Import M3U playlists, Xtream accounts, and XMLTV guides | Built |
| Store imports as snapshots in a local database | Built |
| Channel, movie, and series matching and comparison | Next |
| Desktop app for Windows and macOS (.NET MAUI) | Next |
| Account and guide comparison | Planned for the first release |
| Stream testing | Planned after the first release |
| Local AI suggestions | Later |

The first release will compare two sources. Comparing more than two will follow.

Linux isn't planned.

## Relationship to M3Undle

[M3Undle](https://github.com/Sydney-Elvis/M3Undle) manages your providers and publishes a lineup to your players. M3U Analyzer helps you choose between providers in the first place. You don't need one to use the other.

Both use the `M3Undle.Core` library for reading playlists and guides. Matching and comparison will live there too, so both projects give the same answers.

## License

[Apache License 2.0](LICENSE). You are responsible for the sources you use and for following the laws that apply to you.
