# Changelog

## 1.1.0

- Added planetary logistics drone (intra-planet small aircraft) backfill for Dyson Sphere Program 0.10.35.29659.
  - Outbound: an empty drone still in its pre-launch window loads owner-supplied / destination-demanded cargo from the station's `localPairs` before flying out to fetch.
  - Return: an empty drone hovering at the remote station after unloading (or after a failed fetch) is re-checked against `localPairs` and loads any unreserved return cargo before flying home.
  - Local cargo selection respects `localOrder` reservations, local supply/demand counts, total counts, warper exclusion (1210), proliferation-point sharing (`split_inc` rule) and `RegisterPlanetInternalStat` traffic statistics.
- New config keys: `LocalOutboundBackfill` (default `true`) and `LocalReturnBackfill` (default `true`) under `[General]`.
- New third Hook: Harmony Postfix on `StationComponent.InternalTickLocal`; existing hooks on `DetermineDispatch` and `InternalTickRemote` are unchanged.
- Unit tests expanded from 19 to 27 (local supply/demand availability, local outbound/return selection, local logic separation, local sequential reservations, single-item loads, warper exclusion, malformed inputs).
- Verified in-game: local outbound `行星内去程 ×6` and local return `行星内返程 ×7` logged on a controlled local route, alongside interstellar ship backfill; no mod errors.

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
