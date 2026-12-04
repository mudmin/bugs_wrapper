<?php
/*
 * UserSpice Wrapper: is this request coming from the desktop app?
 *
 * The app adds "UserSpiceWrapper/<version>" to the end of the normal Edge user-agent, so the
 * server can tell on every request (no session flag, no query string).
 *
 * Use it for presentation only: showing app-only buttons, hiding "download the app" banners.
 * Anyone can fake a user-agent, so never use it to grant access. The page script below only
 * works for real inside the app anyway, because the bridge needs window.chrome.webview.
 *
 * In UserSpice: require_once this from usersc/includes/custom_functions.php.
 */

/** The app's version ("0.1.0"), or null when this isn't the app. */
function uswVersion(): ?string
{
    $ua = $_SERVER['HTTP_USER_AGENT'] ?? '';
    return preg_match('~\bUserSpiceWrapper/(\d+(?:\.\d+){0,3})\b~', $ua, $m) ? $m[1] : null;
}

function uswIsWrapped(): bool
{
    return uswVersion() !== null;
}

/** The bridge client's <script> tag, only inside the app. $src is the URL of userspice-wrapper.js. */
function uswScript(string $src): string
{
    if (!uswIsWrapped()) {
        return '';
    }
    return '<script src="' . htmlspecialchars($src, ENT_QUOTES, 'UTF-8') . '"></script>';
}
