# JAM Codex Pacer

This repository contains the Windows and Linux tray application. Shared C# logic and Windows UI are in `src/`. Linux integration is in `src/Linux/`. See the [Windows](docs/build.md) and [Linux](docs/linux.md) build and test instructions before changing it. Keep usage reads read-only and use fictional balances and isolated settings in tests and screenshots.

## Appearance

- On Windows, use Pacer’s shared semantic brush resources and control styles for every new screen, menu, dialog and interactive state. Preserve keyboard focus, contrast overrides, text scaling and live System Default updates.
- On Linux, respect GTK system appearance, contrast, text settings and desktop conventions. Use the shared catalog for custom colors.
- Keep `src/modern-color-schemes.json` as the only source of custom theme definitions. Embed the complete collection once and use the shared catalog and token mapping. Never split it up, copy palettes into code, generate custom shades or hardcode the selector list. Keep Windows settings separate.
- Test new UI with System Default and every bundled scheme, including selection, hover, focus, disabled states and fallback. Verify previews and screenshots with isolated sample data.

## GitHub synchronization

- Synchronize local `main` with `origin/main` on the [JramJAM/JAM-Codex-Pacer](https://github.com/JramJAM/JAM-Codex-Pacer) repository (GitHub ID `1496782545`). The fetch and push URL is `https://github.com/JramJAM/JAM-Codex-Pacer.git`.
- Follow the global instructions. Leave read-only tasks unchanged. For development, maintenance and requested synchronization, verify both URLs, branch and upstream. Before fetching and again before pushing, run `gh api repos/JramJAM/JAM-Codex-Pacer` and require the exact owner/name and ID above, public or private visibility, default branch `main` and push access. Stop on a mismatch and leave visibility unchanged. Fetch `main` before changes and fast-forward only when safe. Preserve local work and stop synchronization on divergence or an unexpected destination.
- Validate changes locally with the applicable checks in `docs/build.md`. Keep hosted tests and paid services out of this workflow.
- After committing, fetch again. Review all outgoing commits, identities, files and images for sensitive or unrelated content. Use the verified GitHub noreply address. Exclude credentials, personal information, private paths and hostnames, actual usage data, local settings, executables, test output and unrelated work.
- Automatically push only the reviewed `main` branch to `origin/main` after checks pass. Verify the local, upstream and GitHub tips match. Never force-push or include tags, other branches or releases in routine synchronization. If blocked, keep commits local and report pending synchronization.

## Catalog updates

Only update the bundled catalog on explicit request. Review the Modern Color Schemes export and import it together with its test approval as described in [the development guide](docs/build.md). Keep `tests/catalog.sha256` out of runtime builds.
