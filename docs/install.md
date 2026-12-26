# Set up EasyClipboard

Everything you need, in order: EasyClipboard and Tailscale on your PC, Tailscale on your iPhone, three Shortcuts, then one scan to pair them.

Each step says where it happens: **On your PC**, **On your iPhone**, or both. On iPhone steps, scan the QR code with the camera or tap the link.

<p align="center"><img src="images/setup-steps.svg" width="780" alt="Six steps: 1 install EasyClipboard on the PC, 2 Tailscale on the PC, 3 Tailscale on the iPhone, 4 install the three Shortcuts, 5 pair with Set up iPhone and First time Setup, 6 test it."></p>

> [!IMPORTANT]
> **Tap "Always Allow" on first run.** The first time each Shortcut reads your clipboard, sends to your PC or saves your info, iPhone asks for permission. Tap **Always Allow** each time. With **Allow Once**, it asks again on every run.

---

## Step 1. Install EasyClipboard

**On your PC.**

1. Open the [latest release](https://github.com/MinhHoag/EasyClipboard/releases/latest).
2. Under **Assets**, download **EasyClipboard.Desktop-win-Setup.exe** and open it. EasyClipboard installs and starts.

<p align="center"><img src="images/guide/pc-install-easyclipboard.svg" width="620" alt="The latest release page with the Setup file highlighted under Assets"></p>

The first launch shows a short tour. After that, **Settings > Windows > Start minimized** is on by default. Double-click the tray icon or launch EasyClipboard again to open the window. Turn off **Close to tray** to start minimized on the taskbar instead.

**Start with Windows** is separate. Turn it on to start receiving when you sign in. If Tailscale is still connecting, EasyClipboard retries automatically. Right-click the tray icon to start, pause or stop receiving. Stop also cancels a pending retry.

![Windows startup options in Settings](images/settings-dark.png)

Installed copies check for updates at launch, even when minimized. If an update is available in the background, right-click the tray icon to review it. Downloads and restarts require confirmation. You can also use **Settings > Updates > Check now**.

**Upgrading from 0.2.16** uses the existing Windows profile, pairing and history limits. The first launch builds an encrypted history index. Keep the app open while clips load. For a portable upgrade, quit the old copy from the tray, extract the new ZIP into a fresh folder and run EasyClipboard.exe. If you moved it, turn Start with Windows off and back on to update the shortcut.

## Step 2. Install Tailscale on your PC

**On your PC.** Tailscale is a free private network between your own devices. EasyClipboard sends your clipboard through it, so it works on any Wi-Fi or cellular.

1. Download Tailscale for Windows from [tailscale.com/download](https://tailscale.com/download) and install it.
2. Sign in. Pick the account you'll also use on your iPhone (Google, Microsoft, Apple or GitHub).
3. Click the Tailscale icon by the clock. It should say **Connected**.

<p align="center"><img src="images/guide/pc-tailscale-tray.svg" width="620" alt="Tailscale in the Windows system tray showing Connected"></p>

## Step 3. Install Tailscale on your iPhone

**On your iPhone.**

<p align="center"><a href="https://apps.apple.com/us/app/tailscale/id1470499037"><img src="images/qr/tailscale-app.svg" width="230" alt="QR code for Tailscale on the App Store"></a></p>

1. Scan the code, or [open Tailscale on the App Store](https://apps.apple.com/us/app/tailscale/id1470499037), and install it.
2. Sign in with the **same account** as your PC.
3. When iOS asks to add a VPN configuration, tap **Allow**.
4. Turn Tailscale **on**. Your iPhone and your PC should both show a green dot.

<p align="center"><img src="images/guide/tailscale-connected.svg" width="260" alt="Tailscale app connected, with your iPhone and your PC listed"></p>

## Step 4. Install the three Shortcuts

**On your iPhone.** Install them **in this order**: ECSend and ECReceive read what First time Setup saves.

<table align="center">
<tr>
<td align="center"><a href="https://www.icloud.com/shortcuts/d55a4ed64f664e96a8125cb40915aaa5"><img src="images/qr/first-time-setup.svg" width="200" alt="QR code for the First time Setup Shortcut"></a><br><b>1.</b> <a href="https://www.icloud.com/shortcuts/d55a4ed64f664e96a8125cb40915aaa5">First time Setup</a></td>
<td align="center"><a href="https://www.icloud.com/shortcuts/69ad80f3be29405185001dcbfccc93ec"><img src="images/qr/ecsend.svg" width="200" alt="QR code for the ECSend Shortcut"></a><br><b>2.</b> <a href="https://www.icloud.com/shortcuts/69ad80f3be29405185001dcbfccc93ec">ECSend</a></td>
<td align="center"><a href="https://www.icloud.com/shortcuts/19b847527a3542feac2368eebd63b911"><img src="images/qr/ecreceive.svg" width="200" alt="QR code for the ECReceive Shortcut"></a><br><b>3.</b> <a href="https://www.icloud.com/shortcuts/19b847527a3542feac2368eebd63b911">ECReceive</a></td>
</tr>
</table>

For each one: scan the code or tap its name, then tap **Add Shortcut**.

| Shortcut | What it does |
| --- | --- |
| **First time Setup** | Scans the code from your PC and saves the addresses and key, once |
| **ECSend** | Sends what you copied on iPhone, text or a photo, to the PC |
| **ECReceive** | Brings what you copied on the PC to your iPhone |

## Step 5. Pair your iPhone with your PC

**On your PC, then your iPhone.**

**On your PC:** in EasyClipboard, pick your **Tailscale** address, press **Start receiving** (the play icon), then click **Set up iPhone**. The status should say **Active**. The example below shows where the controls are before you connect.

<p align="center"><img src="images/home-light.png" width="780" alt="EasyClipboard Home with the network selector, play button and Set up iPhone"></p>

The **Set up your iPhone** window shows a QR code. **On your iPhone**, run **First time Setup** and scan it.

<p align="center"><img src="images/guide/scan-pair.svg" width="740" alt="The PC's Set up your iPhone window showing the QR code, and the iPhone camera scanning it"></p>

On your iPhone, each screen starts with the heading First time Setup shows:

1. **Setup Instructions**: tap **OK**, then scan the code in **Set up your iPhone** on your PC.

<p align="center"><img src="images/guide/setup-instructions.svg" width="240" alt="Setup Instructions asking you to scan the QR code, with OK highlighted"></p>

2. **SendURL, ReceiveURL, AuthKey**: check they match **Setup values** on your PC, then tap **Done**.

<p align="center"><img src="images/guide/setup-details.svg" width="240" alt="The values read from the QR code, with Done highlighted"></p>

3. **Are these details correct?**: tap **Save**.

<p align="center"><img src="images/guide/setup-save.svg" width="240" alt="Are these details correct? with Save highlighted"></p>

That's it. ECSend and ECReceive use these saved values from now on.

> [!CAUTION]
> The QR code contains your pairing key, which works like a password for your clipboard. Don't post it or share a screenshot of it. If it gets out, click **Replace pairing key** in **Set up your iPhone**, then run "First time Setup" again.

**Changed something on the PC?** If you replace the key or your PC gets a new address, run "First time Setup" again and scan the new code. ECSend and ECReceive don't need changing.

## Step 6. Test it

**On both.**

<p align="center"><img src="images/guide/test-flow.svg" width="760" alt="Test: Send copies from iPhone to PC in four steps; Receive brings PC content back to the iPhone in four steps"></p>

1. **Send:** copy some text on your iPhone, run **ECSend**, then press **Ctrl+V** on the PC.
2. **Photos:** copy a photo and run ECSend. It lands on the PC clipboard the same way.
3. **Receive:** copy something on the PC, run **ECReceive**, then paste on your iPhone.

> [!TIP]
> **"Couldn't connect" or a timeout?** Tailscale on your iPhone is probably asleep. Open the **Tailscale** app, wait until it says connected, then run the Shortcut again.

Done. For full-size photos and any file, see [Taildrop below](#full-size-photos-and-any-file-with-taildrop).

## Put it one tap away

Pick where you want ECSend and ECReceive. You can use more than one.

| I want to… | Jump to |
| --- | --- |
| Press a button on the side of my iPhone | [Action button](#action-button) |
| Tap it from Control Center | [Control Center](#control-center) |
| Tap an icon on my home screen | [Home screen](#home-screen) |
| Tap the back of my phone | [Back Tap](#back-tap) |
| Pick Send or Receive from one menu | [One menu for both](#one-menu-for-both) |

### Action button

On iPhone 15 Pro and later.

**One Shortcut:** open **Settings → Action Button**, swipe to **Shortcut**, tap the name under it, and pick **ECSend**.

<p align="center"><img src="images/guide/action-button-ecsend.jpg" width="240" alt="Action Button set to the ECSend Shortcut"></p>

**All three on one button:** put the Shortcuts in a folder and pick the folder instead. No extra Shortcut needed.

1. In **Shortcuts**, tap **Select**, tick **ECSend**, **ECReceive** and **First time Setup**, then tap the folder button at the bottom.

<p align="center"><img src="images/guide/shortcuts-select.svg" width="240" alt="The three EasyClipboard Shortcuts selected, with the folder button highlighted"></p>

2. Tap **New Folder** and name it **EasyClipboard**.

<p align="center"><img src="images/guide/shortcuts-new-folder.svg" width="240" alt="Select a Folder sheet with New Folder highlighted"></p>

3. In **Settings → Action Button**, swipe to **Shortcut**, tap the name under it, and pick your **EasyClipboard** folder. It then reads **Show** followed by the folder's name.

<p align="center"><img src="images/guide/action-button-show-folder.jpg" width="240" alt="Action Button set to Shortcut, showing a folder of Shortcuts"></p>

Pressing the Action button now opens the folder, and you tap the one you want.

<p align="center"><img src="images/guide/action-button-folder.svg" width="240" alt="The Action button opening the EasyClipboard folder with ECSend, ECReceive and First time Setup"></p>

### Control Center

On iOS 18 and later.

1. Swipe down from the top-right corner to open Control Center.
2. Tap **+** at the top left, then **Add a Control**.
3. Search for **Shortcut**, tap it, and choose **ECSend**.
4. Repeat for **ECReceive**.

### Home screen

1. In **Shortcuts**, press and hold **ECSend**.
2. Tap **Share**, then **Add to Home Screen**.
3. Optionally rename it to **Send** and pick an icon, then tap **Add**.
4. Repeat for **ECReceive**, or add just the menu Shortcut below.

<p align="center"><img src="images/guide/home-screen.svg" width="240" alt="Home screen with Send and Receive icons"></p>

You can also add a **Shortcuts widget** to your home screen to show several Shortcuts at once.

### Back Tap

Double-tap or triple-tap the back of your iPhone to run a Shortcut.

1. Open **Settings → Accessibility → Touch → Back Tap**.
2. Choose **Double Tap** or **Triple Tap**.
3. Scroll to **Shortcuts** and pick **ECSend** or **EasyClipboard Menu**.

### One menu for both

For the Action button, the folder above is simpler. For a home screen icon or Back Tap, make a small Shortcut that asks "Send or Receive?":

1. In **Shortcuts**, tap **+** to make a new Shortcut. Name it **EasyClipboard Menu**.
2. Add the **Choose from Menu** action. Set the prompt to *What do you want to do?* and the two items to **Send to PC** and **Receive from PC**.
3. Under **Send to PC**, add **Run Shortcut** and pick **ECSend**.
4. Under **Receive from PC**, add **Run Shortcut** and pick **ECReceive**.
5. Optional: tap the Shortcut's icon to pick a color and symbol.

<p align="center"><img src="images/guide/shortcut-menu.svg" width="240" alt="A menu asking Send to PC or Receive from PC"></p>

---

### If something doesn't work

| What you see | Try this |
| --- | --- |
| "Couldn't connect", a timeout, or "Tailscale is not running" | Open the **Tailscale** app on iPhone and wait until it says connected, then run the Shortcut again. Keeps happening? Go to **Settings → Tailscale** and turn on **Background App Refresh**. |
| It keeps asking for permission | You tapped **Allow Once**. Run it again and tap **Always Allow**. |
| Still can't connect | Is Tailscale **Connected** on both devices? Is EasyClipboard showing a green dot (press **play**)? |
| "…does not match this running receiver's pairing key" | The saved key is old. Run "First time Setup" and scan the current setup code. |
| "…this receiver expects 64" | Extra spaces or the word "Bearer" got pasted into the key. Paste only the 64-character code. |
| ECSend or ECReceive says it can't find your info | Run "First time Setup" and scan the code again. If you installed ECSend first, that's fine, just run First time Setup now. |
| A big photo takes a while | It's converted and sent over your network. For full-size photos and other files, use [Taildrop](#full-size-photos-and-any-file-with-taildrop). |
| "…turn on Let iPhone get this PC's clipboard" | In EasyClipboard's Settings, turn on **Let iPhone get this PC's clipboard**, and make sure it's receiving (green dot). |
| You edited a Shortcut and now it's broken | Compare it with [Inside the Shortcuts](shortcut-structure.md), or reinstall it from the links below. |

### Shortcut links

Can't scan? Send these to your phone, then install them in this order:

1. [First time Setup][settings]
2. [ECSend][push]
3. [ECReceive][pull]

---

## Handy extras

### Full-size photos and any file with Taildrop

ECSend sends photos at a size that's quick to paste. For a full-size, sharp photo, or any other file, use **Taildrop**, which is part of Tailscale. You don't need EasyClipboard for this.

**Turn it on once.** Taildrop is off until you opt in ([Tailscale's docs](https://tailscale.com/docs/features/taildrop#enable-taildrop-for-your-network)):

1. On any device, open the admin console's [General settings](https://console.tailscale.com/admin/settings/general).
2. Turn on **Send Files**.

<p align="center"><img src="images/guide/taildrop-send-files.svg" width="560" alt="Admin console with the Send Files setting turned on"></p>

**iPhone → PC**

1. Open the file or photo and tap **Share**.
2. Choose **Tailscale** (it may be under **More** the first time), then your PC.
3. It lands in the PC's **Downloads** folder.

<p align="center"><img src="images/guide/share-tailscale.svg" width="240" alt="Share sheet with Tailscale highlighted"></p>

**PC → iPhone**

Right-click the file in File Explorer and choose **Send with Tailscale**, then pick your iPhone. A notification appears on the phone, and the file opens in the **Files** app.


[settings]: https://www.icloud.com/shortcuts/d55a4ed64f664e96a8125cb40915aaa5
[push]: https://www.icloud.com/shortcuts/69ad80f3be29405185001dcbfccc93ec
[pull]: https://www.icloud.com/shortcuts/19b847527a3542feac2368eebd63b911
