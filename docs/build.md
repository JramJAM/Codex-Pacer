# Build and check JAM Codex Pacer

Use 64-bit Windows 11 with Windows PowerShell 5.1 and .NET Framework 4.8 or later. The build uses the Windows Framework C# 5 compiler, WPF, Windows Forms and Windows metadata. It downloads no packages.

Quit any running copy. Move any old `App/` build aside before rebuilding. Extract upgrades to a fresh folder and keep the existing user profile. In the project folder run the following commands from PowerShell.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\build.ps1 -Test
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\build.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tests\Portable.ps1
& '.\dist\windows\JAM Codex Pacer\JAM Codex Pacer.exe'
```

The policy option applies only to that PowerShell process. Build from a trusted local checkout. The second command creates the standalone executable in `dist/windows/JAM Codex Pacer/` with its icon and dashboard embedded. Keep the accompanying `app/` folder for the license and illustrated manual. To refresh a legacy root executable as well, add `-RootCopy` to the build command. This replaces that executable. If the root executable starts at sign-in, keep it until you switch. Clear **Start with Windows** in the old copy, quit with **Ctrl+Q**, launch the new executable under `dist/windows/` and turn **Start with Windows** back on. A normal build leaves the old executable and startup entry untouched.

The third command checks that the final executable includes the required views and the separate default collection matches the source byte for byte. It also checks the manual images without launching a live reader. Pass `-Directory` with the path of a relocated copy to repeat that check. The final command starts the actual application.

The tests use temporary storage and fictional readings. They check sign-in registration in a disposable registry key, leaving Windows startup settings alone. They open a short-lived dashboard, switch between light and dark, reopen the dashboard with a saved preference, and simulate changes to contrast, scaling and connectivity. For manual inspection set `PACER_TEST_IMAGES` to a fresh empty folder before running the tests. Review the captured sample screens before using them and remove temporary files afterwards.

When a test host already runs the whole suite on a private Windows desktop without a pointer, set `PACER_TEST_PRIVATE_DESKTOP=1` in that host. This lets WPF capture the mouse for the Settings popup and the compact card’s Space key using a move message local to the test window. The flag does not create a desktop or redirect system input. Leave it unset for ordinary desktop tests.

## Source code and release packages

Build both platforms from the same reviewed commit. Run `git -c core.autocrlf=false archive -o ../pacer-source.zip HEAD` with an unused output path outside the checkout. Extract into a fresh folder before building. Use the whole snapshot so it includes the launcher, build scripts, license, resources, tests and both build guides. Git expands the commit ID in `tools/source-url.txt` when archiving a commit. Both builders append the resulting source ZIP link to the packaged manual. Ordinary working copies omit this link because they can contain uncommitted edits.

Use **MIT + Commons Clause** for the license and **source-available** for the distribution model. Keep both notices together in the license file. The source headers use `LicenseRef-MIT-Commons-Clause` for these combined terms.

For each release, archive the entire freshly built `JAM Codex Pacer` folder. Verify that the Windows ZIP and Linux tar.gz each contain an unchanged `app/LICENSE` beside `app/README.md`. Check that each manual links to `https://github.com/JramJAM/Codex-Pacer/archive/<full-commit-id>.zip` for the exact build commit. Preserve the Linux launcher's executable bit.

Tag that commit and place the same source link beside the binary downloads in the release notes. Verify the public source download includes all build inputs and matches the reviewed snapshot. Keep the corresponding source available at no charge for as long as the binaries are offered, including when replacing a same-day build. If distributing elsewhere, provide the matching source alongside the binaries there too. Keep old source snapshots available for earlier recipients.

## Theme resources

Both portable builds ship the reviewed [JAM Themes collection](../assets/JAM%20Themes.json) in lowercase `app/assets/`. Build distributions in a clean directory so the packaged asset matches the source byte for byte. Rebuilding an existing installation preserves its editable collection, including an intentional deletion. Pacer never reads a Theme Builder installation or profile.

Read the installed `app/assets/JAM Themes.json` and `%LOCALAPPDATA%\JAM Codex Pacer\User Themes.json` independently at startup and each time the picker opens. The personal file first appears on a successful import. The current appearance stays in `appearance-v2.txt`. Leave the retired `themes.json`, `color-themes.json` and `appearance.txt` untouched. Pacer never regenerates missing libraries.

