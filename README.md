# Enhanced Countdown

A UnityModManager mod for A Dance of Fire and Ice that replaces the countdown and lead-in for editor runs started
from a middle tile. After loading the real run state, it freezes the planets at the next manual tile's Pure Perfect
timestamp and repeats the game's countdown hat at a power-of-two-normalized 200–500 BPM. The first input stops the
metronome, follows the game's normal input path, then music and gameplay continue normally.

## Setup

1. Copy `.env.example` to `.env` and adjust the ADOFAI paths if needed.
2. Run `dotnet tool restore` to install the pinned formatter.

## Build and install

```bash
./scripts/run.sh build
```

The command validates local ADOFAI dependencies, builds the fixed launcher, versioned update engine, and mod payload,
then installs them under `$ADOFAI_MODS_DIR/EnhancedCountdown/`. The runtime lives at
`Runtime/versions/<version>`; `UpdateSettings.json` remains at the mod root.

Version `0.2.0` is the first full-runtime updater baseline and must be installed manually once. Later releases can
update in place from GitHub Releases in [`KGH1113/enhanced-countdown`](https://github.com/KGH1113/enhanced-countdown).

At game startup, the fixed launcher runs the current version's update engine before loading the payload. The engine
selects a release, verifies its tag and `EnhancedCountdown.update.json`, checks the complete ZIP size and SHA-256,
extracts it into a versioned runtime, and activates it only after the payload initializes successfully. Network,
manifest, and package failures load the current runtime. A runtime that fails initialization is quarantined and is
not retried; publish a higher version to replace it. The current and previous successful runtimes are retained.

The Unity Mod Manager GUI includes a `Receive beta updates` toggle. It is disabled by default and saved to
`UpdateSettings.json`; changes apply on the next game launch. Disabling beta updates never downgrades an installed
prerelease.

## Check

```bash
./scripts/run.sh check
```

## Package

```bash
./scripts/run.sh package
```

The command builds and tests the Release configuration, verifies the launcher/runtime package layout, and writes:

- `build/EnhancedCountdown.zip`
- `build/EnhancedCountdown.update.json`

The manifest contains the version, package size, SHA-256, and `EnhancedCountdown/Runtime/versions/<version>` path.
Release assets are immutable: never replace the assets attached to an existing version.

## Publish

```bash
./scripts/run.sh publish --check
./scripts/run.sh publish
```

Publishing requires an authenticated GitHub CLI, a clean `main` branch equal to `origin/main`, and package artifacts
from `./scripts/run.sh package`. The command creates a draft `v<version>` release, uploads and verifies both assets,
then publishes it. Versions containing a SemVer prerelease suffix are marked as prereleases; other versions become
stable releases. A failed verification leaves the release as a draft.

There is no start prompt or forced judgment override. Automatic tiles are prepared before the frozen manual input.

## Countdown modes

The Unity Mod Manager GUI selects the countdown used for editor runs started from a middle tile. The choice is saved
to `CountdownSettings.json` at the mod root and applies from the next playtest start.

- **Enhanced** (default): the frozen start and metronome described above.
- **Slow**: the game's own countdown and lead-in play slower. The native count-in tempo is multiplied by the power of
  two that brings it into the configured BPM range (default 60–240); charts already in range keep the native
  countdown. The tiles of the native lead-in, up to the start tile, run at that multiple of their speed, so the planet
  keeps the count-in tempo through the countdown and the start tile and only changes speed when the first hit lands
  it on the next tile, like a speed change in the chart. The lead-in starts earlier in the song by the time the slower
  count adds, so the first hit and everything after it keep their exact chart song positions (TUFReplay recordings
  line up with their native-countdown playback). The song plays at its normal speed and fades in during the count;
  when the start tile is too close to the start of the song, the beginning of the lead-in is cut, as with the native
  countdown. A slowed practice start judges the first hit as shown; a start on a Checkpoint tile, or a count sped up
  past the chart, judges it with the chart's own timing windows. Hold, midspin and free-roam start tiles keep the
  native countdown.

Both modes fall back to the native countdown for autoplay, TUFReplay playback and OrbitRender rendering.

## License and contributions

Enhanced Countdown is source-available proprietary software. Official unmodified releases may be used personally
and non-commercially. Forking and modification are permitted only to prepare a contribution to the official
repository; other use, redistribution, derivative works, and commercial use require prior written permission from
the Project Owner. See [`LICENSE.md`](LICENSE.md).

Contributions are welcome and are accepted under the copyright assignment terms in
[`CONTRIBUTOR_AGREEMENT.md`](CONTRIBUTOR_AGREEMENT.md). See [`CONTRIBUTING.md`](CONTRIBUTING.md) before opening a
pull request. Third-party components remain subject to their own terms as listed in
[`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md).
