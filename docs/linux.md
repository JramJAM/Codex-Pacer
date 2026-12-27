# Linux development and local testing

JAM Codex Pacer has one repository. The Windows build still uses [WPF and the Windows launcher](build.md). The Linux build runs a GTK 3 desktop application and one private Mono child process. The Linux build compiles the same C# budget, weekly pace, forecast, display, alerts, theme catalog, saved choices and read-only Codex protocol that Windows uses. The processes exchange commands and display values through pipes. No service or listening port is required.

## Build and run

Use a clean checkout or the [byte-preserving archive procedure](build.md) when preparing sources on Windows. Run `./tools/build-linux.sh test` to check the personal theme library and verify that the engine contains no bundled JSON. Running the Python UI checks alone does not perform that binary check.

Use a graphical Linux session with a session D-Bus, or WSL 2 with WSLg. The development target tested here is Ubuntu 26.04 on x86-64 with Mono 6.14, Python 3.14, GTK 3.24, PyGObject and Pycairo. Use the distribution's Python so it can import the GTK bindings. On Ubuntu, the build and test dependencies can be installed with

```sh
sudo apt install mono-devel python3-gi python3-cairo python3-gi-cairo gir1.2-gtk-3.0 dbus-daemon
```

On Ubuntu 24.04 and derivatives, `mono-mcs libmono-system-web-extensions4.0-cil` can replace `mono-devel` in that command. The build and desktop checks also passed on Zorin OS 18.2 with Mono 6.8, Python 3.12 and GLib 2.80.

From the repository root in Linux, run

```sh
./tools/build-linux.sh
"./dist/linux/JAM Codex Pacer/jam-codex-pacer"
```

Move any old `App/` build aside before rebuilding. Extract upgrades to a fresh folder and keep the existing user profile.

The build stages a standalone directory at `dist/linux/JAM Codex Pacer/`. The launcher runs the Python modules and managed engine in `app/Linux/`. Keep the whole directory together. The repository launcher `./jam-codex-pacer` runs the same built files and retains its existing sign-in path. To switch, disable **Start at sign-in** in the old copy, quit, start the portable launcher and enable the option again. Rebuild after changing any source, resources or manual files. Run without elevated permissions. If a ZIP extraction lost the executable bits, run `chmod +x jam-codex-pacer tools/build-linux.sh` first.