Use [the fictional test collection](../tests/themes.json) and a disposable installation and profile. Removing a variant edits its owning file, including installed defaults. Replace the installed file and verify the picker reflects new names, colors and membership. Check the personal file remains unchanged. Repeat with missing, damaged and read-only files. A stale editor must not overwrite a newer file or delete a newly overridden default.

Import a standalone theme or collection. Pacer skips unchanged defaults and existing personal IDs. A different personal version takes priority over an installed ID, ignoring case. Each file needs unique IDs. Each theme needs a name, light or dark appearance, five RGB swatches and the 40 role references. Check both current and legacy version 2 documents. Files are UTF-8 JSON up to 16 MiB. Saving normalizes legacy fields, preserves unrelated metadata and writes the JramJAM profile URL in the top-level `Source` field.

Export a single variant, linked versions together and separately, and the whole library. Include a pair spanning both files. Check that a combined export starts with Light, split files preserve both link IDs, and a complete export contains each visible ID once. Open each in Theme Builder. Choose unused filenames to avoid overwriting an existing file.

## Daily allowance time

Open **Settings** with the gear beside the color palette in either dashboard mode. **Start with Windows** shows the current sign-in setting. Select it to turn it on or off. If Pacer cannot verify the startup entry, it shows **Unavailable** and leaves the entry alone.

Select **Always on top** in **Settings** to keep both the dashboard and Compact Mode above ordinary windows. It starts off and Pacer remembers your choice across restarts.

Click **Mini** or **Compact** to keep the dashboard open alongside the widget. Shift-click the button or focus it and press **Shift+Enter** to show only the widget. Verify that switching pace on either window updates both and that hiding and restoring the dashboard leaves the separate card in place.

Choose **Close Compact** to close just the separate card, even when it is locked. The card’s return arrow or Escape also ends the two-window session and brings back the dashboard. Closing the dashboard quits Pacer. A separate card never opens automatically at startup.

Choose **Lock Compact Mode** in the dashboard’s gear menu or the tray menu. Both checkmarks follow the same preference in `compact-lock.txt`, which starts off. While locked, the card stays above ordinary windows and updates in place. The return arrow disappears and clicks and drags pass through to the window behind it, even at 100% opacity. The dashboard stays interactive and keeps its own **Always on top** setting.

Clear the tray checkmark to unlock in place. To reach Settings without using the card, choose **Open JAM Codex Pacer** in the tray or launch Pacer again while it is running. Both open the dashboard when the card is locked. A first launch still restores the last view and lock. The Windows tests check the native input target against a separate process at 100% and 75% opacity.

Choose **Daily allowance time** to open the editor. **Automatic** uses the local time of the Codex weekly reset. For **Custom**, choose an hour, minute and AM or PM in the dashboard or tray editor. Check that typing `9am` displays 9:00 AM and that `245pm`, `1445` and `14:45` all display 2:45 PM. Press Enter or choose **Save**. Pacer stores the time in `allowance-time.txt` alongside the other preferences. **Cancel** leaves the setting unchanged.

Verify that **Save** updates **Next allowance** immediately in Daily Allowance and survives a restart. The clock only affects daily budgeting. Each complete local day gets equal weight. Partial periods at the beginning and end of the Codex week get proportional shares. Changing the time retains spending since the last cutoff. A new period starts with the first successful reading after the cutoff. A skipped local minute moves to the next valid minute and a repeated minute uses the later occurrence. The exact weekly reset always takes priority.

Hover over **Daily Allowance** or give the button keyboard focus. Its tooltip shows the day's equal share or base pace, rollover points and weekly stop percentage. Check it in both modes. An expired, missing or stale reading should show no amounts. Moving focus away should dismiss the hint without switching modes.

## Rollover Mode

The **+** appears outside the upper-left edge of the Daily Allowance dial on the main dashboard only with a current reading and an opening average strictly above 100 ÷ 7 points per day. Compare before rounding. At exactly that rate or below it, including 9 points per day, the button disappears and the saved choice stays inactive until the next eligible day. Spending during the day does not change eligibility.

