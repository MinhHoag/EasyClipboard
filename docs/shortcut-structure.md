# Inside the Shortcuts

Broke a Shortcut while editing it? Find it below and compare yours with the picture. The orange numbers mark the actions that matter most; everything else can look a little different and still work.

The quickest fix is often to delete the Shortcut and install it again from the [Shortcut links](install.md#shortcut-links). Run **First time Setup** again afterwards.

| Shortcut | What to check first |
| --- | --- |
| [First time Setup](#first-time-setup) | It scans the QR code, splits it into lines, then saves the values |
| [ECSend](#ecsend) | It reads the saved values and sends the clipboard |
| [ECReceive](#ecreceive) | It reads the saved values and copies the reply |

---

## First time Setup

Pairs your iPhone with your PC once. ECSend and ECReceive use what it saves.

<p align="center"><img src="images/guide/first-time-setup.svg" width="500" alt="First time Setup, every action in order, with numbered marks on the actions that matter most"></p>

The orange numbers mark the actions to check first:

1. **Scan QR or barcode** reads the code in **Set up iPhone** on your PC.
2. **Split by New Lines** breaks the code into its four lines.
3. **If Item from List is not EasyClipboard-1** checks the first line, so a different QR code is rejected.
4. **Items 2, 3 and 4** are SendURL, ReceiveURL and Auth Key, in that order.
5. **Dictionary** and **Store as EasyClipboardInfo** save the three values. ECSend and ECReceive read them from there.


## ECSend

Copies your iPhone clipboard to the PC. Text and photos both go straight to EasyClipboard.

<p align="center"><img src="images/guide/ecsend.svg" width="500" alt="ECSend, every action in order, with numbered marks on the actions that matter most"></p>

The orange numbers mark the actions to check first:

1. **Get EasyClipboardInfo** reads Auth Key and SendURL, saved by "First time Setup".
2. **TransferID** is set once per run, so the PC can spot a repeat.
3. **If File Extension is png** skips the conversion for photos that are already PNG.
4. **Resize to width 2048** keeps big photos quick to send. Everything else is converted to PNG, because the PC only accepts PNG.
5. **Get contents of SendURL** posts JSON with the header `Authorization: Bearer <Auth Key>`: `version` 1, `transferId`, then `contentType` `image/png` with `dataBase64` for a photo, or `text/plain` with `text` for text. `transferId` must look like 8-4-4-4-12 hex characters.
6. **ok**, **saved** and **clipboardUpdated** come back from the PC. If any is No, the Shortcut shows the reply.

For a full-size photo or any other file, see [Taildrop in Handy extras](tips.md#full-size-photos-and-any-file-with-taildrop).


## ECReceive

Gets your PC clipboard and copies it on the iPhone, text or image.

<p align="center"><img src="images/guide/ecreceive.svg" width="500" alt="ECReceive, every action in order, with numbered marks on the actions that matter most"></p>

The orange numbers mark the actions to check first:

1. **Get EasyClipboardInfo** reads Auth Key and ReceiveURL, saved by "First time Setup".
2. **Get contents of ReceiveURL** uses method GET with the header `Authorization: Bearer <Auth Key>`. The PC answers with the clipboard's text or PNG image.
3. **If Type is Dictionary** catches problems. When something goes wrong, the PC answers with a JSON message instead, and the Shortcut shows it.
4. **Copy to clipboard** puts the text or image on your iPhone, ready to paste.

