/*
 * UserSpice Wrapper: page side of the bridge.
 *
 * Defines window.usWrapper only inside the desktop app. Every call returns a Promise.
 *
 *   if (window.usWrapper) {
 *     const s = await usWrapper.status();          // { app, version, bridge, features }
 *     await usWrapper.notify('Saved', 'Issue #12 updated');
 *     await usWrapper.saveText('notes.txt', 'hello');
 *     await usWrapper.print();                      // Windows print dialog
 *     await usWrapper.print({ silent: true });      // straight to the default printer
 *   }
 *
 * Errors reject with an Error that has a .code (e.g. "bad_args", "printer_unavailable").
 */
(function () {
  'use strict';
  var webview = window.chrome && window.chrome.webview;
  if (!webview || !/\bUserSpiceWrapper\/\d/.test(navigator.userAgent) || window.usWrapper) {
    return;
  }

  var VERSION = 1;
  var pending = {};
  var seq = 0;

  webview.addEventListener('message', function (e) {
    var m = e.data;
    if (!m || m.v !== VERSION || typeof m.id !== 'string' || !pending[m.id]) {
      return;
    }
    var p = pending[m.id];
    delete pending[m.id];
    if (m.ok) {
      p.resolve(m.result);
    } else {
      var err = new Error((m.error && m.error.message) || 'The app could not do that.');
      err.code = (m.error && m.error.code) || 'internal';
      p.reject(err);
    }
  });

  function call(type, args) {
    return new Promise(function (resolve, reject) {
      var id = 'r' + (++seq) + '-' + Date.now().toString(36);
      pending[id] = { resolve: resolve, reject: reject };
      webview.postMessage({ v: VERSION, id: id, type: type, args: args || {} });
    });
  }

  window.usWrapper = {
    call: call,
    status: function () { return call('status'); },
    notify: function (title, message) { return call('notify', { title: title, message: message }); },
    saveText: function (name, text) { return call('saveFile', { name: name, text: String(text) }); },
    saveBase64: function (name, base64) { return call('saveFile', { name: name, base64: base64 }); },
    print: function (options) { return call('print', options || {}); }
  };

  document.dispatchEvent(new CustomEvent('uswrapper:ready'));
})();