For distribution, follow the [source and release package checks](build.md#source-code-and-release-packages). Include `app/LICENSE` and verify the link to the matching source in `app/README.md`.

For live readings, sign in separately with the Linux Codex CLI. Its executable must be named `codex` and be in an absolute directory on the desktop session's PATH. WSL uses the Linux account environment. Pacer does not import Windows sign-in files. Missing or unavailable usage is reported in the dashboard. F5 requests a fresh check. Successful checks repeat about once per minute, with a two-minute retry after an error.

## Desktop behavior

- Choose Daily Allowance or Weekly Pace. Weekly Pace uses the time remaining in the full seven-day window.
- Hover over **Daily Allowance** on the dashboard or move keyboard focus to it to see today's share, rollover points and stop percentage. The breakdown stays available in Weekly Pace. A missing or outdated reading shows a short message instead of amounts.
- On the dashboard in Daily Allowance, use the small **+** outside the top left of the ring to toggle **Rollover Mode**. It appears only with a current reading when the unrounded opening average is greater than 100 ÷ 7 points per day. At or below that rate the saved choice stays inactive. The filled button means it is on. You can also Tab to the button and press Space. The choice starts off and is saved in `rollover.txt`. Compact Mode shows the same allowance without a toggle. The moving sign on the ring still shows the direction of the balance.
- Rollover Mode makes any surplus at the start of the day available today, reserving the usual share for each later day. For example, with 100 points at the start of day four and four equal days left, today's allowance changes from 25 to 57.1 points. The stop point changes from 75% to 42.9%. Spending reduces the amount left without moving that stop point. When you start the day on pace or behind, the normal allowance still applies. Switching uses the last reading and leaves Weekly Pace unchanged.
- Check both cards for an upright **+** or **−** at the moving end of the ring. The sign disappears at zero or without a reading. Daily Allowance runs counterclockwise after the stop point, reaching a full ring at one daily share over budget. Points left stay at zero. Weekly Pace continues to fill at ±10.
- Open **Settings** with the gear beside the color palette. **Start at sign-in** shows the current setting. Select it to turn it on or off. If Pacer cannot verify the autostart entry, it shows **Unavailable** and leaves the entry alone.
- Select **Always on top** in **Settings** to ask the desktop to keep both the dashboard and Compact Mode above ordinary windows. It starts off and Pacer remembers your choice across restarts. Some window managers and Wayland compositors may ignore this request.
- Choose **Forecast refresh** in **Settings** to recalculate the forecast every 5, 15, 30 or 60 seconds from the last reading. The default is 60 seconds. The interval is saved in `forecast-interval.txt` independently of the Codex usage check schedule.
- The tray tooltip shows the app name, Daily Allowance, Weekly Pace and a weekly forecast in either mode. For an early depletion, check the local weekday, time in the dashboard’s regional format and gap before reset. StatusNotifier supplies the title separately from the three lines of detail. The panel controls how much text is visible.
- **Show points on tray icon** in the tray menu and the dashboard change the same saved setting. With the option cleared, the icon shows a clock. On Wayland a panel can display the exported D-Bus menu directly. If it only requests a context menu, Pacer opens Settings on the dashboard. That request lacks the parent surface and pointer event needed to place a popup at the panel.
- Choose **Daily allowance time** from **Settings** in either mode. **Automatic** follows the local hour and minute of the weekly reset. For a different daily start, choose **Custom** and pick the hour, minute and AM or PM. Check that typing `9am` displays 9:00 AM and that `245pm`, `1445` and `14:45` all display 2:45 PM. Press **Enter** or choose **Save**. The choice stays in effect across restarts. **Cancel** keeps the previous setting. If Codex resets the week sooner, that reset comes first.
- Compact Mode opens a borderless card. Click the card or press Space or Enter while the card has focus to switch modes. Drag the card to move it. The curved arrow beside the update time returns to the dashboard, as does Escape. Ctrl+Q quits.
- To keep both windows open, hold **Shift** while choosing **Compact Mode** on the dashboard, or focus the button and press **Shift+Enter**. The dashboard and card share one reading and the same settings. Hide or minimize the dashboard to leave the card in place. The tray icon or another normal launch brings back the dashboard without closing the separate card.
- Choose **Close Compact** on the dashboard to close only the separate card. The card’s return arrow, Escape or window close command also brings back the dashboard and ends the two-window session. Closing the dashboard still quits Pacer. The next launch restores the dashboard alone. Without Shift, **Compact Mode** still replaces the dashboard and opening the dashboard again closes the card.
- Choose **Lock Compact Mode** in **Settings** or the tray menu to keep the card visible and updating while clicks and drags pass through to the window underneath. Pacer hides the return arrow and asks the desktop to keep the locked card on top. The dashboard still works normally. The lock starts off and is saved in `compact-lock.txt` separately from **Always on top**. Placement, stacking and input routing depend on the window manager or compositor.
- Clear **Lock Compact Mode** in the tray menu to unlock the card in place. Without a tray, launch Pacer again while it is running. A second normal launch or **Open JAM Codex Pacer** from the tray brings a locked card back to the dashboard. Open **Settings** to clear the lock there. A first normal launch restores the last view, including a locked card.
- In the dashboard, open **Settings** and adjust **Compact Mode opacity**. The percentage beside the label changes as you drag the slider. You can also Tab to the slider and use the arrow keys for one percentage point at a time. It starts at 100% and saves the selected value from 50% to 100% in `opacity.txt` with the other preferences. The dashboard stays fully opaque. Without desktop compositing, the card stays opaque and remembers the setting for when compositing is available.
- Pacer remembers the last view. The dashboard sizes itself to fit the Weekly Pace forecast ending in **last until reset** on one line and uses the minimum height for the current content. Longer forecasts can wrap. Resizing and maximizing are disabled. Pacer ignores previously saved sizes and maximized states. X11 also saves separate dashboard and widget positions and fits them to an available work area. Native Wayland gives placement to the compositor. It may choose a different position on every launch. To use X11 placement on a desktop with XWayland, run `GDK_BACKEND=x11 "./dist/linux/JAM Codex Pacer/jam-codex-pacer"`.
- Closing the dashboard quits Pacer. With a StatusNotifier host or an X11 notification area, use **Hide** to keep running and the panel icon or a second launch to reopen. Without a host, the button reads **Minimize** and `--tray` shows it after a short wait. Panel menus and notification delivery depend on the desktop.
- Launching Pacer again with a visible or minimized primary compact card returns to the dashboard. This also recovers a card minimized without a tray on Wayland. A repeated `--tray` launch leaves the view alone. A separate compact card stays open alongside the restored dashboard.
- System Default follows GTK. Light and Dark are GTK preferences, so the theme must support the requested variant. High Contrast takes precedence over custom themes.
- Preferences live under `$XDG_CONFIG_HOME/jam-codex-pacer` (default `~/.config/jam-codex-pacer`). Budget and placement use `$XDG_STATE_HOME/jam-codex-pacer` (default `~/.local/state/jam-codex-pacer`). Start at sign-in creates an XDG autostart entry pointing to the current launcher. Disable it before moving the checkout.

## Local checks

The GTK checks simulate both signal APIs and verify that the launcher exits cleanly on SIGTERM using the installed bindings. Some distributions expose the GLibUnix namespace but provide signal handling only through `GLib.unix_signal_add`.

```sh
./tools/build-linux.sh test
env -u DISPLAY GDK_BACKEND=wayland python3 -B tests/linux/check.py
GDK_BACKEND=x11 GDK_DPI_SCALE=1.5 python3 -B tests/linux/check.py
```

The first command builds and runs shared C# checks and the GTK workflow. The second requires a Wayland socket and disables X11 for the test. The third repeats the desktop checks with enlarged text on X11. The tests report the actual GTK display type and check it against the requested backend. Tests create a temporary home, private D-Bus session, fictional Codex process and separate XDG directories. They exercise both modes, errors and recovery, the theme catalog, settings, simulated gesture handlers and process restart. To inspect rendered samples, set `PACER_LINUX_IMAGES` to a new empty local directory. Remove the images after review.

For desktop verification, also check real pointer drags, panel menus, sign-in startup and notifications on the intended compositor. A simulated tray host cannot establish what a particular shell displays.

On an X11 desktop that supports **Always on top**, install `xprop` and run `GDK_BACKEND=x11 PACER_TEST_X11_ABOVE=1 python3 -B tests/linux/check.py` after building. This also verifies the window manager’s stacking state for both views and a Compact Mode restart.

To check the card’s native input area on X11, install `python3-xlib` and run `GDK_BACKEND=x11 PACER_TEST_X11_INPUT=1 python3 -B tests/linux/check.py`. The test queries the X server for a visible outline and an empty input area while locked, then checks that unlocking restores the area. On the target desktop, verify that an application behind the card receives clicks and drags and that the tray checkmark follows the gear setting.

## Color themes

The GTK appearance toolbar and modal picker live in `src/Linux/appearance.py`. The palette button opens System Default and any personal themes. Use **Add/remove themes** beside **Done** to import a [schema 2 theme or collection](build.md#theme-resources) or confirm removal of an imported theme. Linux stores its copy in `themes.json` in the XDG preferences directory. Removing the active theme restores System Default. Clicking or using arrows, Home or End applies and saves immediately. Done and Escape keep the current choice. The sun/moon switch requests a GTK light or dark variant.

Show the current appearance, including for custom themes. The sun means light and the moon means dark. The tooltip and accessible name describe the opposite mode that clicking will activate. Use System Default when the requested mode matches the desktop. Remember the opposite mode across restarts. In high contrast, the button clears overrides while keeping contrast active.
