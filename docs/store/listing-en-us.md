# Microsoft Store listing: English (United States)

Copy these into Partner Center. Keep them in step with the app and the website (`site/`).

## Product name
SINKHOLE

If that name is taken: "SINKHOLE for Pi-hole" (a nominative use, as Pi-hole's trademark rules ask for).

## Description
Your Pi-hole, on your Windows desktop.

SINKHOLE shows what your Pi-hole is doing, and lets you manage the everyday things without opening a browser. Pin it behind your windows, keep it on top, or tuck it into the tray.

See at a glance:
• Queries, the share that's blocked, and charts of the last 24 hours
• Top domains and clients, query types and upstream servers
• How the Pi-hole itself is doing: load, memory, uptime and versions
Show the sections you want, in the order you want.

Do the everyday things:
• Pause blocking for 5 minutes, 30 minutes or until you resume. Your Pi-hole keeps the time, so blocking comes back even if the app is closed.
• Find out why a site is blocked, and allow it on the spot
• Allow or block domains
• Switch blocklists on and off, add or remove them, and update them
• Give your devices local DNS names

Built to be trusted:
• It only looks until you allow changes in Settings
• It talks to your Pi-hole and nothing else. No telemetry, no accounts, no ads.
• Your password is encrypted by Windows for your account. App passwords work too, also with two-factor sign-in.
• It trusts only the exact certificate you confirm

You need your own Pi-hole, version 6, on a network your PC can reach. SINKHOLE doesn't block anything by itself.

Free and open source, under the MIT License.

SINKHOLE is an independent app. It is not affiliated with or endorsed by Pi-hole. Pi-hole is a registered trademark of Pi-hole LLC.

## Short description
A desktop dashboard for your own Pi-hole v6: live statistics, pausing, domain rules, blocklists and local DNS. Free and open source.

## Product features (one per line, up to 20)
Live statistics and 24-hour charts from your Pi-hole
Pause blocking from every page, with a countdown
See why a domain is blocked, and allow or block it
Manage blocklists and download them again
Add and remove local DNS names
Choose, order and size the dashboard's sections
Pin to the desktop, stay on top, or hide in the tray
Auto refresh from every 5 seconds to every 5 minutes
Works with app passwords and two-factor sign-in
Read-only until you allow changes
Password encrypted for your Windows account
No telemetry, accounts or ads
Runs natively on x64 and ARM64

## Search terms (up to 7)
pi-hole
pihole
dns
ad blocking
network
dashboard
homelab

## Copyright and trademark info
© 2026 cyberdynenetwork.com. Pi-hole is a registered trademark of Pi-hole LLC.

## Additional license terms
MIT License: paste the text of `LICENSE`.

## Developed by
cyberdynenetwork.com

## Properties
- Category: Utilities & tools
- Privacy policy: https://hole.cyberdynenetwork.com/privacy/
- Website: https://hole.cyberdynenetwork.com/
- Support: support@cyberdynenetwork.com (help: https://hole.cyberdynenetwork.com/help/)
- Does it access, collect or transmit personal information? Yes: it stores the Pi-hole address and password on the PC and sends the password to the user's own Pi-hole. Nothing goes to us.

## Pricing
Free, in all markets.

## Screenshots (PNG, 1366 × 768 or larger)
All show the mock Pi-hole from `tests/Sinkhole.MockPihole`, with made-up names and addresses.

1. `1-overview.png`: Everything your Pi-hole is doing, at a glance.
2. `2-queries.png`: The latest queries, and why each one was blocked.
3. `3-domains.png`: Check a domain, then allow or block it.
4. `4-lists.png`: Switch blocklists on and off, add your own, and update them.
5. `5-local-dns.png`: Give the devices on your network names.
6. `6-customize.png`: Show the sections you want, in the order you want.

## Store logos
`logo-300.png` (1:1 app tile icon), `logo-1080.png` (1:1 box art), `poster-720x1080.png` (2:3 poster art).

## Submission options: why runFullTrust
SINKHOLE is an ordinary WPF desktop app packaged as MSIX, so it needs runFullTrust to run. It uses it for its window, the tray icon, keeping the window on the desktop, and encrypting the saved password with Windows data protection. It doesn't need administrator rights.

## Notes for certification
SINKHOLE shows data from a Pi-hole v6 server on the user's own network, so without one it stays on its connection page. To test it without a server:

1. Get the source from https://github.com/revpixel/sinkhole and install the .NET 10 SDK.
2. Run `dotnet run --project tests/Sinkhole.MockPihole`.
3. In SINKHOLE, enter the address `http://127.0.0.1:8099` and the password `test-password`, then choose Connect.

"Start with Windows" in the ⋯ menu is off until the user turns it on.

(The steps need the repository to be public. If it isn't yet, attach or host the mock some other way first.)
