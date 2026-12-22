# How to use this package

1. Commit your current project to Git first, so you can go back.
2. Copy the `docs` folder from this zip into your project folder. It adds `docs/redesign/` and does not replace your existing files.
3. Open Claude Code in the project folder and paste this:

```
Redesign the CopyFerry desktop and mobile apps.

Read docs/redesign/REDESIGN.md fully, then docs/redesign/prototype.html.
The prototype is the visual and motion reference; REDESIGN.md has the rules.

- Work on a new git branch.
- Keep the networking, pairing, transfer and clipboard engines working as they are.
- Rebuild the UI natively in WPF and React Native. Do not use a WebView.
- Add the Light, Dark, Warm and System themes.
- Add all animations from section 7 and make them smooth.
- Replace the app, notification and tray icons using section 8.
- Do not change the Android package ID, app data folder or installer ID.

Follow the work order in section 10. Start with step 1 (audit) only,
show me what you found and your plan, then wait for my OK.
After each step, build, run the tests and tell me what you could not test.
```
