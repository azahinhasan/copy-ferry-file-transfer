# CopyFerry redesign: Mono Minimal

> **Project decisions that override this file** (chosen by the owner):
> - The name shown in the apps and window title is **Copy Ferry Local File Transfer**, not CopyFerry.
> - Phone file rows show speed too: `Sending · 35 MB/s · 3 s left`.
> - *Accept files* (Always / Ask every time) is built on both apps: with Ask, the receiving device shows Accept / Reject.
> - Settings keeps the existing *Updates* section (in-app update from GitHub releases).

Restyle the existing Windows (WPF) and Android (React Native + Kotlin) apps to match `prototype.html`. This changes the look, layout, motion and a few interactions. **Do not rewrite networking, pairing, TLS, transfer or clipboard engines.**

Order of authority: this file, then `prototype.html`, then the older `docs/SPEC.md` and `docs/ui-reference.html` for anything not covered here. Open the prototype in a browser and use every screen before starting. Its data, delays and "simulated" messages are demo code: connect the real UI to the real engine.

Files here:
- `prototype.html`: working reference for both apps and all three themes
- `icons/app/`: launcher, notification, exe and tray icons
- `icons/ui/`: the line icons used inside the app (24 x 24, stroke 1.9; drawn in the app with square caps and mitre joins, see section 3)
- `fonts/`: Inter TTF files and licence

## 1. Principles
1. One obvious action per screen. Send is always the biggest.
2. Clicking a row does its main action. Other actions go in a small menu.
3. Black, white and one accent. The accent means progress, success or selection, never decoration.
4. Lines, not boxes: lists use a 1 px divider. Only the device chip has a border card.
5. Every animation explains something. None may delay an action.

## 2. Theme tokens
Define once per app (WPF `ResourceDictionary` per theme using `DynamicResource`; React Native theme context). No hard-coded colors in views.

| Token | Light | Dark | Warm | Use |
|---|---|---|---|---|
| bg | #FFFFFF | #111111 | #F8F1E6 | Window and screen |
| text | #0C0C0C | #F5F5F2 | #2B1D14 | Text, primary button fill |
| muted | #66665F | #A0A09A | #6F5B4A | Secondary text, field borders |
| nav | #3A3A36 | #CFCFC9 | #4D3A2C | Sidebar labels |
| line | #E2E2DE | #2D2D2C | #E0D1BB | Dividers, progress track |
| accent | #C93F08 | #FF6A33 | #B8431A | Progress, tick, active tab, switch on |
| onAccent | #FFFFFF | #111111 | #FFF8EE | On accent |
| tint | #F4F4F1 | #1E1E1D | #EEE2D0 | Hover, icon background |
| ok | #15803D | #4ADE80 | #3F6212 | Connected dot only |

Theme setting: **System (default), Light, Dark, Warm**. System follows the OS light or dark mode and never selects Warm. Switch live with a 350 ms color fade. Match the Windows title bar and the Android status and navigation bars.

## 3. Type, shape and spacing
Inter, bundled. Large headline: 800, letter spacing -4.5%, line height 1.0, 84 px desktop and 58 dp phone. Page title: 30, 800. Row title: 14, 650 (use 600 or 700 static). **Sidebar: 15, 650; active 750** (use 700). Body 14. Secondary 12.5. Section label 13, 700, muted, sentence case.

Bangla file names must fall back to a system Bangla font.

**Windows text rendering.** Keep these, or text gets jagged edges and coloured fringes:

- Every Window, and the ContextMenu and ToolTip styles (popups are their own windows), set `TextOptions.TextFormattingMode="Ideal"`, `TextRenderingMode="Grayscale"` and `TextHintingMode="Auto"`. Windows built in code call `ThemeManager.SmoothText`.
- No `TextFormattingMode="Display"`, `ClearTypeHint="Enabled"`, `BitmapCache` or `EdgeMode="Aliased"` on or above text. `SnapsToDevicePixels` stays on shapes only.
- The Send headline is drawn as vector shapes (`Controls/VectorText`, `FormattedText.BuildGeometry`, EdgeMode left unset): a TextBlock that has moved comes back with ClearType fringes. When the word animation ends, clear the animations and set Y = 0 and Opacity = 1 exactly. The headline's accessible name stays "Send anything".
- `app.manifest` declares PerMonitorV2 DPI awareness, so text is drawn at each monitor's own scale instead of stretched.
- Inter loads as its real 400, 500, 600, 700 and 800 faces, never a fallback font or simulated bold. `FontTests` checks this.

