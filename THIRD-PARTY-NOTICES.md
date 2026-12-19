# Third-party notices

SINKHOLE itself is under the [MIT License](LICENSE). The app you install also contains:

| What | By | License | Text |
|---|---|---|---|
| .NET runtime and Windows Desktop runtime (WPF, Windows Forms) | .NET Foundation and contributors, Microsoft | MIT, and the licenses of the parts they include | `licenses` folder next to the app; [dotnet/runtime](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT), [dotnet/wpf](https://github.com/dotnet/wpf/blob/main/LICENSE.TXT) |
| Windows SDK projection for .NET (C#/WinRT) | Microsoft | MIT; the Windows metadata under the Windows SDK license | [microsoft/CsWinRT](https://github.com/microsoft/CsWinRT/blob/master/LICENSE) |
| Space Grotesk | The Space Grotesk Project Authors | SIL Open Font License 1.1 | [LICENSE-SpaceGrotesk.txt](src/Sinkhole.App/Assets/Fonts/LICENSE-SpaceGrotesk.txt) |
| JetBrains Mono | The JetBrains Mono Project Authors | SIL Open Font License 1.1 | [LICENSE-JetBrainsMono.txt](src/Sinkhole.App/Assets/Fonts/LICENSE-JetBrainsMono.txt) |

The tests also use xunit (Apache 2.0) and the .NET test SDK (MIT). They aren't part of the app.

Pi-hole is a registered trademark of Pi-hole LLC. SINKHOLE is an independent app that talks to a Pi-hole through its
public API. It contains no Pi-hole code and isn't affiliated with or endorsed by Pi-hole.
