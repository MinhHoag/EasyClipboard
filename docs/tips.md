# Handy extras

Once [EasyClipboard is set up](install.md), a few more things you can do.

Looking for the Action button, Control Center, home screen icons or Back Tap? They're in the setup guide: [Put it one tap away](install.md#put-it-one-tap-away).

---

## Full-size photos and any file with Taildrop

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

> [!NOTE]
> Screenshot to add: the "Send with Tailscale" right-click menu on Windows.
<!-- SCREENSHOT: pc-send-with-tailscale.png -->
