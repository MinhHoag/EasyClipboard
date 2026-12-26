<p align="center"><img src="assets/easyclipboard-icon-dots.svg" width="96" alt="EasyClipboard icon"></p>

<h1 align="center">EasyClipboard</h1>

<p align="center">Copy on your iPhone, paste on your Windows PC. And back again.</p>

<p align="center">
  <a href="https://github.com/MinhHoag/EasyClipboard/releases/latest"><b>Download</b></a> ·
  <a href="docs/install.md"><b>Set up EasyClipboard</b></a> ·
  <a href="docs/tips.md"><b>Handy extras</b></a>
</p>

---

## What it does

> [!NOTE]
> **Currently tested only with an iPhone and a Windows PC.** Other phones and computers aren't supported yet.

- **Send:** copy text or a photo on your iPhone, run a Shortcut, press **Ctrl+V** on your PC.
- **Receive:** copy on your PC, run a Shortcut, paste on your iPhone.
- **History:** every item is kept on your PC, encrypted, with a calendar that sorts it by day.
- **Private:** it runs over [Tailscale](https://tailscale.com), your own private network, so it works on any Wi-Fi or cellular. No cloud service stores your clipboard.

<p align="center"><img src="docs/images/how-it-works.svg" width="780" alt="Send: copy on iPhone, run ECSend, it travels over Tailscale to EasyClipboard on the PC, then Ctrl+V in any app. Receive: copy on the PC, run ECReceive on the iPhone, EasyClipboard replies over Tailscale, then paste on the iPhone."></p>

## Screenshots

| Home (dark) | Home (light) |
| --- | --- |
| ![Home screen in dark mode with searchable history](docs/images/home-dark.png) | ![Home screen in light mode with a photo preview](docs/images/home-light.png) |
| **Calendar** | **Customize** |
| ![Week calendar with copied items sorted by day](docs/images/calendar-light.png) | ![Customize page with theme and icon choices](docs/images/customize-dark.png) |

<sub>Screenshots use sample data.</sub>

## Get started

About 10 minutes. You need your Windows PC, your iPhone and a free Tailscale account.

<table>
<tr>
<td width="150" align="center"><h1>1</h1><b>Download</b></td>
<td>

Get **EasyClipboard.Desktop-win-Setup.exe** from the [latest release](https://github.com/MinhHoag/EasyClipboard/releases/latest), open it, and EasyClipboard installs and starts.

</td>
</tr>
<tr>
<td width="150" align="center"><h1>2</h1><b>Set up</b></td>
<td>

Follow the **[setup guide](docs/install.md)**. It walks you through each step with pictures, and QR codes you scan with your iPhone:

1. [Install EasyClipboard](docs/install.md#step-1-install-easyclipboard) on your PC
2. [Install Tailscale on your PC](docs/install.md#step-2-install-tailscale-on-your-pc) and [on your iPhone](docs/install.md#step-3-install-tailscale-on-your-iphone), same account
3. [Install the three Shortcuts](docs/install.md#step-4-install-the-three-shortcuts), in order
4. [Pair](docs/install.md#step-5-pair-your-iphone-with-your-pc): click **Set up iPhone** on the PC and scan its code with "First time Setup"
5. [Test it](docs/install.md#step-6-test-it), then [put it one tap away](docs/install.md#put-it-one-tap-away) (Action button, Control Center, home screen, Back Tap)

</td>
</tr>
<tr>
<td width="150" align="center"><h1>3</h1><b>Handy extras</b></td>
<td>

[Tips](docs/tips.md) for full-size photos and any file with Taildrop, and more.

</td>
</tr>
</table>

When you first open EasyClipboard, a short tour shows you where everything is. Rerun it any time from **Settings > About > Take the tour**.

After the tour, EasyClipboard starts minimized by default. Open it again or double-click its tray icon. Right-click the icon to start, pause or stop receiving. **Settings > Windows** controls startup and tray behavior. Installed copies check for updates on launch and ask before downloading.

## Find a clip

Press **Ctrl+F** to search saved text and photo labels. Use **All**, **Images** or **Text** to narrow the results. **Enter** or **Down** in the search box selects the first match. In the list, **Enter** or **Ctrl+C** copies the selected clip, **Delete** removes it, and **Esc** clears the search. Clear the search before clearing history or removing duplicates.

![Search results for a grocery list](docs/images/search-light.png)

## Privacy and security

- History stays on your PC under `%LOCALAPPDATA%\EasyClipboard`, encrypted for your Windows account. Defaults: 30 days, 200 items, 256 MB (**Settings > Storage limit > Edit limits**).
- Every transfer needs your **pairing key**. You can replace it any time in **Set up iPhone**; old Shortcuts then stop working until you run "First time Setup" again.
- Receive only reads the PC clipboard when your Shortcut asks, and only while **Let iPhone get this PC's clipboard** is on in Settings.
- Nothing is typed or pasted for you, and nothing watches your iPhone's clipboard.

---

## For developers

### Run from source

Double-click **Start EasyClipboard.cmd**, or run:

```powershell
.\scripts\run.ps1
```

You need the **.NET 10 SDK** (the scripts use a local copy in `.tools/` if present). The first restore needs internet. With **Developer mode** unlocked, **Restart EasyClipboard** in the tray rebuilds and reopens a source build without touching your data.

Run the checks with:

```powershell
.\scripts\check.ps1
```

### Package and publish a release

```powershell
pwsh -File scripts/package.ps1 -Version 0.2.12
```

This builds a self-contained x64 **Setup** and portable ZIP under `artifacts/<version>/release`. Run Setup as your normal Windows user; if it fails, extract the portable ZIP and run `EasyClipboard.exe`, or run Setup with `--log <file>` for diagnostics.

**Updates.** Each build looks for updates on this repository's GitHub Releases (taken from the `origin` remote), or on `-UpdateFeed <https URL>`. Installed copies check on launch and ask before downloading. A Setup file installs the version it was built from; an older Setup reaches the newest version on first launch. A GitHub feed needs the repository to be public, since no token is built into the app.

To publish, set `$env:GITHUB_TOKEN`, then add `-Publish`. The release is uploaded as `v<version>`. Builds without a signing certificate are unsigned.

### More detail

| Topic | Doc |
| --- | --- |
| Protocol, storage, and clipboard design | [architecture.md](docs/architecture.md) |
| Building the Shortcuts by hand | [shortcut.md](docs/shortcut.md), [get-from-pc.md](docs/get-from-pc.md) |
| Tailscale networking and firewall troubleshooting | [tailscale.md](docs/tailscale.md) |
| Home Wi-Fi and hotspot modes (Developer mode) | [setup.md](docs/setup.md), [connection-options.md](docs/connection-options.md) |
| Third-party components | [dependencies.md](docs/dependencies.md) |

Developer mode (**Settings → Developer mode**) unlocks home Wi-Fi and hotspot modes. It is a convenience switch for experiments, not a security control. The pairing key is what protects transfers. Home HTTP mode sends content and the key unencrypted on your local network; Tailscale mode carries the same HTTP inside Tailscale's encrypted tunnel.

### Status

The automated checks cover real loopback HTTP/HTTPS requests, authentication, malformed input, text and image persistence, retries, retention, and reverse transfers, with the Windows clipboard simulated. Text and photo transfers have been tested from an iPhone on home Wi-Fi. Cellular use, hotspot mode, and installer upgrades still need device testing.

No real pairing keys, certificates, or clipboard contents belong in the repository.

## License

[MIT](LICENSE)

<sub>EasyClipboard is not affiliated with or endorsed by Tailscale Inc. or Apple Inc.</sub>
