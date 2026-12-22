# Changelog

## 1.1.2

- Version bump re-release of 1.1.1 for Thunderstore (1.1.1 already exists under namespace `Tat-Akat-153`, package name `NoEmptyLegs`). No functional code changes.
- Includes the 137-character ASCII `manifest.json` description fix and the rebuilt Thunderstore package.

## 1.1.1

- Removed the planetary logistics drone (intra-planet small aircraft) changes added in 1.1.0:
  - Deleted the `StationComponent.InternalTickLocal` Harmony postfix and all local drone cargo-selection / order-rewriting helpers.
  - Removed the `LocalOutboundBackfill` and `LocalReturnBackfill` config keys, `LocalPatchHealthy`, and related startup logging.
  - Removed the local drone unit tests; the remaining 19 interstellar selection tests pass.
- Reason: vanilla drones already load any unreserved return cargo above zero (partial loads included) after a loaded delivery, so the experimental drone hooks were redundant overlap with vanilla local logistics. Drones are now left entirely to vanilla behavior.
- Interstellar vessel backfill (outbound `DetermineDispatch` hook and return `InternalTickRemote` hook) is unchanged.
- Verified: plugin loads in game 0.10.35.29659 with no errors and no planetary hook installed; 19/19 unit tests pass.

## 1.1.0

- Added experimental planetary logistics drone backfill (later removed in 1.1.1).
- New config keys `LocalOutboundBackfill` / `LocalReturnBackfill`.
- New third Hook on `StationComponent.InternalTickLocal`.

## 1.0.0

- First release for Dyson Sphere Program 0.10.35.29659 (BepInEx 5.4.x).
- Outbound backfill: an empty ship about to leave its owner station to fetch cargo first loads any cargo the owner supplies and the destination demands.
- Return backfill: a ship that unloaded at a remote station loads any cargo the remote station supplies and the owner demands before returning.
- Partial loads of any quantity above zero are supported, including single items.
- Respects vanilla remote-pair priority buckets (point-to-point, planet route, star route, station group, fallback; plus Ignore-only bucket 0) and exclusive route settings.
- Preserves proliferation points via the vanilla `split_inc` split rule and never loads warpers (1210) as regular cargo.
- No custom save data; ships and orders are rewritten into standard vanilla supply/fetch orders.
- Configurable via `BepInEx/config/local.dsp.noempty.legs.cfg`; optional verbose backfill logging.
- Exception guarded hooks: unexpected data is logged once and skipped without interrupting the simulation tick.
