<?php
/*
 * UserSpice Wrapper demo page. Put it (with wrapper_mode.php and userspice-wrapper.js) on the site
 * the app opens, then visit it in a normal browser and in the app.
 */
require_once __DIR__ . '/wrapper_mode.php';
$version = uswVersion();
?><!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>UserSpice Wrapper demo</title>
<style>
  body { font-family: "Segoe UI", system-ui, sans-serif; max-width: 720px; margin: 40px auto; padding: 0 20px; color: #222; }
  .badge { display: inline-block; padding: 4px 10px; border-radius: 999px; font-size: 14px; }
  .yes { background: #d1e7dd; color: #0f5132; }
  .no { background: #e2e3e5; color: #41464b; }
  button { margin: 4px 6px 4px 0; padding: 8px 14px; border: 0; border-radius: 6px; background: #1c4587; color: #fff; cursor: pointer; }
  pre { background: #f6f8fa; padding: 12px; border-radius: 6px; white-space: pre-wrap; word-break: break-all; }
</style>
</head>
<body>
<h1>UserSpice Wrapper demo</h1>

<p>Server says:
<?php if ($version): ?>
  <span class="badge yes">Running in the app, version <?= htmlspecialchars($version) ?></span>
<?php else: ?>
  <span class="badge no">Normal browser</span>
<?php endif; ?>
</p>

<p>User-agent the server saw:</p>
<pre><?= htmlspecialchars($_SERVER['HTTP_USER_AGENT'] ?? '') ?></pre>

<?php if ($version): ?>
  <h2>Bridge</h2>
  <p>
    <button data-call="status">Status</button>
    <button data-call="notify">Notification</button>
    <button data-call="save">Save a file</button>
    <button data-call="print">Print dialog</button>
    <button data-call="silent">Print to default printer</button>
  </p>
  <pre id="out">Click a button.</pre>
  <?= uswScript('userspice-wrapper.js') ?>
  <script>
    (function () {
      var out = document.getElementById('out');
      function show(p) {
        p.then(function (r) { out.textContent = JSON.stringify(r, null, 2); })
         .catch(function (e) { out.textContent = 'Error (' + e.code + '): ' + e.message; });
      }
      var calls = {
        status: function () { return usWrapper.status(); },
        notify: function () { return usWrapper.notify('UserSpice Wrapper', 'Hello from ' + location.host); },
        save: function () { return usWrapper.saveText('wrapper-demo.txt', 'Saved from ' + location.href + ' at ' + new Date().toISOString() + '\n'); },
        print: function () { return usWrapper.print(); },
        silent: function () {
          return confirm('Print this page to the default printer, with no dialog?')
            ? usWrapper.print({ silent: true })
            : Promise.resolve({ printed: false, note: 'cancelled' });
        }
      };
      document.addEventListener('click', function (e) {
        var name = e.target.getAttribute && e.target.getAttribute('data-call');
        if (name && window.usWrapper) { show(calls[name]()); }
      });
    })();
  </script>
<?php endif; ?>
</body>
</html>
