# JAM Codex Pacer

## Overview

JAM Codex Pacer helps you spread your Codex usage across the week. **Daily Allowance** gives you a budget for today. **Weekly Pace** shows whether you’re using your weekly balance faster or slower than an even pace. Keep the full dashboard open, switch to a small desktop widget or follow your points in a supported system tray.

**Closing the dashboard quits Pacer.** To keep checking usage in the background, choose **Hide to tray** on Windows or **Hide** on Linux. If your Linux desktop has no compatible tray, choose **Minimize**.

Pacer reads usage without changing your account. It cannot pause Codex, buy credits or use a reset. Other limits, such as a shorter usage window, may still apply.

## System Requirements

You need an internet connection for fresh readings and a signed-in Codex account that reports a weekly limit.

- **Windows** — 64-bit Windows 11 with .NET Framework 4.8 or later. Install and sign in to Codex for Windows, or make sure the signed-in Codex command-line tool (`codex.exe`) is on your PATH.
- **Linux** — A graphical desktop with a D-Bus session, GTK 3, Python 3 with PyGObject and Cairo, and Mono with System.Web.Extensions and System.Drawing. Install the Linux Codex command-line tool and sign in. The `codex` command must be on your desktop session’s PATH. In WSL, sign in separately inside Linux. The Linux app was tested on 64-bit Ubuntu 26.04 under WSL 2.

## Installation

