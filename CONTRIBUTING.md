# Contributing to JAM Codex Pacer

Start a branch from current `main`. Choose the [Windows build guide](docs/build.md) or [Linux build guide](docs/linux.md) for prerequisites, commands and desktop checks. You can build and run the automated tests without Codex credentials. A normal app launch can read usage for the signed-in account, so use the test commands with fictional readings for development.

## Project layout

- `src/` holds the shared C# calculations and reader, Windows WPF code, XAML, manifest and single theme catalog. Keep Windows-only types out of shared code.
- `src/Linux/` holds the Mono engine entry point and GTK interface. Update the explicit build inputs when adding shared code or Python modules.
- `tests/` includes shared checks, Windows desktop tests and Linux fixtures. Keep credentials, real balances, settings and private paths out of fixtures and screenshots.
- `tools/` builds the platform folders. The build scripts write runnable copies under `dist/windows/JAM Codex Pacer/` and `dist/linux/JAM Codex Pacer/`. Each launcher travels with its `App/` directory. Keep generated builds out of commits.

## Before opening a pull request

1. Run the platform checks. For shared behavior test both platforms where available. Include a regression test for a fix.
2. Build from a clean checkout and check the output away from the source directory. Verify the offline manual and all images. Keep the release manual aligned with published downloads.
3. Review `git diff --check` and the staged changes. Open a pull request against `main` describing the user impact, test results by platform, and any remaining gaps. For visible changes include only reviewed screenshots made with sample data.

Maintainers handle release publishing. No hosted workflow is needed.
