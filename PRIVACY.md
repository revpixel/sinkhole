# SINKHOLE privacy policy

_Last updated: 19 December 2026_

SINKHOLE talks to your own Pi-hole and to nothing else. It never sends your data to the developer or to anyone else.
There are no SINKHOLE servers, accounts, analytics, ads or crash reports. It doesn't sell, share or transfer your data.

## What SINKHOLE handles, and where it stays

| Data | Why | Where it's kept | How long |
|---|---|---|---|
| **Your Pi-hole's address** | To connect to it | A settings file on your PC | Until you change it or remove the settings |
| **Your Pi-hole password** (or app password), if you enter one | To sign in to your Pi-hole | The same file, encrypted by Windows for your account. Other Windows accounts and PCs can't read it. | Until you remove it in Settings |
| **The fingerprint of your Pi-hole's certificate**, if you choose to trust it | So only that one certificate is accepted | The same file | Until you select "Stop trusting it" |
| **Your choices**: window position, refresh interval, dashboard layout and the like | To remember them | The same file | Until you change them |
| **What your Pi-hole reports**: domains looked up, the names and addresses of devices on your network, statistics, rules, lists and local DNS names | To show them to you | Only in memory, never saved | Until it's refreshed or SINKHOLE quits |

What your Pi-hole records about your network is up to your Pi-hole and its own settings.

## Network

SINKHOLE connects only to the address you enter. It doesn't check for updates itself, and it follows no redirects to
other addresses. Connections use HTTPS, unless you type `http://`, which isn't encrypted and shows a warning.

It only reads, until you turn on **Let SINKHOLE make changes**. Then what you change (such as a rule, a list or a pause)
is sent to your Pi-hole, and nowhere else.

The Help button and the links in Settings open web pages in your browser, and only if you click them.

## Microsoft Store

If you install SINKHOLE from the Microsoft Store, Microsoft handles the download and updates, and may give the developer
overall numbers such as installs, ratings and crashes, under
[Microsoft's own privacy statement](https://privacy.microsoft.com/privacystatement). SINKHOLE adds nothing to that.

## Our website

[hole.cyberdynenetwork.com](https://hole.cyberdynenetwork.com/) has the help and this policy. It sets no cookies, runs no
scripts and has no analytics. Cloudflare hosts it, and handles technical details such as your IP address to deliver the
pages and keep them safe. If you write to us, we use your message only to answer you.

## Removing your data

- **From the Microsoft Store:** uninstalling SINKHOLE removes its settings too.
- **The standalone app:** delete the folder `%APPDATA%\Sinkhole`.

## Changes

If this policy changes, the new one is published at [hole.cyberdynenetwork.com/privacy](https://hole.cyberdynenetwork.com/privacy/)
with a new date, before a version that needs it comes out.

## Contact

SINKHOLE is made by cyberdynenetwork.com. Write to support@cyberdynenetwork.com.