Open the [latest JAM Codex Pacer release](https://github.com/JramJAM/Codex-Pacer/releases/latest). Under **Assets**, choose the package for your system. Skip the source code archives. Extract the entire package and keep the launcher beside the **app** folder. Both downloads include this guide in **app/README.md**.

**Upgrading or moving Pacer?** First turn off **Start with Windows** or **Start at sign-in** in your old copy if enabled. Press **Ctrl+Q** in Pacer to quit. Extract the new copy to a fresh folder and open it there. Pacer keeps your plan and preferences in your user profile on that system. The dashboard now sizes itself, so it ignores older saved sizes and maximized states. Open the **Settings** gear to turn startup back on if desired.

### Windows

1. Download the **JAM Codex Pacer Windows ZIP**.
2. Right-click the ZIP, choose **Extract All** and select a destination.
3. Open the extracted **JAM Codex Pacer** folder and double-click **JAM Codex Pacer.exe**.

### Linux

1. Download the **JAM Codex Pacer Linux TAR.GZ**.
2. Install any missing runtime packages. On Ubuntu 26.04, run this in a terminal.

   ```sh
   sudo apt install mono-runtime python3-gi python3-cairo python3-gi-cairo gir1.2-gtk-3.0 dbus-daemon
   ```

   On Ubuntu 24.04 and Zorin OS 18.2, also install `libmono-system-web-extensions4.0-cil`.

3. Use your archive manager to extract the download into your home folder.
4. Open a terminal in the extracted **JAM Codex Pacer** folder and run the launcher as your regular user.

   ```sh
   ./jam-codex-pacer
   ```

## Getting Started

1. If Pacer opens as a small widget, select the curved arrow beside the update time or press **Esc** to return to the dashboard. Wait for **Updated** and the time of the latest check.
2. Choose **Daily Allowance** or **Weekly Pace** at the top of the dashboard. Daily Allowance is the default. Pacer remembers your choice when you quit. Switching keeps your daily plan intact.
3. Read the number in the circle. One point means one percentage point of your full weekly limit. Using one point takes a weekly balance of 66% down to 65%.

## How to Use

### Pace your day

In **Daily Allowance**, read **points left** in the circle. Use **Stop at** as your target for the weekly meter. The small vertical line on the bar marks that target.

Suppose it’s Saturday morning after 4 AM, your weekly balance is 66%, and your reset is Thursday at 4 AM. Five shares cover Saturday through Wednesday. Today’s share is **13.2 points**, so aim to leave **52.8%**. If Codex shows whole percentages, stop at about **53%** to leave a little room.

After three points of use, the weekly balance is 63% and you have 10.2 points left today. The examples below use sample data.

Look for the **+** at the moving end of the ring. The colored arc shrinks as you spend today’s share. At exactly zero the ring is empty and the sign disappears. You’ll see the same signs in Compact Mode.

![Dark mode with 10.2 points left today and the moon button beside the days remaining](docs/screenshots/allowance.png)

- **Next allowance** shows when your next share begins. By default, Pacer uses the weekly reset’s local time. In this example, Saturday’s share lasts until Sunday at 4 AM. Saturday and Sunday count whenever they fall within the plan.
- **Weekly reset** is the next reset reported by Codex. A new reset time starts a new plan.
- The first successful check each day divides the current balance among the remaining days, even if you first open Pacer in the afternoon. Earlier use is already reflected in that balance. With the same schedule, your target stays fixed across checks and restarts until the next allowance. Usage on other devices counts when Codex reports it.
- If you finish early, the savings are shared across the remaining days. If you go past the target, the next shares get smaller. In the final period you can use the remaining balance.

### Open Settings

Select the **gear** just left of the color palette on the dashboard. On Linux, look in the **Settings** row. If you’re using Compact Mode, press **Esc** or select the curved arrow first.

![Windows Settings menu showing startup off, Always on top on and Forecast refresh set to 60 seconds](docs/screenshots/settings.png)

- **Daily allowance time** opens the time editor.
- **Forecast refresh** lets you choose **5, 15, 30 or 60 seconds** between updates. The default is **60 seconds**. Changes take effect immediately and Pacer remembers your choice.
- **Start with Windows** or **Start at sign-in** controls automatic startup. Select it to switch between **On** and **Off**.
- **Always on top** keeps the dashboard and compact widget above ordinary windows. It starts off. Select it once to turn it on for both views and again to turn it off. Pacer remembers your choice when you hide it, switch views or restart. Some Linux desktops, especially on Wayland, may ignore this request.

### Choose when your daily allowance begins

1. Open **Settings** and choose **Daily allowance time**.
2. Choose **Automatic** to follow the weekly reset time, or **Custom** to set a recurring local time.
3. In **Custom**, type a time on the 24-hour clock. For example, `2` means 02:00, `930` means 09:30, and `1430` or `14:30` means 14:30. Press **Enter** or choose **Save**. **Cancel** keeps your previous setting.

![Daily allowance time with Custom selected and 14:30 in the time field](docs/screenshots/time.png)

In Daily Allowance, **Next allowance** updates immediately. Pacer remembers the time after you quit. If you change the time, Pacer recalculates today's target and keeps track of points already spent. If your time falls in a skipped hour when clocks change, Pacer uses the next valid minute. If the time occurs twice, it uses the later one.

If Codex resets the week before your chosen time, Pacer starts a new plan at the weekly reset. Each full day gets equal weight. A shorter period at either end of the week gets a proportional share. For example, if the week starts at 4 AM and you choose 4 PM, the first 12 hours count as half a day. Pacer waits for a successful reading before showing a new allowance. This setting leaves **Weekly Pace** unchanged.

### Know when to stop

**Stop for today** means you’ve reached or passed your daily target. If you go past it, the ring grows counterclockwise with a **−** at the tip. The center stays at **0 points left**. Read **points over** on the dashboard to see how far you went past your target. The ring fills completely when the overage equals one daily share. Pacer can ask your desktop to notify you when a check detects that you’ve crossed it while the window is hidden. Notifications depend on your desktop and notification settings. Leave extra room before a long task because readings can lag and the display rounds to tenths.

![Pacer showing that today's allowance was exceeded by 0.8 points](docs/screenshots/stop.png)

### Stay above zero with Weekly Pace

Select **Weekly Pace** to track the whole seven-day window. Aim to keep the number in the circle **above zero**. The vertical line on the weekly bar shows the balance you’d have left at an even pace. It moves from 100% to 0% over the 168 hours leading up to your Codex reset.

Pacer subtracts that target from your remaining weekly percentage. Halfway through the week the target is 50%.

| Weekly balance | Pace points | What to do |
| --- | --- | --- |
| 60% | +10.0 | You’re ahead. Keep some room above zero. |
| 50% | 0.0 | The warning starts here. Pause to build a cushion. |
| 45% | −5.0 | You’re below pace. Pause for about 8 hours and 24 minutes to reach zero. |

**Read the ring from the top.** It’s empty at zero. Follow the **+** clockwise when you’re ahead or the **−** counterclockwise when you’re behind. At **+5** or **−5** the ring is half full. At **+10** or **−10** it’s full. Beyond that, read the signed number in the center to see how far ahead or behind you are.

![Weekly Pace at +10 with a full ring and 60% remaining on the weekly balance bar](docs/screenshots/weekly.png)

This scale applies only to the Weekly Pace ring on the dashboard and in Compact Mode. The horizontal bar still shows your weekly percentage. In Daily Allowance, the ring measures the share you have left or how far you’ve gone over.

When you pause, your score rises by about 0.595 points per hour. For example, a six-hour break takes −3.0 to about +0.6 if no other usage is reported. If the weekly balance is empty, wait for the reset.

### Will your allowance last until reset?

In **Weekly Pace**, look for the forecast below the weekly balance bar on Windows or below the points circle on Linux. It uses your average usage since the start of the current seven-day window, including breaks. If you’re on pace or ahead, it says your allowance should last until reset. If you’re using it faster, it estimates the day and local time you’d run out and how early that would be.

In this example, you have 45% left halfway through the week. **If you keep using Codex at the same average rate**, you’d run out about 15 hours and 16 minutes before reset. **If you pause instead**, it would take about 8 hours and 24 minutes to get back to zero.

![Weekly Pace at −5 with the left half of the ring filled and a forecast of running out about 15 hours and 16 minutes early](docs/screenshots/behind.png)

The estimate changes as you work or take breaks. Pacer waits through the first minute of a new week before projecting a time. It also tells you when no usage has been reported or the allowance is empty. A failed or outdated reading hides the forecast until a fresh check succeeds.

The score and forecast update using the latest balance. To change how often Pacer recalculates them, open **Settings → Forecast refresh**. A shorter interval won’t make extra requests to Codex. Usage checks still run about once a minute. The daily boundary and switching modes don’t restart the week. At the weekly reset, Pacer waits for the new Codex reading.

While the dashboard is hidden, a check that takes you from above zero to zero or below can trigger a desktop notification. Staying below zero won’t repeat the alert. Only the selected mode sends alerts.

### Keep a compact widget on your desktop

Select **Compact** on Windows or **Compact Mode** on Linux, just left of **Refresh**. The small card shows your points, the latest check status and guidance for the selected mode. Read the stop percentage in Daily Allowance or the suggested pause when you’re below Weekly Pace.

![Windows compact widget showing Weekly Pace and the opacity slider at the bottom right](docs/screenshots/compact.png)

- **Click the points circle or the text** to switch between Daily Allowance and Weekly Pace. Hover to see which mode comes next. With the card focused, **Space** or **Enter** also switches modes.
- **Drag the card** with the left mouse button to move it without switching modes.
- **F5** checks usage immediately. Automatic checks continue while the widget is open.
- **Select the curved arrow** beside the update time or press **Esc** to return to the dashboard. **Ctrl+Q** quits. Pacer remembers which view to open next time.

### Adjust the widget’s transparency

Use the slider beside the checkerboard at the bottom right. Slide left to see more of the desktop through the widget, down to **50% opacity**. Slide right to make it fully opaque again at **100%**, the default. You can also press **Tab** to focus the slider and use the arrow keys to adjust it one percentage point at a time.

The change takes effect immediately. Pacer remembers the setting when you switch views or restart. The dashboard stays fully opaque.

![Linux compact widget showing Weekly Pace](docs/screenshots/linux-compact.png)

### Dashboard size and position

Pacer sets the width to fit the short Weekly Pace forecast on one line. It adjusts the height as you switch modes or when a longer forecast or warning needs more room. You can move the dashboard, but you can’t resize or maximize it. Choose Compact Mode for a smaller view.

Windows and Linux X11 remember the widget and dashboard positions separately. On Linux Wayland, your desktop chooses where windows open. If you use XWayland and want saved positions, quit Pacer, open a terminal in its folder and run `GDK_BACKEND=x11 ./jam-codex-pacer`.

### Check both readings from the tray

Hover over the points or clock icon in either mode. The tooltip shows the app name, **Daily Allowance**, **Weekly Pace** and the weekly forecast. For example, **Expected depletion Mon 11:43, 4h 36m before reset** means you’d run out on Monday at 11:43 local time if your average usage continues.

If you’re on track, look for **Should last until reset**. If a reading is unavailable, open the dashboard and choose **Refresh**. Windows may shorten the wording to fit. On Linux, your panel controls how much of the tooltip appears.

### Use the Linux dashboard

![Linux Weekly Pace dashboard with the points circle, forecast and settings](docs/screenshots/linux.png)

- Under **Settings**, select the palette to choose **System Default** or a bundled color scheme. Use the sun or moon to switch between light and dark. Light and dark variants depend on your GTK theme. High Contrast takes priority.
- Select **Show points on tray icon** for a number or clear it for a clock. Open the **Settings** gear and choose **Start at sign-in** to launch automatically on desktops that support startup entries.
- With a compatible panel icon, **Hide** or **Esc** from the dashboard hides Pacer while checks continue. Use the icon or run the launcher again to reopen it. The panel menu offers **Open JAM Codex Pacer**, **Refresh** and **Quit** where supported.
- Double-click the panel icon to return to the full dashboard from Compact Mode. Some panels send only one click. If yours does, use the curved arrow on the widget or press **Esc**.
- Without a compatible tray, the dashboard offers **Minimize**. Automatic startup opens Pacer visibly. Close the dashboard, choose **Quit** or press **Ctrl+Q** to stop monitoring.

### Choose a color theme

1. Select the **palette** button on the Windows dashboard or beside **Settings** on Linux, just left of the sun or moon.
2. Choose **System Default** or one of the 22 Modern Color Schemes. Each custom theme shows a description and five color swatches. Scroll to see more choices.
3. A checkmark shows your selection. The colors change immediately and Pacer remembers your choice. Select **Done** or press **Esc** to close **Color themes**.

![Themes showing preview cards, swatches and a checkmark on Concrete Sage](docs/screenshots/themes.png)

You can also use the arrow keys to move between cards, **Home** or **End** to jump to the first or last card, and **Space** or **Enter** to select it.

**System Default** follows your desktop appearance, including Windows app colors and accent changes. It’s selected on a fresh installation. Custom themes keep their own colors when Windows changes. Choose **System Default** again to resume following Windows immediately.

![The dashboard with Concrete Sage applied](docs/screenshots/custom.png)

The themes are built into Pacer. You can switch them offline without installing Modern Color Schemes. Windows contrast themes take priority. Windows controls the final appearance of notification banners, system error dialogs and parts of the title bar.

### Switch between light and dark on Windows

Use the button just left of **days left** for a quick switch using Windows colors. This leaves any selected custom theme. The **sun** means light mode is active. Select it to switch to dark. The **moon** means dark mode is active. Select it to switch to light. You can also press **Tab** to focus the button and **Space** or **Enter** to switch.

Pacer remembers your choice when you quit. Switch back to the mode Windows is using to follow Windows again. While a Windows contrast theme is active, this button clears your override and keeps the system contrast colors.

![Light mode with the sun button immediately left of the days remaining](docs/screenshots/light.png)

### Start with Windows

Open **Settings** and select **Start with Windows**. It’s off by default. The menu shows **On** when the startup entry is enabled for your Windows account.

At your next sign-in, Pacer starts checking usage in the background. Click its tray icon to open your last view or double-click to open the dashboard.

Select **Start with Windows** again to turn it off. Before moving the executable, turn startup off, quit Pacer, then open it from the new location and turn startup back on.

### Use the Windows tray

Look for Pacer near the Windows clock or under the hidden icons arrow. Hover over either icon to see both readings and the forecast.

Right-click Pacer and select **Show points on tray icon** to switch between the live number and the original clock. A checkmark means the number is on, which is the default. The change takes effect immediately. Pacer remembers your choice even when it starts hidden with Windows. Monitoring and notifications work with either icon.

![Pacer’s tray menu with Show points on tray icon checked](docs/screenshots/tray-menu.png)

When the number is on, it follows the mode you select on the dashboard.

- In **Daily Allowance**, the number shows how many points you have left today. **0** means stop for today.
- In **Weekly Pace**, **+** means ahead and **−** means below pace. **0.0** means exactly on pace. A tiny difference appears as **+<0.1** or **−<0.1** so you can still see which side of zero you’re on.
- A **?** means Pacer is waiting for a current reading. Open the dashboard for details or choose **Refresh**.

These examples use fictional readings. On small icons the decimal point sits just below the digits, and **+100.0** and **−100.0** appear as **+100** and **−100**.

![Rendered tray icon preview showing daily points, signed weekly pace, zero and missing readings at several sizes](docs/screenshots/tray-preview.png)

- Pacer checks about once a minute, including while hidden. Choose **Refresh** or press **F5** for an immediate check.
- Choose **Hide to tray**, press **Esc** on the dashboard or minimize the window. Your points keep updating while the dashboard is hidden.
- Click the icon once or run the executable again to reopen your last view. **Double-click the tray icon** to bring the full dashboard forward, even when you were using Compact Mode.
- The right-click menu offers **Open JAM Codex Pacer**, **Refresh** and **Quit**.
- Close the dashboard with **X** or press **Ctrl+Q** to quit. Launch it again when you want to resume monitoring.

## Troubleshooting

- **The widget stays opaque.** Check the slider in Compact Mode. On Linux, transparency requires desktop compositing. If it’s unavailable, Pacer keeps the widget opaque and remembers the value for later. If Pacer reports an invalid `opacity.txt`, adjust the slider to save a new value.
- **Linux launcher won’t start.** Open a terminal in the extracted folder and run `./jam-codex-pacer` to see the message. If the file lost its execute permission, run `chmod +x jam-codex-pacer` and try again. Check the runtime packages above and keep the complete **app** folder beside the launcher.
- **Codex can’t be found.** Check that you can open Codex and are signed in on the same system. On Linux, run `command -v codex` in a terminal. If it prints no path, install the Linux CLI or add its folder to your PATH. If it works only in a terminal, start Pacer there or make the folder available to your desktop session.
- If Pacer doesn’t start at sign-in, check that the launcher is still in its original location. In Windows **Settings → Apps → Startup**, make sure Windows hasn’t disabled JAM Codex Pacer. If Pacer shows **Unavailable**, another copy may own the startup entry. Turn startup off in that copy first, then reopen **Settings** in the new copy.
- **Checking Codex** means a check is in progress. **Last read** shows when the most recent successful check happened. The daily figures may be out of date. After the daily boundary, Daily Allowance hides old figures until a fresh reading arrives.
- **Waiting for a fresh weekly reading** means Weekly Pace has hidden the score because the check failed, the balance is at least three minutes old or the clock or reset changed. Check your connection and sign-in, then choose **Refresh**. Pacer retries failed checks after about two minutes.
- **No weekly limit** means Codex did not provide a usable seven-day reading. Check your account in Codex and try again later. Pacer will not estimate a weekly limit from a shorter window.
- **Cannot save or open a plan** means Pacer couldn’t access `budget.txt`. Check folder permissions and available disk space, then restart Pacer. A damaged file is kept with a `.damaged` suffix when the next successful reading creates a fresh plan.
- **Finding your files.** Windows keeps the plan and settings in `%LOCALAPPDATA%\JAM Codex Pacer`. Linux keeps the plan and window positions in `~/.local/state/jam-codex-pacer` and preferences in `~/.config/jam-codex-pacer` by default. If you use `XDG_STATE_HOME` or `XDG_CONFIG_HOME`, look for the `jam-codex-pacer` folder there.
- If your saved theme is missing or invalid, Pacer uses **System Default**. Open **Color themes** and pick an available theme to save a new choice. If the collection is unavailable, extract the complete download again.
- Pacer saves the pacing mode in `mode.txt`, your appearance in `appearance.txt`, your tray icon choice in `tray-icon.txt` and **Always on top** in `always-on-top.txt`. If a choice can’t be saved, it still works for this session. Check folder permissions and switch again.
- Pacer saves your forecast interval in `forecast-interval.txt`. If the value is invalid, Pacer uses 60 seconds. Choose **Settings → Forecast refresh** to save a new interval.
- Pacer stores your daily time in `allowance-time.txt`. If the time cannot be saved, check folder permissions and try again. If the file is damaged, Pacer uses Automatic and keeps a recovery copy when you save a replacement.
- The budget file contains only the opening and latest weekly balances and the check and reset times. Pacer uses one plan per user on each system. If you switch Codex accounts with identical reset times, the previous target can carry over. To start fresh, quit Pacer, rename `budget.txt` to an unused backup name and reopen the app.

## License

Copyright (C) 2026 JramJAM.

JAM Codex Pacer is source-available under [MIT + Commons Clause](LICENSE). The MIT License is subject to the Commons Clause v1.0.

You can use Pacer personally or internally at work, study and modify the source, and share original or modified copies, forks and derivative works free of charge. Keep the copyright notice, MIT permission notice and Commons Clause together when you redistribute the software.

The license excludes the right to sell Pacer as defined by the Commons Clause. This includes offering a product or service for a fee or other consideration when its value comes entirely or substantially from Pacer's functionality. See the full terms in `LICENSE` or `app/LICENSE` in portable builds.

This change leaves the rights granted under earlier versions' licenses intact.

To get the matching source code and build instructions, open the [latest release](https://github.com/JramJAM/Codex-Pacer/releases/latest) and choose **Source code (zip)** or **Source code (tar.gz)** under **Assets**. For an older download, choose the release with the date tag from your package name first.
