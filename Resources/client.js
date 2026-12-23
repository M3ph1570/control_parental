(function () {
  if (window.__perDevicePinLock) return;
  window.__perDevicePinLock = true;

  var statusCache = null;
  var prompting = false;

  function field(obj, camel, pascal) {
    if (!obj) return '';
    if (obj[camel] != null && obj[camel] !== '') return obj[camel];
    if (obj[pascal] != null && obj[pascal] !== '') return obj[pascal];
    return '';
  }

  function authHeaders() {
    var headers = { 'Content-Type': 'application/json' };
    try {
      if (window.ApiClient && ApiClient.accessToken) {
        var tok = ApiClient.accessToken();
        if (tok) {
          var deviceId = '';
          try { deviceId = ApiClient.deviceId ? ApiClient.deviceId() : ''; } catch (e0) {}
          headers['X-Emby-Token'] = tok;
          headers.Authorization = 'MediaBrowser Client="Jellyfin Web", Device="Web", DeviceId="' +
            deviceId + '", Version="1.0.0", Token="' + tok + '"';
        }
      }
    } catch (e1) {}
    return headers;
  }

  function api(path, options) {
    options = options || {};
    var method = options.method || 'GET';
    if (window.ApiClient && typeof ApiClient.ajax === 'function') {
      var req = {
        type: method,
        url: ApiClient.getUrl(String(path || '').replace(/^\//, '')),
        dataType: 'json'
      };
      if (options.body) {
        req.data = JSON.stringify(options.body);
        req.contentType = 'application/json';
      }
      return ApiClient.ajax(req);
    }
    return fetch(path, {
      method: method,
      headers: authHeaders(),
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
      input.addEventListener('keydown', function (ev) {
        if (ev.key === 'Enter') overlay.querySelector('#pdpin-ok').click();
      });
    });
  }

  function promptPin() {
    if (prompting) return;
    prompting = true;
    askPin().then(function (ok) {
      prompting = false;
      if (ok) location.reload();
    });
  }

  function hash() {
    return (location.hash || '').toLowerCase();
  }

  function hashNorm() {
    return hash().replace(/-/g, '');
  }

  function requiresPin(status) {
    return !!(status && (status.requiresPin || status.RequiresPin));
  }

  function isUnlocked(status) {
    return !!(status && (status.unlocked || status.Unlocked));
  }

  function looksProtected(status) {
    if (!status || !requiresPin(status) || isUnlocked(status)) return false;
    var h = hash();
    var hn = hashNorm();
    var libs = status.protectedLibraries || status.ProtectedLibraries || [];
    for (var i = 0; i < libs.length; i++) {
      var id = String(field(libs[i], 'id', 'Id') || '').replace(/-/g, '').toLowerCase();
      var name = String(field(libs[i], 'name', 'Name') || '').toLowerCase();
      if (id && hn.indexOf(id) >= 0) return true;
      if (name && (h.indexOf(name) >= 0 || h.indexOf(encodeURIComponent(name)) >= 0)) return true;
    }
    var patterns = (status.libraryNamePatterns || status.LibraryNamePatterns || [])
      .concat(status.liveTvPatterns || status.LiveTvPatterns || []);
    for (var j = 0; j < patterns.length; j++) {
      var p = String(patterns[j] || '').toLowerCase();
      if (p && h.indexOf(p) >= 0) return true;
    }
    var livePatterns = status.liveTvPatterns || status.LiveTvPatterns || [];
    return h.indexOf('livetv') >= 0 && livePatterns.length > 0 && /adult|xxx|18|hentai|nsfw/.test(h);
  }

  function evaluate() {
    var h = hash();
    if (h.indexOf('/home') >= 0 || h === '' || h === '#/' || h.indexOf('login') >= 0) {
      api('/PerDevicePinLock/Lock', { method: 'POST', body: {} }).catch(function () {});
      statusCache = null;
      return;
    }
    loadStatus().then(function (status) {
      if (!looksProtected(status) || prompting) return;
      promptPin();
    });
  }

  function maybePromptFromBody(body) {
    if (!body || typeof body !== 'object') return;
    if (body.error === 'pin_required' || body.Error === 'pin_required') promptPin();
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
    return originalFetch.apply(this, arguments).then(function (res) {
      if (res && res.status === 403) {
        res.clone().json().then(maybePromptFromBody).catch(function () {});
      }
      return res;
    });
  };

  var originalOpen = XMLHttpRequest.prototype.open;
  var originalSend = XMLHttpRequest.prototype.send;
  XMLHttpRequest.prototype.open = function (method, url) {
    this.__pdpinUrl = String(url || '');
    return originalOpen.apply(this, arguments);
  };
  XMLHttpRequest.prototype.send = function () {
    this.addEventListener('load', function () {
      if (this.status !== 403) return;
      try { maybePromptFromBody(JSON.parse(this.responseText || '{}')); } catch (e2) {}
    });
    return originalSend.apply(this, arguments);
  };
})();
