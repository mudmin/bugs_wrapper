# UserSpice Wrapper

A small Windows desktop app that wraps a website ([bugs.userspice.com](https://bugs.userspice.com) by default)
in its own window using Microsoft Edge WebView2. It shows:

- **The site knows it's wrapped.** The app adds `UserSpiceWrapper/<version>` to the end of the
  normal Edge user-agent, so the server can tell on every request.
- **The page can talk to the app.** A small JSON bridge lets the page do things a browser tab can't:
  native notifications, a real Save As dialog, and printing straight to the default printer.
- **It stays on its site.** Only the configured origin loads inside the app. Every other link opens
  in your default browser.

## Run it

Download [`dist/UserSpiceWrapper.exe`](dist/UserSpiceWrapper.exe) (and optionally
[`dist/api.dat`](dist/api.dat)), put them in the same folder, and run the exe. .NET is bundled into the exe, so nothing needs installing. WebView2 is part of Windows 11; on an
older Windows 10 PC the app offers the download page if it's missing.

The exe isn't code-signed, so Windows SmartScreen may say "Windows protected your PC". Click
**More info**, then **Run anyway**.

Your login and settings live in `%LOCALAPPDATA%\UserSpice Wrapper\` (browser profile, `logs\`,
window position). Delete that folder to start fresh.

## Point it at another site: api.dat

`api.dat` sits next to the exe. The first URL is the start page:

```
# Lines starting with # are ignored.
https://bugs.userspice.com/
```

- The start URL's origin (`scheme://host[:port]`) loads inside the app. Add more URLs, one per line,
  to allow other origins too (a single sign-on server, for example).
- https only, except `http://localhost` for testing.
- No `api.dat` means `https://bugs.userspice.com/`.

## Detect the app on your site

Copy the `site/` files to your site.

**Server side (PHP):**

```php
require_once 'wrapper_mode.php';   // in UserSpice: from usersc/includes/custom_functions.php

if (uswIsWrapped()) {               // uswVersion() gives "0.1.0", or null in a browser
    // hide "get the desktop app" banners, show app-only buttons...
}
echo uswScript('/path/to/userspice-wrapper.js');   // prints the bridge script only inside the app
```

A user-agent can be faked, so use this for presentation only and never to grant access. The bridge
itself only works inside the real app.

**Page side (JavaScript):** `userspice-wrapper.js` defines `window.usWrapper` only inside the app.
Every call returns a Promise:

| Call | Does | Result |
|---|---|---|
| `usWrapper.status()` | What the app is | `{ app, version, bridge, features }` |
| `usWrapper.notify(title, message)` | Windows notification | `{ shown: true }` |
| `usWrapper.saveText(name, text)` | Save As dialog, then writes the text | `{ saved, fileName }` |
| `usWrapper.saveBase64(name, base64)` | Same, for binary files (20 MB max) | `{ saved, fileName }` |
| `usWrapper.print()` | Windows print dialog for the page | `{ shown: true }` |
| `usWrapper.print({ silent: true })` | Prints the page to the default printer, no dialog | `{ printed: true }` |

Failures reject with an `Error` carrying a `.code` (`bad_args`, `too_large`, `printer_unavailable`,
`print_failed`, `unknown_type`, `internal`). `saveFile` returns only the file name the user chose,
never the folder.

`site/wrapper_demo.php` is a demo page with a button for each call. Open it in a browser and in the
app to see the difference.

### Wire format

If you'd rather not use the script, the bridge is plain WebView2 messaging:

```js
chrome.webview.postMessage({ v: 1, id: 'r1', type: 'notify', args: { title: 'Hi', message: 'There' } });
chrome.webview.addEventListener('message', e => {
  // e.data: { v: 1, id: 'r1', ok: true, result: {...} }
  //     or  { v: 1, id: 'r1', ok: false, error: { code, message } }
});
```

The app answers only the top-level page, and only when that page is on an allowed origin.

## Build

Needs the .NET 10 SDK.

```
dotnet build src\UserSpiceWrapper
.\publish.ps1            # dist\UserSpiceWrapper.exe (self-contained, single file) + dist\api.dat
```

Debug builds also enable DevTools (F12) and accept the self-signed certificate of a local test
server on `https://localhost`.

## License

MIT. See [LICENSE](LICENSE).
