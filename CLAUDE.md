# CopyFerry

LAN file and clipboard sharing: React Native + Kotlin (Android) and .NET 10 WPF (Windows).

- `docs/SPEC.md` is the source of truth. `docs/ui-reference.html` shows layout, colors and wording.
- Build one milestone at a time (SPEC section 18). Finish it, run tests, report what works and what was not tested, then stop.
- Networking, transfers and clipboard on Android live in Kotlin, not JavaScript.
- Never weaken TLS pinning or authentication to get something working.
- If the spec is wrong or a platform behaves differently, say so and update the spec with the change.
- The HTML is a visual reference. Build native UI from it; do not embed it in a WebView.
