# AdaptiveLighting — working notes

Shared rules for the tree this repository is checked out into live in a `CLAUDE.md` beside it,
outside this repository. Read that first where it is present.

## Work and documents

- GitHub Issues is the only list of open work. GitHub texts are in English.
- `docs/mechanisms.md` describes current behaviour; read it before changing the engine.
- A change that reaches a user gets a line under `[Unreleased]` in `CHANGELOG.md`.

## Build and test

- `dotnet build AdaptiveLighting.slnx`, 0 warnings and 0 errors.
- MSTest; run the classes covering the change. Every name in `tests/core.runsettings` resolves to a test.
  CI only builds.
- UI: `dotnet run --project tools/uihost` → `http://localhost:5199`; `--lamplight-port 5198` adds the
  second design. Not in the solution.
- A rendered page proves nothing without `window.Blazor`.
- `tools/uihost/local.yaml` is never committed.

## Engine invariants

- `LightingEngineHost.Save` is the only write path: validate, write, re-read, rebuild.
- `Deserialize` ignores unknown keys, so a removed setting is silent: it is listed as retired, and the
  legacy-key pre-pass stays.
- An unknown enum value stops the app: enum members are never removed or renumbered.
- `AreaController.AutoOnBlockNow` is the only place the auto-on gates are written.
- Rules live in the engine; the UI reads snapshots.
- With `Global.IncludeLabel` set, a lamp without the label is not run.
- Rooms start switched off. A room with no usable light-level sensor counts as dark.

## UI

- A surface colour lives in three places in `app.css`: `:root` (dark, the default), the dark override and
  the light media query.

## Releases

- Five packages, always one version. A pull request `Cut YYYY.M.patch` dates the changelog heading; tag
  `vYYYY.M.patch` on its merge commit; confirm all five on the registry; then pin README, sample and docs.
- Adaptive Heating copies `Adaptive.Settings`, `Adaptive.Engine` and `Adaptive.UI`: changed files there are
  listed on issue 218 after each release.
- `netlify.toml` holds every site setting; Netlify's own build fields stay empty.
