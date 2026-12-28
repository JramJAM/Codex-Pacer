# Pacer automation

Pushes to main, pull requests to main, Monday checks and manual runs test both platforms. For a development build, choose **Actions → Pacer → Run workflow** on main. Each native job lists the verified package and its SHA-256 in the run summary. Archives are temporary. To keep a local copy, follow the [Windows](build.md) or [Linux](linux.md) build guide.

Every job requires the original repository ID and name, public visibility and an explicit false private flag in the event. Only standard Ubuntu and Windows runners are used. Do not rerun old public events after changing visibility. Disable Actions before any such transition and cancel outstanding runs. The workflow uses no Actions artifact uploads or dependency caches.

The Windows job tests WPF on a private desktop. Linux runs the shared checks and GTK tests under X11 and headless Weston, then repeats the scaled X11 checks on an extracted copy. ShellCheck and Bandit run with the Linux checks. CodeQL reports workflow, Python and C# findings in code scanning. C# analysis runs without a project file or build and may miss type information. Review alerts separately from build results.

The weekly check compares each action commit with its latest stable release. Review upstream changes before updating all matching pins together. No bot merges changes. OS libraries come from the runner and Ubuntu repositories. For local checks run the following from the repository with Python 3.11 or newer and PyYAML.

```sh
python3 -B .github/check_actions.py
python3 -B .github/test_release.py
```

Only an explicitly requested new eight-digit calendar date tag on current main starts publication. Follow the [release preparation checks](build.md#source-code-and-release-packages) first, including screenshot privacy and upgrade review. Both jobs upload to one unpublished draft. Publication requires matching source, both packages and verified digests. The final step checks public downloads. A failed public download check requires investigation because publication has already occurred.

Existing releases, matching drafts and moved tags require manual review. For a requested same-day update, preserve the existing release URL and unrelated assets. Never retag automatically or remove a draft to bypass a failure.
