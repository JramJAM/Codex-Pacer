# JAM Codex Pacer

## Overview

JAM Codex Pacer shows how much of your weekly Codex allowance you can use today while keeping an equal share for each day until reset. The clock icon stays in the Windows notification area while you work.

Pacer only reads usage. It cannot pause Codex, buy credits, use a reset or change your account. Other limits, such as a shorter usage window, may still apply.

## System Requirements

- Windows 11 on a 64-bit PC with .NET Framework 4.8 or later.
- Codex for Windows signed in with ChatGPT, or a signed-in Codex CLI with `codex.exe` on your PATH. The desktop installation takes priority.
- An internet connection and a Codex account that reports a weekly usage limit.

## Installation

1. Open the **JAM Codex Pacer** folder. The local build is ready to run.
2. Double-click **JAM Codex Pacer.exe**. You can also copy this executable to a folder of your choice. It needs no separate Pacer installer.
3. If you only have the source files, follow the [build instructions](docs/build.md) first.

## Getting Started

1. Wait for **Updated** and the time of the latest check.
2. Read **points left** in the circle. One point means one percentage point of your full weekly limit. Using one point takes a weekly balance of 66% down to 65%.
3. Use **Stop at** as your target for the weekly meter. The small vertical line on the bar marks that target.

## How to Use

### Pace your day

Suppose it’s Monday afternoon, your weekly balance is 66%, and your reset is Saturday at 4 AM. Five shares cover Monday through Friday. Today’s share is **13.2 points**, so aim to leave **52.8%**. If Codex shows whole percentages, stop at about **53%** to leave a little room.

After three points of use, the weekly balance is 63% and you have 10.2 points left today. The examples below use sample data.

![Dark mode with 10.2 points left today and the sun button beside the days remaining](docs/screenshots/allowance.png)

- **Next allowance** is the next daily boundary at the weekly reset’s local time. In this example, Monday’s share lasts until Tuesday at 4 AM. Saturday and Sunday count whenever they fall within the plan.
- **Weekly reset** is the next reset reported by Codex. A new reset time starts a new plan.
- The first successful check each day divides the current balance among the remaining days, even if you first open Pacer in the afternoon. Earlier use is already reflected in that balance. After that, the target stays fixed across checks and restarts. Usage on other devices counts when Codex reports it.
- If you finish early, the savings are shared across the remaining days. If you go past the target, the next shares get smaller. On the final day you can use the remaining balance.

### Know when to stop

**Stop for today** means you’ve reached or passed your daily target. Pacer can ask Windows to notify you when a check detects that you’ve crossed it while the window is hidden. Notifications depend on your Windows settings. Leave extra room before a long task because readings can lag and the display rounds to tenths.

![Pacer showing that today's allowance was exceeded by 0.8 points](docs/screenshots/stop.png)

### Choose a theme

1. Select the **palette** button in the upper right, just left of the sun or moon.
2. Choose **System Default** or one of the 22 Modern Color Schemes. Each card shows a miniature dashboard and color swatches. Scroll to see more choices.
3. A checkmark marks your selection. The colors change immediately and Pacer remembers your choice. Select **Done** or press **Esc** to close Themes.

![Themes showing preview cards, swatches and a checkmark on Graphite Blush](docs/screenshots/themes.png)

You can also use the arrow keys to move between cards, **Home** or **End** to jump to the first or last card, and **Space** or **Enter** to select it.

**System Default** follows Windows app colors and accent changes. It’s selected on a fresh installation. Custom themes keep their own colors when Windows changes. Choose **System Default** again to resume following Windows immediately.

![The dashboard with Graphite Blush applied](docs/screenshots/custom.png)

The themes are built into Pacer. You can switch them offline without installing Modern Color Schemes. Windows contrast themes take priority. Windows controls the final appearance of notification banners, system error dialogs and parts of the title bar.

### Switch between light and dark

Use the button just left of **days left** for a quick switch using Windows colors. This leaves any selected custom theme. The **sun** switches to light mode and the **moon** switches to dark mode. You can also press **Tab** to focus the button and **Space** or **Enter** to switch.

Pacer remembers your choice when you quit. Switch back to the mode Windows is using to follow Windows again. The sun or moon is disabled while a Windows contrast theme is active.

![Light mode with the moon button immediately left of the days remaining](docs/screenshots/light.png)

### Start with Windows

Check **Start with Windows in the system tray** below the reset time to turn it on. It’s off by default. The choice is saved immediately for your Windows account.

At your next sign-in, Pacer starts checking usage in the background. Click its tray icon to open the dashboard. Opening the executable yourself still shows the dashboard.

Clear the checkbox to turn automatic startup off. If you want to move the executable, clear the checkbox first, quit Pacer, then open it from the new location and check the box again.

### Use the tray

- Pacer checks about once a minute, including while hidden. Choose **Refresh** or press **F5** for an immediate check.
- Choose **Hide to tray**, press **Esc**, minimize or close the window. Hover over the clock icon near the Windows clock to see your balance. Check the hidden icons arrow if necessary.
- Click the icon or run the executable again to reopen the window. Right-click the icon for **Open JAM Codex Pacer**, **Refresh** or **Quit**.
- Press **Ctrl+Q** in the window to quit. Launch it again when you want to resume monitoring.

## Troubleshooting

- If Pacer doesn’t start at sign-in, check that the executable is still in its original location. In Windows **Settings → Apps → Startup**, make sure Windows hasn’t disabled JAM Codex Pacer. If another copy already owns the startup entry, clear the checkbox in that copy first.
- **Last known values only** means the figures may be out of date. Check your connection and sign-in, then choose **Refresh**. Pacer retries after about two minutes. After the daily boundary it hides old figures until a fresh reading arrives.
- **No weekly limit** means Codex did not provide a usable seven-day reading. Check your account in Codex and try again later. Pacer will not estimate a weekly limit from a shorter window.
- **Cannot save or open a plan** means Windows could not access `%LOCALAPPDATA%\JAM Codex Pacer\budget.txt`. Check folder permissions and available disk space, then restart Pacer. A damaged file is kept with a `.damaged` suffix when the next successful reading creates a fresh plan.
- If your saved theme is missing or invalid, Pacer uses **System Default**. Open **Themes** and pick an available card to save a new choice. If the collection is unavailable, replace the executable with a complete build.
- Pacer saves your appearance choice in `appearance.txt` beside `budget.txt`. If it can’t save the choice, you can still switch modes for the current session.
- The budget file contains only the opening and latest weekly balances and the check and reset times. Pacer uses one plan per Windows user. If you switch Codex accounts with identical reset times, the previous target can carry over. To start fresh, quit Pacer, rename `budget.txt` to an unused backup name and reopen the app.
