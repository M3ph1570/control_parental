(function () {
  if (window.__perDevicePinLock) return;
  window.__perDevicePinLock = true;

  var statusCache = null;

  function api(path, options) {
    options = options || {};
    var headers = options.headers || {};
    headers['Content-Type'] = 'application/json';
    if (window.ApiClient && ApiClient.accessToken) {
      headers['X-Emby-Token'] = ApiClient.accessToken();
    }
    return fetch(path, {
      method: options.method || 'GET',
      headers: headers,
      credentials: 'same-origin',
      body: options.body ? JSON.stringify(options.body) : undefined
    }).then(function (res) {
      return res.json().catch(function () { return {}; }).then(function (body) {
        if (!res.ok) throw body;
        return body;
      });
    });
  }

  function loadStatus() {
    return api('/PerDevicePinLock/Status').then(function (data) {
      statusCache = data;
      return data;
    }).catch(function () { return null; });
  }

  function askPin() {
    return new Promise(function (resolve) {
      var overlay = document.createElement('div');
      overlay.className = 'dialogContainer';
      overlay.innerHTML =
        '<div class="dialog dialog-fixedSize dialog-small opened">' +
        '<div class="dialogContent">' +
        '<div class="dialogHeader"><h3 class="dialogHeaderTitle">Parental PIN</h3></div>' +
        '<p>Enter the PIN to open this protected library on this device only.</p>' +
        '<input class="emby-input" id="pdpin-input" type="password" inputmode="numeric" autocomplete="off" />' +
        '<p id="pdpin-error" style="color:#e57373" hidden>Incorrect PIN.</p>' +
        '<button is="emby-button" class="raised button-submit emby-button" id="pdpin-ok" type="button">Unlock</button>' +
        '<button is="emby-button" class="emby-button" id="pdpin-cancel" type="button">Cancel</button>' +
        '</div></div>';
      document.body.appendChild(overlay);
      var input = overlay.querySelector('#pdpin-input');
      input.focus();
      function close(value) {
        overlay.remove();
        resolve(value);
      }
      overlay.querySelector('#pdpin-cancel').onclick = function () { close(null); };
      overlay.querySelector('#pdpin-ok').onclick = function () {
        var pin = input.value || '';
        api('/PerDevicePinLock/Unlock', { method: 'POST', body: { pin: pin } })
          .then(function () { close(true); })
          .catch(function () { overlay.querySelector('#pdpin-error').hidden = false; });
      };
    });
  }

  function hash() {
    return (location.hash || '').toLowerCase();
  }

  function looksProtected(status) {
    if (!status || !status.requiresPin || status.unlocked) return false;
    var h = hash();
    var libs = status.protectedLibraries || [];
    for (var i = 0; i < libs.length; i++) {
      var id = String(libs[i].id || '').replace(/-/g, '').toLowerCase();
      var name = String(libs[i].name || '').toLowerCase();
      if ((id && h.indexOf(id) >= 0) || (name && h.indexOf(encodeURIComponent(name)) >= 0) || (name && h.indexOf(name) >= 0)) {
        return true;
      }
    }
    var patterns = (status.libraryNamePatterns || []).concat(status.liveTvPatterns || []);
    for (var j = 0; j < patterns.length; j++) {
      var p = String(patterns[j] || '').toLowerCase();
      if (p && h.indexOf(p) >= 0) return true;
    }
    return h.indexOf('livetv') >= 0 && (status.liveTvPatterns || []).length > 0 && /adult|xxx|18|hentai|nsfw/.test(h);
  }

  var prompting = false;
  function evaluate() {
    var h = hash();
    if (h.indexOf('/home') >= 0 || h === '' || h === '#/' || h.indexOf('login') >= 0) {
      api('/PerDevicePinLock/Lock', { method: 'POST', body: {} }).catch(function () {});
      statusCache = null;
      return;
    }
    loadStatus().then(function (status) {
      if (!looksProtected(status) || prompting) return;
      prompting = true;
      askPin().then(function (ok) {
        prompting = false;
        if (ok) location.reload();
      });
    });
  }

  window.addEventListener('hashchange', evaluate);
  document.addEventListener('viewshow', evaluate);
  setTimeout(evaluate, 800);

  var originalFetch = window.fetch;
  window.fetch = function () {
    var url = String(arguments[0] && arguments[0].url ? arguments[0].url : arguments[0] || '');
    if (url.indexOf('/Sessions/Logout') >= 0) {
      api('/PerDevicePinLock/Lock', { method: 'POST', body: {} }).catch(function () {});
    }
    return originalFetch.apply(this, arguments);
  };
})();
