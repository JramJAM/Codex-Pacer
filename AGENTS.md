# JAM Codex Pacer

This repository contains the Windows tray application. The source is in `App/`. See [the local build and test instructions](docs/build.md) before changing it. Keep usage reads read-only and use fictional balances and isolated settings in tests and screenshots.

## Appearance

- Use Pacer’s shared semantic brush resources and control styles for every new screen, menu, dialog and interactive state. Preserve keyboard focus, contrast overrides, text scaling and live System Default updates.
- Keep `App/modern-color-schemes.json` as the only source of custom theme definitions. Embed the complete collection once and use the shared catalog and token mapping. Never split it up, copy palettes into code, generate custom shades or hardcode the selector list. Keep Windows settings separate.
- Test new UI with System Default and every bundled scheme, including selection, hover, focus, disabled states and fallback. Verify previews and screenshots with isolated sample data.

## GitHub synchronization

- Synchronize local `main` with `origin/main` on the public [JramJAM/JAM-Codex-Pacer](https://github.com/JramJAM/JAM-Codex-Pacer) repository (GitHub ID `1496782545`). The fetch and push URL is `https://github.com/JramJAM/JAM-Codex-Pacer.git`.
- Follow the global instructions. Leave read-only tasks unchanged. For development, maintenance and requested synchronization, verify the repository, both URLs, branch and upstream. Fetch `main` before changes and fast-forward only when safe. Preserve local work and stop synchronization on divergence or an unexpected destination.
- Validate changes locally with the applicable checks in `docs/build.md`. Keep hosted tests and paid services out of this workflow.
- After committing, fetch again. Review all outgoing commits, identities, files and images for public sharing. Use the verified GitHub noreply address. Exclude credentials, personal information, private paths and hostnames, actual usage data, local settings, executables, test output and unrelated work.
- Automatically push only the reviewed `main` branch to `origin/main` after checks pass. Verify the local, upstream and GitHub tips match. Never force-push or include tags, other branches or releases in routine synchronization. If blocked, keep commits local and report pending synchronization.
