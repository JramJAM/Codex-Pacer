# JAM Codex Pacer

## Overview

JAM Codex Pacer helps you make your Codex allowance last until the weekly reset. **Daily Allowance** tells you how much you can use today. **Weekly Pace** shows whether you’re ahead or behind and estimates how long your balance will last.

Pacer reads the weekly balance that Codex reports. It can suggest a break, but it can’t stop a task, change your limits or reset your account. Shorter usage limits can still apply.

New here? [Check the requirements](#system-requirements) and [install Pacer](#installation) first. The screenshots use fictional readings.

## Getting Started

1. Sign in to Codex on the computer where you’ll run Pacer. Open **JAM Codex Pacer.exe** on Windows or run `./jam-codex-pacer` in the extracted folder on Linux.
2. Wait for **Updated** and a time. If you see a floating ring or card, press **Esc** with it focused to open the dashboard. If it’s locked, launch Pacer again.
3. Start with **Daily Allowance**. Read **points left** in the circle and **Stop at** beside it. One point is one percentage point of your weekly limit. Using one point takes a balance of 63% down to 62%.
4. Select **Weekly Pace** to check the forecast. You can switch back at any time without losing your daily plan.

**Closing the dashboard quits Pacer.** To keep checking usage in the background, choose **Hide to tray** on Windows or **Hide** on Linux. If Linux offers **Minimize** instead, use that.

## How to Use

### Decide how much to use today

Look for the vertical mark on the **Weekly limit remaining** bar. That’s the balance to leave for the coming days. The colored part of the bar shows what you have now.

![Daily Allowance with 63% remaining, a 52.8% stop point and 10.2 points left today](docs/screenshots/allowance.png)

In this example, the day started with 66% left and five days to go. Pacer divided 66 by five to give today **13.2 points**. You’ve used 3 points, so you have **10.2 points left**. Stop when the weekly balance reaches **52.8%**. If you only see whole percentages in Codex, aim for 53%.

- **Next allowance** tells you when today’s share ends. At the first successful check after that time, Pacer divides the remaining balance across the days left, including weekends.
- **Weekly reset** tells you when Codex starts a new week. The reset takes priority over your daily schedule.
- With the same schedule, today’s target stays fixed across restarts. Using less today leaves more for later days. Usage on other devices counts when Codex reports it.

### Use points saved earlier in the week

By default, Pacer spreads unused points across the remaining days. If you start the day ahead of the usual pace of 100 points per week, you can use the surplus today instead.

In **Daily Allowance**, select the small **+** just outside the upper-left edge of the ring. A filled button means **Rollover Mode** is on. Select it again to go back to equal shares. The **+** that moves along the ring shows your balance.

![Daily Allowance with the blue Rollover Mode button above the ring, 57.1 points left and a stop point of 42.9%](docs/screenshots/rollover.png)

Suppose you have 100% left and four full days to go. Equal shares give you 25 points today. With rollover on, Pacer sets aside about 14.3 points for each of the next three days. That leaves **57.1 points today**. Stop when your weekly balance reaches **42.9%**.

Hover over **Daily Allowance** or press **Tab** until the button has focus. Even in Weekly Pace, you can check how Pacer calculated today’s share without switching views.

![Daily Allowance tooltip showing the base pace, rollover points and weekly stop percentage](docs/screenshots/hint.png)

The tooltip shows the starting amounts. The ring shows what’s left after spending. Pacer rounds each figure separately.

**Can’t see the button?** It appears on the full dashboard with a current reading when the day’s opening balance allows more than 100 ÷ 7 points per full day. Spending during the day won’t change that test. Pacer remembers your choice for the next eligible day. Rollover starts off and leaves Weekly Pace unchanged.

### Know when to take a break

The **+** moves back toward the top of the ring as you spend your share. At zero, the ring is empty. If you go past the target, a **−** moves counterclockwise and the center stays at zero. Check **points over** to see the difference.

![Stop for today with zero points left and 0.8 points over the daily target](docs/screenshots/stop.png)

Leave some room before starting a long task. Readings can lag, and Pacer rounds the numbers you see.

### Check whether your balance will last

Choose **Weekly Pace**. Pacer compares your remaining balance with the percentage of the seven-day period still ahead. Halfway through the week, the **Pace target** is 50%.

| Balance halfway through the week | Pace points | What it means |
| --- | --- | --- |
| 60% | +10.0 | You have 10 points to spare at an even pace. |
| 50% | 0.0 | You’re exactly on pace. A break gives you a cushion. |
| 45% | −5.0 | You’re 5 points behind. Check the suggested pause. |

The ring fills clockwise for a positive score and counterclockwise for a negative one. By default, it fills completely at +10 or −10. The number in the middle continues past those values.

![Weekly Pace showing +10.0 points and a forecast that the allowance should last until reset](docs/screenshots/weekly.png)

To change when the ring fills, open **Settings → Weekly Ring Range** on the dashboard or choose **Weekly Ring Range** in the tray menu. Drag the slider or type a whole number from **1 to 100**. At 20, a score of +10 fills half the ring. Pacer remembers the range for the dashboard, Mini and Compact. Your score, forecast and Daily Allowance stay the same.

When you’re below pace, compare the suggested pause with the forecast.

- **How long should I pause?** At −5.0, taking a break for about **8 hours and 24 minutes** brings you back to zero if you use no more points.
- **What if I keep going?** At the average rate shown below, you’d run out about **15 hours and 16 minutes before reset**. This estimate includes breaks since the start of the week.

![Weekly Pace showing a suggested pause beside the ring and an early runout forecast below the bar](docs/screenshots/behind.png)

The forecast changes as you work or take breaks. If the week has just started, give Pacer a minute. If the balance is empty, wait for the weekly reset.

### Find the controls on Linux

On Linux, choose a mode below the heading. Read the forecast under the ring and look for **Settings** near the bottom. Select **Show points on tray icon** for a number or clear it for a clock.

![Linux Weekly Pace dashboard showing −1.9 points and the Settings row below the reset time](docs/screenshots/linux.png)

### Set your schedule and update frequency

Open the **gear** beside the palette on the dashboard, or right-click the Pacer tray icon. Changes in either menu carry over to the other.

![Windows Settings with Mini and Compact locked, opacity at 75% and Weekly Ring Range set to 10](docs/screenshots/settings.png)

- **Always on top** keeps the dashboard, Mini and Compact above ordinary windows. Some Linux desktops may ignore this setting.
- **Forecast refresh** recalculates the forecast from the latest balance every **5, 15, 30 or 60 seconds**. The default is 60 seconds. Pacer still checks Codex about once a minute. Choose **Refresh** or press **F5** for a new reading.
- **Start with Windows** or **Start at sign-in** starts Pacer automatically. With a compatible tray, it starts in the background. Select the option again to turn it off.

To start each day at a time that fits your routine, open **Settings → Daily allowance time**.

1. Choose **Automatic** to follow the local time of your weekly reset, or **Custom** to set your own time.
2. For **Custom**, choose the hour, minute and **AM** or **PM**. You can also type a time. Try `9am` for 9:00 AM, or enter `245pm`, `14:45` or `1445` for 2:45 PM.
3. Select **Save** or press **Enter**. Check **Next allowance** to confirm the change. To discard an edit, choose **Cancel** before saving.

![Daily allowance time editor with the hour, minute and PM controls set to 2:45 PM](docs/screenshots/time.png)

Pacer counts points already spent when it recalculates your daily target. A partial day gets a proportional share. Changing this setting leaves Weekly Pace unchanged.

### Plan around a different weekly reset

If you expect a different reset this week, right-click the calendar icon beside **Weekly reset** on Windows or the **Weekly reset** label on Linux. Choose **Set One-Time Reset**. Pick a future date and local time, then select **Save**. You can also type a shortcut such as `tomorrow 4pm`.

![Set One-Time Reset with January 5 selected and the local time set to 9:17 AM](docs/screenshots/reset.png)

This changes Pacer’s calculations only. Codex still controls your actual reset and limits. Pacer returns to the regular schedule at the chosen time. To return sooner, reopen the same editor and choose **Clear**.

### Keep a small widget on screen

Click **Mini** for a ring with your points or **Compact** for a wider card with advice and the update time. Either opens beside the dashboard. Both windows share the same reading and mode. You can hide the dashboard and keep the widget in view.

To see **only the widget**, hold **Shift** while clicking **Mini** or **Compact**. With the button focused, **Shift+Enter** does the same thing. Press **Esc** in the widget to bring the dashboard back.

![Windows Mini showing 11 points left in Daily Allowance](docs/screenshots/mini.png)

On Windows, Compact grows taller when a message needs more space. You can read the whole card without scrolling. It returns to its usual height when the message clears.

![Windows compact widget showing the suggested pause and a return arrow at the top right](docs/screenshots/compact.png)

- Click either widget to switch between Daily Allowance and Weekly Pace. With the widget focused, **Space** or **Enter** also works. Drag it to move it.
- Press **Esc** in either widget to return to the dashboard. Compact also has a curved return arrow. Mini has no arrow.
- On the dashboard, choose the other widget to switch sizes. **Close Mini** or **Close Compact** closes just the separate widget, even if it’s locked. Closing the dashboard quits Pacer.

![Linux Mini showing a Weekly Pace score of −1.9](docs/screenshots/linux-mini.png)

![Linux Compact showing 11.3 points left, a stop point of 33.8% and the curved return arrow](docs/screenshots/linux-compact.png)

On Linux, launch Pacer again to bring back the dashboard, even if the widget is minimized. A separate widget stays open.

Pacer remembers your last single view and mode. If you quit with both windows open, the next launch opens only the dashboard.

### Adjust transparency or click through a widget

Choose **Mini and Compact opacity** in Settings or the tray menu. Drag the slider between **50% and 100%**, or focus it and use the arrow keys for one percentage point at a time. Both widgets share the same saved value, starting at 100%. The dashboard stays fully opaque.

To work in a window underneath the widget, move it into position, then turn on **Lock Mini and Compact** in Settings or the tray menu. The widget keeps updating on top, Compact’s return arrow disappears, and clicks and drags pass through. The dashboard stays interactive and keeps its own **Always on top** setting.

![Locked Linux card showing Weekly Pace without the return arrow](docs/screenshots/locked.png)

To unlock in place, clear **Lock Mini and Compact** in the tray menu. If you can’t reach the tray, launch Pacer again while it’s running and clear the setting on the dashboard. The lock starts off and stays set across restarts. Some Linux desktops limit window placement, stacking or click-through.

### Monitor usage from the tray

Hover over the number or clock to see both readings and the weekly forecast. If you’re likely to run out before the weekly reset, the forecast shows the expected time in the same regional format as the dashboard. The number follows your selected mode. A **?** means Pacer needs a current reading. Windows may shorten the text, and Linux panels vary in how much they display.

Right-click Pacer and select **Show points on tray icon** to switch between the number and the clock. On Windows, look beside the clock or under the hidden icons arrow.

- **Click once** to switch between Daily Allowance and Weekly Pace, even while the dashboard is hidden. Pacer waits briefly for a possible second click.
- **Double-click** to open the dashboard and keep the current mode. If your Linux panel doesn’t pass both clicks to Pacer, choose **Open JAM Codex Pacer** in the tray menu or launch Pacer again.
- When the dashboard and widget are hidden, Pacer can notify you when you reach today’s stop point or drop to zero or below in Weekly Pace. Only the selected mode sends alerts. Your desktop controls notification delivery.
- Press **Ctrl+Q** in Pacer or choose **Quit** from the tray menu to stop checking.

### Change several settings from the tray

Right-click Pacer’s tray icon once. Try a different **Forecast refresh** interval, adjust **Mini and Compact opacity** and turn on **Always on top**. The menu stays open as you go. You can change your mind and select another value right away. Click outside the menu when you’re done, or press **Esc** to back out.

For **Daily allowance time**, choose **Custom**, pick or type a local time and select **Save**. The editor stays open so you can correct the time. **Cancel** restores the last saved choice. If you leave the editor without saving, Pacer discards the unfinished change.

![Windows tray menu with the daily allowance editor open and a custom time of 2:45 PM saved](docs/screenshots/tray-time.png)

On Linux, this works when Pacer draws the menu. Some desktop panels draw their own menus, close them after each choice and open separate windows for the time and opacity controls. On Wayland, right-clicking may open **Settings** on the dashboard instead.

### Move a widget or bring it back on screen

Open **Settings → Mini/Compact Position** on the dashboard or right-click Pacer’s tray icon and choose **Mini/Compact Position**.

- **Choose a monitor** to center the widget on that screen, even if it’s already there. If you connect remotely and can’t see the widget, choose **Monitor 1** when it’s the only screen listed.
- **Choose a corner** to move the widget to **Top Left**, **Top Right**, **Bottom Left** or **Bottom Right** on its current screen. To use a corner on another screen, choose that monitor first, then the corner.

![Windows Mini/Compact Position menu with four corners and Monitor 1 highlighted](docs/screenshots/tray-menu.png)

The list updates as displays connect or disconnect. Each monitor has a number and, when available, a name. The numbers help distinguish screens with the same name.

If no widget is open, choosing a position opens Compact. Pacer remembers the position, keeps the lock setting and leaves the dashboard where it is. The widget stays clear of the taskbar.

On Linux, positioning is available on X11. On native Wayland, the desktop controls window placement and this menu is disabled.

### Change the colors

Open the **palette** on the dashboard. **System Default** follows your desktop. The download includes 13 **JAM Themes**. Each has a light and a dark version on one card.

1. Use the **sun or moon on a card** to preview the other version. Look at the allowance ring, balance and stop point on the miniature dashboard to see how the colors work together. Only the preview changes.
2. Select the **card itself** to apply and save the version you see. The line at the bottom tells you which version is active, even if you preview its partner.
3. Choose **Done** or press **Esc** to close the picker and keep your choice.

![Windows Color themes with Apple previewed in light colors while System Default stays selected](docs/screenshots/themes.png)

With the keyboard, use **Tab** to focus a preview button and **Space** to switch its sample. On a card, **Enter** or **Space** applies it. The arrow keys, **Home** and **End** move between cards and apply the new selection.

![Linux Color themes showing the miniature dashboards, color swatches and separate preview buttons](docs/screenshots/linux-themes.png)

The **sun or moon on the dashboard** shows the current mode. Click it to switch to the other version of your theme. If there’s no partner, it switches to standard light or dark mode. Right-click or **Shift+click** it to return to **System Default**. High contrast takes priority over theme colors.

![Daily Allowance showing 10.2 points left with Blueberry Dark applied](docs/screenshots/custom.png)

### Add, remove or share themes

In **Color themes**, choose **Add/remove themes**. Each light or dark version has its own row. Pacer reads two files when it starts and whenever you reopen **Color themes**. After **System Default**, the cards appear in alphabetical order.

- The installed file, `app/assets/JAM Themes.json`, holds the themes supplied with Pacer.
- Pacer creates `User Themes.json` in your [settings folder](#startup-or-saved-settings-arent-working) when you first add a new theme. These personal themes work even if the installed file is missing or damaged.

- **Add themes** opens a Theme Builder JSON file. Pacer adds themes only to your personal file. It skips identical defaults and IDs already in your personal file. A changed theme with the same ID as an installed theme takes its place in the picker. Different IDs can share a name. Close the manager and select a card to use it.
- **Remove** asks for confirmation and removes just that version from the file named in the prompt. Removing a personal replacement reveals the installed version again. Its partner can still be used on its own. Removing the active version returns Pacer to **System Default**.

![Your themes showing Add themes, Export whole collection and separate Export and Remove buttons for each version](docs/screenshots/manager.png)

Choose **Export whole collection** for a copy of all visible themes from both files. To share fewer themes, choose **Export** beside one version.

| What you want | What to choose |
| --- | --- |
| One version, paired or unpaired | Choose **Export theme** if a menu appears, then save the JSON file. |
| A linked pair in one file | Choose **Export light and dark together** and name the file. |
| A linked pair in two files | Choose **Export light and dark separately** and pick a folder. Pacer saves both files in one step. |

Use new filenames or an empty folder. Pacer protects existing files. You can open the exports in Theme Builder or use **Add themes** on another computer. Import both separate files to link the pair again.

## System Requirements

You need an internet connection for fresh readings and a signed-in Codex account that reports a weekly limit.

- **Windows** — 64-bit Windows 11 with .NET Framework 4.8 or later. Sign in to Codex for Windows or make sure Windows can find the signed-in command-line tool, `codex.exe`, on your PATH.
- **Linux** — A graphical desktop with a D-Bus session, GTK 3, Python 3 with PyGObject and Cairo, and Mono with System.Web.Extensions and System.Drawing. Sign in to the Linux Codex command-line tool. Your desktop session must be able to find `codex` on its PATH. In WSL, sign in separately inside Linux.

## Installation

Open the [latest JAM Codex Pacer release](https://github.com/JramJAM/Codex-Pacer/releases/latest). Under **Assets**, choose the download for your system. Skip the source code archives.

### Windows

1. Download the **JAM Codex Pacer Windows ZIP**.
2. Right-click the ZIP, choose **Extract All** and select a destination.
3. Open the extracted **JAM Codex Pacer** folder and double-click **JAM Codex Pacer.exe**.

### Linux

1. Download the **JAM Codex Pacer Linux TAR.GZ**.
2. Install any missing packages. On Ubuntu 26.04, run the following command in a terminal.

   ```sh
   sudo apt install mono-runtime python3-gi python3-cairo python3-gi-cairo gir1.2-gtk-3.0 dbus-daemon
   ```

   On Ubuntu 24.04 and Zorin OS 18.2, also install `libmono-system-web-extensions4.0-cil`.

3. Extract the entire archive into your home folder. Open a terminal in the extracted **JAM Codex Pacer** folder and run the launcher as your regular user.

   ```sh
   ./jam-codex-pacer
   ```

On either system, keep the launcher beside the **app** folder. You can read the included guide offline at `app/README.md`. Once Pacer opens, follow [Getting Started](#getting-started).

### Upgrade or move Pacer

1. In the old copy, turn off **Start with Windows** or **Start at sign-in** if enabled. Press **Ctrl+Q** to quit.
2. Extract the new download into a fresh folder. Launch it under the same user account on the same system to keep your plan and preferences.
3. Turn automatic startup back on in **Settings** if you want it.

Pacer leaves older combined theme collections untouched and ignores them. To reuse a favorite, choose **Add themes** and open its exported JSON file. Your plan and other settings stay in your user account.

A fresh download replaces the installed themes, including any changes you made to that file. Previously removed defaults can return. To keep a customized set, back up `app/assets/JAM Themes.json` before upgrading and put it in the same place in the new folder. Your separate `User Themes.json` and personal selection stay available across upgrades. If your selected theme is unavailable, Pacer uses **System Default**.

## Troubleshooting

### Pacer can’t find Codex or shows no weekly limit

Open Codex on the same system and check that you’re signed in. On Linux, run `command -v codex`. If you see no path, install the Linux command-line tool or add its folder to your PATH. If it only works in a terminal, start Pacer from that terminal.

**No weekly limit** means Codex didn’t provide a usable seven-day reading. Pacer can’t calculate a weekly plan from a shorter limit.

### The figures are missing or out of date

**Last read** shows the most recent successful check. If a check fails or the balance is at least three minutes old, Weekly Pace hides the score and forecast. Daily Allowance waits for a fresh reading after the daily cutoff. Check your connection and sign-in, then press **F5**. Pacer automatically retries a failed check after about two minutes.

### Linux won’t launch, hide or change opacity

- Run `./jam-codex-pacer` from the extracted folder to see any error. If the launcher lost its execute permission, run `chmod +x jam-codex-pacer` and try again. Check that the **app** folder and required packages are present.
- If your panel has no compatible tray, use **Minimize**. On Wayland, the desktop controls where windows open.
- Transparency requires desktop compositing. Without it, the widget stays opaque and remembers the setting for later.

### A theme won’t import

Use a UTF-8 JSON theme or collection from Theme Builder. The file and the saved collection must each fit within 16 MiB. Each theme in the file needs a unique ID. Pacer ignores differences in capital letters when checking IDs. To replace a theme you already have, export a backup, remove that version and import the updated one.

To restore the supplied themes, back up any edits and replace `app/assets/JAM Themes.json` with the file from a fresh download. Reopen **Color themes**. If neither file has usable themes, you can still use **System Default**, switch between light and dark, or import a theme. If a removal fails, check that the file is writable and reopen the picker to load any changes made elsewhere.

### Startup or saved settings aren’t working

If you moved Pacer, disable startup in the old copy before enabling it in the new one. On Windows, check **Settings → Apps → Startup** as well.

If Pacer can’t save a change, check free space and write permissions in your user folders. Try the setting again.

| System | Plan and settings |
| --- | --- |
| Windows | `%LOCALAPPDATA%\JAM Codex Pacer` |
| Linux | Plans and positions in `~/.local/state/jam-codex-pacer`, preferences in `~/.config/jam-codex-pacer` by default |

Pacer keeps one daily plan per user on each system. If you switch Codex accounts and an old target carries over, quit Pacer, rename `budget.txt` to an unused backup name and reopen Pacer. Keep the backup until you’ve checked the new plan.

---

This software is source-available under the [MIT License with Commons Clause v1.0](LICENSE).
