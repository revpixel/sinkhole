# SINKHOLE

Your Pi-hole, on your Windows desktop. A small dashboard that sits behind your windows, stays put through Win+D, and
shows what your Pi-hole is doing.

For Pi-hole v6 and Windows 10/11. Not affiliated with Pi-hole.

[Website](https://hole.cyberdynenetwork.com/) · [Help](https://hole.cyberdynenetwork.com/help/) · [Privacy](PRIVACY.md)

[![Get it from Microsoft](docs/store-button.svg)](https://apps.microsoft.com/detail/9N5GGQTJFS4C)

Just want to use it? It's free in the Microsoft Store. Want to make it your own? Fork it and see [Building](#building).

Or install it from a terminal:

```powershell
winget install --id 9N5GGQTJFS4C --source msstore
```

![The SINKHOLE overview, with made-up demo data](docs/store/1-overview.png)

## What it shows

- Queries, blocked queries, share blocked, domains on your blocklists, active clients, and whether blocking is on
- Allowed and blocked queries over the last 24 hours
- Top blocked and allowed domains, and top clients by blocked or by all queries
- Activity per client over the last 24 hours
- Query types, and which upstream servers answered
- How the Pi-hole itself is doing: queries a second, load, memory, uptime and versions
- Recent queries, and why a domain is blocked

**Customize dashboard**, under the overview and in the menu, picks which sections it shows, in what order and how wide.
That is only kept on your PC.

## What it can change

Only after you allow it (Settings > Let SINKHOLE make changes):

- Pause blocking for 5 or 30 minutes, or until you resume it, from the button at the top of every page. The Pi-hole
  counts down itself, so closing the app doesn't matter.
- Allow or block a domain, and remove rules
- Switch blocklists on and off, add or remove them, and update them all
- Add and remove local DNS names. Pi-hole only lets its **main password** do this, so with an app password that page is
  view-only, unless `webserver.api.app_sudo` is on.

The X hides it to the tray, or quits if you turn off Close to tray in Settings. Drag it by the title bar or header,
resize it from any edge, and it remembers its place. The "⋯" button and the tray icon have the same menu, with stay on
top, pin to desktop, start with Windows, help and quit. F1 opens the help too. If the Pi-hole can't be reached, the last
numbers stay up, marked as old, and SINKHOLE retries more and more slowly.

Auto refresh can be off, or anything from 5 seconds to 5 minutes (Settings). In between, SINKHOLE checks every 5 seconds
whether blocking is on, so a pause from elsewhere shows up quickly.

## Connecting

Enter the address (`pi.hole`, `192.168.1.2`) and a password. An **app password** (Pi-hole: Settings > Web interface /
API) is safest: it works with two-factor sign-in and you can cancel it on its own. The main password can also edit local
DNS names.

Pi-hole makes its own HTTPS certificate, which Windows doesn't know. SINKHOLE shows its fingerprint and asks once.

## Security

- **Read-only until you allow changes.** Until then, apart from signing in and out, it only sends requests that read.
- **HTTPS unless you type `http://`**, which shows a warning.
- **One certificate, not "ignore errors".** Trusting a certificate means that exact one; any other untrusted one is refused.
- **The password is encrypted** with Windows data protection for your account, and only opens for the same address and
  certificate it was saved with.
- It signs out when it quits, follows no redirects, uses no proxy, and talks to nothing but your Pi-hole. There is no
  telemetry and no update check.

Settings are in `%APPDATA%\Sinkhole\settings.json`. The Store version keeps its own copy, which Windows removes when you
uninstall it. [PRIVACY.md](PRIVACY.md) has the details.

## Building

Needs the .NET 10 SDK or later.

```powershell
dotnet test tests/Sinkhole.Tests
dotnet run --project tests/Sinkhole.MockPihole            # a pretend Pi-hole on http://127.0.0.1:8099
dotnet run --project src/Sinkhole.App
pwsh build/publish.ps1                                    # dist/Sinkhole.exe
pwsh build/package-msix.ps1                               # the Microsoft Store package, in artifacts/msix
```

The mock's passwords are `test-password` and, as an app password, `test-app-password`. Add `-- --https` for
https://127.0.0.1:8444 with a self-signed certificate. Set `SINKHOLE_DATA_DIR` to a spare folder to keep a development
copy apart from your own.

For a Store package, copy `build/Publisher.local.props.example` to `build/Publisher.local.props` and fill in the identity
from Partner Center. Without it the package is only good for testing.

| Folder | What's in it |
|---|---|
| `src/Sinkhole.Core` | Pi-hole client, settings, retry rules. No user interface. |
| `src/Sinkhole.App` | The WPF app. `Shell/DesktopPin.cs` keeps it on the desktop. |
| `tests` | Tests, and the mock Pi-hole they use |
| `build` | Scripts for the standalone app, the Store package and the icon |
| `site` | The website, with the help pages |
| `docs` | The Store buttons above, and in `docs/store` the Store listing: text, screenshots and logos |

## License

[MIT](LICENSE). The fonts and .NET have their own licenses, listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Pi-hole is a registered trademark of Pi-hole LLC. SINKHOLE is an independent project, not affiliated with or endorsed by
Pi-hole.