The filled button means Rollover Mode is on. It starts off and is saved in `rollover.txt`. Compact Mode shows the same allowance without a toggle. Weekly Pace is unaffected.

With Rollover Mode off, Pacer divides the opening balance over the remaining days as usual. Turn it on to use earlier days’ unspent points today. When ahead at the start of the day, Pacer reserves 100 ÷ 7 points for each later full day and a proportional share for a partial final day. When on pace or behind, it continues to divide the opening balance across the remaining periods. Switching the setting keeps the same reading and spending since the cutoff.

With 100% remaining at the start of day four, check for 25 points left and **Stop at 75%** when off, then 57.1 and **Stop at 42.9%** when on. After spending 30 points, Compact Mode keeps the original **Next allowance** line and shows 27.1 points left with rollover on. Check both views at larger text scales. The button, including its focus outline, should stay clear of the moving ring tip. Switching it should leave the window, dial and other controls in place.

## Live checks

Check the ring in the dashboard and Compact Mode. The moving end should show an upright **+** clockwise or **−** counterclockwise. At exactly zero or without a reading, expect an empty track. In Daily Allowance the reverse arc shows the overage as a fraction of today’s share, capped at one turn. The center still reads zero points left. Weekly Pace continues to fill at ±10.

In **Settings → Forecast refresh**, choose 5, 15, 30 or 60 seconds. A new profile starts at 60 seconds. Check that the selection applies immediately and survives a restart in `forecast-interval.txt`. The timer recalculates the forecast from the last reading. It does not increase the frequency of Codex usage checks.

With either tray icon selected, check the four tooltip lines in both modes. Expect the app name, Daily Allowance, Weekly Pace and a weekly forecast. A projected shortfall shows the local weekday and time plus the gap before reset. Check the time against the dashboard with both 12-hour and 24-hour regional formats. Windows may abbreviate labels to fit. Check that a failed reading clears the projection.

Use **Hide to tray** or Escape on the dashboard to keep Pacer running. Restore it from the tray, then close the dashboard with **X** and verify that the process exits and the tray icon disappears. Closing the color picker should leave the dashboard open.

In Compact Mode, use the curved arrow beside the update time or press Escape to restore the dashboard. Check that the saved position returns and the rest of the card still switches modes and supports dragging.

Open **Settings** on the dashboard and move down to **Compact Mode opacity**. Drag the slider or use Left and Right for one percentage point, Page Up and Page Down for five, and Home and End for 50% and 100%. Check that the percentage changes while the menu stays open and the dashboard stays fully opaque. The default is 100%. Pacer saves the value in `opacity.txt`. Check that Compact Mode uses the new opacity, including after a restart, with no slider on the card. Return to the dashboard and verify full opacity.

The dashboard uses the minimum height for its current contents. Check that it cannot be resized or maximized, even after restarting with older window settings. With an ahead-of-pace reading, the forecast ending in **last until reset** should fit on one line. Longer forecasts can wrap. Verify that Daily Allowance keeps the same width and that the footer stays reachable with enlarged text.

Launch the executable with `--tray` to test the hidden sign-in path. A second `--tray` launch should exit quietly, while a normal launch should open the existing dashboard.

For a live check sign in separately through Codex, launch Pacer, verify a successful refresh and test reopening from the notification area. Pacer uses the [Codex app-server rate limits request](https://learn.chatgpt.com/docs/app-server#6-rate-limits-chatgpt) over standard input and output. It starts a local server for each check and closes it after reading the weekly window. Keep live screenshots and saved balances private.

## Color themes

The palette button opens **Color themes**. Verify System Default above the alphabetically sorted cards. Each reciprocal light/dark pair shares one card. Use Tab and Space on its sun or moon to preview the other version without applying it. Check the footer and check mark separately. Only the visible active variant has a check mark. Click the card, press Enter or Space on it, or navigate with arrows, Home and End to apply a choice. Done and Escape keep it. Removing the selected variant restores System Default.

The toolbar sun or moon indicates the current appearance. Click to switch between linked versions, or to select the opposite manual mode when there is no valid partner. Right-click or Shift-click to follow Windows again. High contrast overrides custom colors. Verify that mode changes reset previews and reopening the picker starts every pair in the current mode.
