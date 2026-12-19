# Build and check JAM Codex Pacer

Use 64-bit Windows 11 with Windows PowerShell 5.1 and .NET Framework 4.8 or later. The build uses the Windows Framework C# 5 compiler, WPF, Windows Forms and Windows metadata. It downloads no packages.

Quit any running copy. Move any old `App/` build aside before rebuilding. Extract upgrades to a fresh folder and keep the existing user profile. In the project folder run the following commands from PowerShell.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\build.ps1 -Test
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\build.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tests\Portable.ps1
& '.\dist\windows\JAM Codex Pacer\JAM Codex Pacer.exe'
```

The policy option applies only to that PowerShell process. Build from a trusted local checkout. The second command creates the standalone executable in `dist/windows/JAM Codex Pacer/` with its icon and dashboard embedded. Keep the accompanying `app/` folder for the illustrated manual. To refresh a legacy root executable as well, add `-RootCopy` to the build command. This replaces that executable. If the root executable starts at sign-in, keep it until you switch. Clear **Start with Windows** in the old copy, quit with **Ctrl+Q**, launch the new executable under `dist/windows/` and turn **Start with Windows** back on. A normal build leaves the old executable and startup entry untouched.

When staging a reviewed commit from Git, run `git -c core.autocrlf=false archive -o pacer-source.zip HEAD -- .gitattributes tools src README.md docs/screenshots tests` with an unused output path. Extract into a fresh folder before building. Automatic line ending conversion during export can alter the JSON even with the repository attributes present.

The third command verifies the final executable's embedded catalog against `tests/catalog.sha256`, other resources and manual images without launching a live reader. Pass `-Directory` with the path of a relocated copy to repeat that check. The final command starts the actual application.

The tests use temporary storage and fictional readings. They check sign-in registration in a disposable registry key, leaving Windows startup settings alone. They open a short-lived dashboard, switch between light and dark, reopen the dashboard with a saved preference, and simulate changes to contrast, scaling and connectivity. For manual inspection set `PACER_TEST_IMAGES` to a fresh empty folder before running the tests. Review the captured sample screens before using them and remove temporary files afterwards.

## Theme resources

The build embeds `src/modern-color-schemes.json` once, along with the WPF views and shared controls. Replace the complete file with a compatible schema 2 collection, then rebuild. No sidecar files or separate theme application are required. The catalog resolves role references against each theme’s five swatches and keeps JSON array order. Keep IDs stable for saved selections.

`ThemeColors` translates the roles into shared brushes. Use the original graphic accent with a contrasting palette outline where needed. The system path uses Windows resources and handles manual light/dark choices separately. The tests compare every custom role and swatch with the embedded collection, exercise the picker and check invalid data, high contrast, persistence and system restoration.

## Daily allowance time

Open **Settings** with the gear beside the color palette in either dashboard mode. **Start with Windows** shows the current sign-in setting. Select it to turn it on or off. If Pacer cannot verify the startup entry, it shows **Unavailable** and leaves the entry alone.

Select **Always on top** in **Settings** to keep both the dashboard and Compact Mode above ordinary windows. It starts off and Pacer remembers your choice across restarts.

Choose **Daily allowance time** to open the editor. **Automatic** uses the local time of the Codex weekly reset. **Custom** accepts a local time in one field. Type an hour alone or include two minute digits with or without a colon. For example, enter `2` for 02:00 or `1430` for 14:30. Press Enter or choose **Save**. Pacer stores the time in `allowance-time.txt` alongside the other preferences. **Cancel** leaves the setting unchanged.

Verify that **Save** updates **Next allowance** immediately in Daily Allowance and survives a restart. The clock only affects daily budgeting. Each complete local day gets equal weight. Partial periods at the beginning and end of the Codex week get proportional shares. Changing the time retains spending since the last cutoff. A new period starts with the first successful reading after the cutoff. A skipped local minute moves to the next valid minute and a repeated minute uses the later occurrence. The exact weekly reset always takes priority.

## Live checks

Check the ring in the dashboard and Compact Mode. The moving end should show an upright **+** clockwise or **−** counterclockwise. At exactly zero or without a reading, expect an empty track. In Daily Allowance the reverse arc shows the overage as a fraction of today’s share, capped at one turn. The center still reads zero points left. Weekly Pace continues to fill at ±10.

In **Settings → Forecast refresh**, choose 5, 15, 30 or 60 seconds. A new profile starts at 60 seconds. Check that the selection applies immediately and survives a restart in `forecast-interval.txt`. The timer recalculates the forecast from the last reading. It does not increase the frequency of Codex usage checks.

With either tray icon selected, check the four tooltip lines in both modes. Expect the app name, Daily Allowance, Weekly Pace and a weekly forecast. A projected shortfall shows the local weekday and 24-hour time plus the gap before reset. Windows may abbreviate labels to fit. Check that a failed reading clears the projection.

Use **Hide to tray** or Escape on the dashboard to keep Pacer running. Restore it from the tray, then close the dashboard with **X** and verify that the process exits and the tray icon disappears. Closing the color picker should leave the dashboard open.

In Compact Mode, use the curved arrow beside the update time or press Escape to restore the dashboard. Check that the saved position returns and the rest of the card still switches modes and supports dragging.

In Compact Mode, use the slider beside the checkerboard at the bottom right. Tab from the return button to the slider. Verify that arrow keys adjust opacity by one percentage point, Page Up and Page Down by five, and Home and End select 50% and 100%. Changes should apply immediately without moving the card or switching modes. The first setting is 100%. Pacer saves the compact value in `opacity.txt`. Check that restarting in Compact Mode restores it and returning to the dashboard restores full opacity.

The dashboard uses the minimum height for its current contents. Check that it cannot be resized or maximized, even after restarting with older window settings. With an ahead-of-pace reading, the forecast ending in **last until reset** should fit on one line. Longer forecasts can wrap. Verify that Daily Allowance keeps the same width and that the footer stays reachable with enlarged text.

Launch the executable with `--tray` to test the hidden sign-in path. A second `--tray` launch should exit quietly, while a normal launch should open the existing dashboard.

For a live check sign in separately through Codex, launch Pacer, verify a successful refresh and test reopening from the notification area. Pacer uses the [Codex app-server rate limits request](https://learn.chatgpt.com/docs/app-server#6-rate-limits-chatgpt) over standard input and output. It starts a local server for each check and closes it after reading the weekly window. Keep live screenshots and saved balances private.

## Updating the theme catalog

This application owns `src/modern-color-schemes.json`. Builds and tests use the local file. For an explicitly requested change, review the diff for theme order, stable IDs and compatibility with saved choices. After review, record the SHA-256 of the exact file in `tests/catalog.sha256`. Run the Windows and Linux checks and verify every theme loads in order.

## Color themes

The palette button beside the light/dark switch opens a modal list. Keep System Default first, then the catalog in order with descriptions and five swatches. Click or use arrows, Home or End to save a choice immediately. Done and Escape retain it.

Show the current appearance, including for custom themes. The sun means light and the moon means dark. The tooltip and accessible name describe the opposite mode that clicking will activate. Use System Default when the requested mode matches the desktop. Remember the opposite mode across restarts. In high contrast, the button clears overrides while keeping contrast active.