Buttons 50 high, small buttons and icon buttons at least 44. Sidebar 218 wide, collapsing to a 64 icon rail when the window is narrower than 700. Desktop content padding 28 x 32; phone 20.

**Corners are square (radius 0) everywhere in both apps.** That covers buttons, sidebar selection and hover, cards, inputs, dropdowns, menus, tooltips, dialogs, phone sheets, messages (toasts), switches and their knobs, checkboxes, progress bars, focus outlines, the connected dot and the in-app logo.

- One token sets it: `Radius` in `desktop/CopyFerry.App/Themes/Controls.xaml` (code uses `ThemeManager.Radius`) and `radius` in `mobile/src/theme.tsx`. Never write a corner radius as a number.
- UI icons use square line caps and mitre joins. Real circles in an icon, such as the clock, stay round.
- Windows: every window, the tray menu included, sets `DWMWA_WINDOW_CORNER_PREFERENCE` to `DWMWCP_DONOTROUND` (`ThemeManager.SquareCorners`). Windows 10 returns an error, which is ignored.
- Android: a press ripple, if one is added, is clipped to the square button (`android_ripple` with `borderless: false`). Content stays inside the safe area so the phone's rounded screen corners do not cut it off.
- The launcher icons keep their own shape.

## 4. Structure
| Desktop sidebar | Phone tabs |
|---|---|
| Send, Clipboard, History, Devices, Settings, device chip at the bottom | Home, Clips, History, Settings |

Phone Devices opens from the device chip. Remove the Clipboard row from phone Settings because it is now a tab. Show **CopyFerry** as the name inside the app and window title. Do **not** change the Android package ID, app data folder, mDNS name or installer ID: that would break updates and pairings.

## 5. Screens
**Send / Home.** Headline "Send" plus a rotating word: anything, photos, videos, text, links. Buttons: Choose files (filled), Send clipboard (outline). Phone shows the device chip under the headline. Then Recent: 5 rows on desktop, 4 on phone. Remove the separate Photos, Videos, Documents, Music and Folder buttons; on desktop offer "Choose folder" in a small menu beside Choose files. The whole desktop window accepts drops and shows "Release to send". Choosing files opens the **system picker** and sends immediately; the sample picker in the prototype is demo only.

**File row.** Type icon, name (one line, ellipsis), status line, then state: percentage, tick or warning. Running rows have a 4 px progress bar and a cancel button. Status text: `Sending · 35 MB/s · 3 s left` (hide speed on phone), `Sent · 10.5 MB`, `Received · 10.5 MB`, `Failed · tap to retry`, `Cancelled · tap to retry`.
Main action: open a received file, or retry a failed one. A retry starts from the device that sent the file. Menu: Send again or Show in folder, and Remove from history.

**Clipboard.** Text field with Send; Sync clipboard switch; Pinned section; Recent section. Click a row to copy. Pin and delete buttons on the right. Delete offers Undo. Pinned clips are not removed by the history time limit.

**History.** Search, hide-names eye button, filters All, Sent, Received, Failed, grouped by Today, Yesterday, then date.

**Devices.** Connected device, other paired devices, Pair new device. Keep the existing real pairing flow; restyle it. Unpair asks for confirmation.

**Settings.** Appearance (theme), Files (save folder, accept files), General (desktop: start with Windows, keep in tray; phone: background connection, connect after restart; both: notifications), Privacy (hide names, clear history). Keep every setting that already works. Do not show a control that does nothing, and remove "More settings arrive in a later version".

**Empty states.** Icon, short bold line, one line of help. **Offline.** Chip turns grey, send buttons are disabled, message says "Your phone is offline" or "Your PC is offline".

## 6. New behaviour to add
| Feature | Data change |
|---|---|
| Pin clips | `clipboard_items.pinned` boolean, default false, with a database migration |
| Hide names | `hideNames` setting; blur or replace names in lists **and notifications** |
| Warm theme | New `theme` value `warm` |
| Undo delete | Delay the database delete until the message closes (about 4 s) |

Migrations must keep existing history, clips, devices and settings.

