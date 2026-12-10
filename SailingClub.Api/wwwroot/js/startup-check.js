// Safety net: if the module graph fails to load (missing file, syntax error) say so instead of showing a blank page.
// A plain script, not a module, so it still runs when the modules fail. A separate file because the
// Content-Security-Policy (SecurityHeaders.cs) does not allow inline scripts.
setTimeout(function () {
  var a = document.getElementById('app');
  if (!window.__clubReady && a) {
    a.removeAttribute('v-cloak');
    a.innerHTML = '<p class="startup-failed">The app did not start. Press F12 and check the Console tab for errors.</p>';
  }
}, 5000);
