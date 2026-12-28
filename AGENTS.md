# JAM Codex Pacer

This repository contains the Windows and Linux tray application. Shared C# logic and Windows UI are in `src/`. Linux integration is in `src/Linux/`. See the [Windows](docs/build.md) and [Linux](docs/linux.md) build and test instructions before changing it. Keep usage reads read-only and use fictional balances and isolated settings in tests and screenshots.

## Pacer development sessions

At the start of authorized changes, before edits or builds, identify the project instance by its resolved launcher or script, user session, PID and start time. If running, close it gracefully and confirm exit immediately, even if the build could be replaced while running. Protect unsaved work and stop if shutdown is unsafe. Never force termination or dismiss prompts.

After all changes and checks, reopen Pacer once through its normal launcher only if you closed the original instance. Verify readiness, respect intervening user actions and leave closed apps closed. Use supported app or OS interfaces without Computer Use or input automation.

## Appearance

- On Windows, use Pacer’s shared semantic brush resources and control styles for every new screen, menu, dialog and interactive state. Preserve keyboard focus, contrast overrides, text scaling and live System Default updates.
- On Linux, respect GTK system appearance, contrast, text settings and desktop conventions. Use the shared catalog for custom colors.
- Keep personal themes in the local profile. Use the shared catalog and role mapping on both platforms. Do not ship test palettes or user collections. Keep Windows settings separate.
- Test new UI with System Default and imported light and dark themes, including selection, hover, focus, disabled states and fallback. Verify previews and screenshots with isolated sample data.

## GitHub synchronization

- Synchronize local `main` with `origin/main` on the [JramJAM/Codex-Pacer](https://github.com/JramJAM/Codex-Pacer) repository (GitHub ID `1496782545`). The fetch and push URL is `https://github.com/JramJAM/Codex-Pacer.git`.
- Follow the global instructions. Leave read-only tasks unchanged. For development, maintenance and requested synchronization, verify both URLs, branch and upstream. Before fetching and again before pushing, run `gh api repos/JramJAM/Codex-Pacer` and require the exact owner/name and ID above, public or private visibility, default branch `main` and push access. Stop on a mismatch and leave visibility unchanged. Fetch `main` before changes and fast-forward only when safe. Preserve local work and stop synchronization on divergence or an unexpected destination.
- Validate changes locally with the targeted checks in `docs/build.md`. Use the [public-only GitHub Actions workflow](docs/automation.md) for comprehensive tests. Keep paid services out of this workflow.
- After committing, fetch again. Review all outgoing commits, identities, files and images for sensitive or unrelated content. Use the verified GitHub noreply address. Exclude credentials, personal information, private paths and hostnames, actual usage data, local settings, executables, test output and unrelated work.
- Automatically push only the reviewed `main` branch to `origin/main` after checks pass. Verify the local, upstream and GitHub tips match. Never force-push or include tags, other branches or releases in routine synchronization. If blocked, keep commits local and report pending synchronization.