## 7. Motion
Easing "out" = cubic-bezier(0.2, 0.8, 0.2, 1).

| Event | Animation | Time |
|---|---|---|
| Headline word | Old word moves up 70% and fades; new word rises from 60% | 250 ms out, 450 ms in, every 2.6 s |
| Screen change | Content rises slightly and fades in | 250 to 450 ms, out |
| New row | Moves down 14 px and fades in; other rows slide to make space | 450 ms, out |
| File sent | Accent square with the file icon leaves toward the device chip while shrinking | 600 to 950 ms |
| File incoming | The square enters from the top, then the row appears | 450 ms |
| Progress | Bar width eases between real updates | 120 to 250 ms, linear |
| Done | Bar disappears, tick draws itself with a small pop | 450 ms |
| Failed | Bar stops and turns muted; no shaking | 200 ms |
| Connected dot | Soft ring pulse | 2.2 s loop |
| Button | Hover up 2 px, press to 97% | 150 ms |
| Switch | Knob slides | 220 ms |
| Phone sheet, desktop dialog | Rises, background fades | 300 ms |
| Message | Rises from the bottom, stays 4.2 s | 300 ms |

In the prototype the square flies between both devices because they share one page. In the real apps each device plays its own half: "sent" on one, "incoming" on the other. Start "incoming" when the offer is accepted.

Rules:
- Progress is always real. Never animate ahead of the received bytes.
- Animate only opacity and transform where possible; the progress bar uses a scale transform.
- Stop the headline and pulse loops when the screen or window is hidden or in the tray.
- Reduced motion: no movement, no loops, instant changes. Windows: `SystemParameters.ClientAreaAnimation`. Android: `AccessibilityInfo.isReduceMotionEnabled()` and its change event.
- Phone: run animations on the UI thread with React Native Reanimated (check the version supports the project's React Native version). Progress events must not re-render the whole list.
- Windows: Storyboards on `RenderTransform` and `Opacity`; keep list virtualization on.
- Target 60 fps on a mid-range phone while a large transfer runs.

## 8. Icons
Replace the old blue icons with the orange ferry in `icons/app/`.

1. Android: copy `android/res/` into `mobile/android/app/src/main/res/`. Remove old `ic_launcher` files that would override it, including PNGs in `mipmap-*`. The manifest uses `@mipmap/ic_launcher` and `@mipmap/ic_launcher_round`.
2. Notifications and the quick tile use `@drawable/ic_stat_copyferry`, which is one colour.
3. Windows: `app.ico` for the exe (`ApplicationIcon`), windows, installer and shortcuts.
4. Tray: `tray_for_dark_taskbar.ico` or `tray_for_light_taskbar.ico`, chosen from the registry value `SystemUsesLightTheme` and changed live.
5. In-app logo: `svg/mark.svg`.
6. Search for remaining old icon files and delete unused ones. Windows and Android cache icons, so check after a clean install.

## 9. Accessibility
Keep keyboard access, visible focus (2 px accent outline), screen reader labels on icon buttons, `aria`-equivalent live messages, 44 px targets, and layouts that survive 200% text size. The rotating headline is announced once as "Send anything".

## 10. Work order
Stop after each step, run the tests, and show screenshots.

1. **Audit:** list current screens, theme code, animation libraries and data tables; note conflicts with this file.
2. **Foundation:** tokens, three themes, fonts, icons, app icons.
3. **Desktop:** shell and sidebar, then Send, Clipboard, History, Devices, Settings.
4. **Phone:** tabs, then the same screens.
5. **Behaviour:** pinning, hide names, undo, migrations.
6. **Motion:** everything in section 7, including reduced motion.
7. **Check:** the list below on a real phone.

## 11. Done when
- [ ] All screens match the prototype in Light, Dark and Warm on both apps
- [ ] An update over the old version keeps pairing, history, clips and settings
- [ ] Phone to PC and PC to phone transfers, cancel, retry and resume still work
- [ ] Clipboard works both ways, including share sheet and text selection menu
- [ ] Hidden names do not appear in lists or notifications
- [ ] No animation loops run in the background or tray
- [ ] Reduced motion works on both platforms
- [ ] New icons appear in launcher, notification, quick tile, taskbar, tray and installer
- [ ] No unused old styles, icons or buttons remain
