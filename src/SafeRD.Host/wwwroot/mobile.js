
    const TOKEN_KEY = 'detector_iot_api_token';

    const sessionDuration = 8 * 60 * 60 * 1000;
    function getToken() {
      const expires = Number(sessionStorage.getItem(TOKEN_KEY + '.expires'));
      if (Date.now() < expires) return sessionStorage.getItem(TOKEN_KEY) || '';
      sessionStorage.removeItem(TOKEN_KEY);
      return '';
    }
    function storeToken(token) {
      sessionStorage.setItem(TOKEN_KEY, token);
      sessionStorage.setItem(TOKEN_KEY + '.expires', String(Date.now() + sessionDuration));
    }

    // Capture #token=XXXX from pairing link and clean URL
    (function captureHashToken() {
      localStorage.removeItem(TOKEN_KEY);
      const m = location.hash.match(/token=([^&]+)/);
      if (m && m[1]) {
        try { storeToken(decodeURIComponent(m[1])); } catch (error) { if (!(error instanceof URIError)) throw error; }
        history.replaceState(null, '', location.pathname + location.search);
      }
    })();

    function saveToken() {
      const val = document.getElementById('tokenInput').value.trim();
      if (!val) return showToast('Ingresá un token válido.');
      storeToken(val);
      document.getElementById('authCard').classList.add('hidden');
      document.getElementById('appContent').classList.remove('hidden');
      loadStatus();
      updatePushUi();
    }

    async function apiFetch(url, options = {}) {
      const headers = Object.assign({}, options.headers || {});
      const token = getToken();
      if (token) headers['X-Api-Token'] = token;
      const res = await fetch(url, Object.assign({}, options, { headers }));
      if (res.status === 401) {
        document.getElementById('authCard').classList.remove('hidden');
        document.getElementById('appContent').classList.add('hidden');
        throw new Error('Se requiere token de acceso remoto.');
      }
      if (!res.ok) {
        let errMsg = 'HTTP ' + res.status;
        try {
          const errJson = await res.json();
          if (errJson && errJson.error) errMsg = errJson.error;
        } catch {}
        throw new Error(errMsg);
      }
      return res.json();
    }

    function showToast(msg) {
      const el = document.getElementById('toast');
      el.textContent = msg;
      el.style.display = 'block';
      clearTimeout(window.__t);
      window.__t = setTimeout(() => el.style.display = 'none', 4000);
    }


    function fmtShort(iso) {
      if (!iso) return '—';
      const d = new Date(iso);
      return d.toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false });
    }

    async function loadStatus() {
      try {
        const s = await apiFetch('/api/status');
        document.getElementById('authCard').classList.add('hidden');
        document.getElementById('appContent').classList.remove('hidden');

        const hero = document.getElementById('heroCard');
        hero.className = 'hero ' + s.state;
        document.getElementById('heroState').textContent = s.healthLabel;
        document.getElementById('heroSub').textContent = s.lastCheckSummary || 'Monitoreo activo';
        document.getElementById('pillCanaries').textContent = `Canarios: ${s.activeCanaries} (K=${s.effectiveThresholdK})`;
        document.getElementById('pillPower').textContent = `PC: ${s.activePowerScheme || 'N/D'}`;
        const cloudEl = document.getElementById('pillCloud');
        if (s.cloudHeartbeatOk === true) cloudEl.textContent = '☁️ Cloud: Conectado';
        else if (s.cloudHeartbeatOk === false) cloudEl.textContent = '☁️ Cloud: Sin conexión';
        else cloudEl.textContent = '☁️ Cloud: Inactivo';
        document.getElementById('pillLastCheck').textContent = `Último: ${fmtShort(s.lastCheckUtc)}`;
        document.getElementById('kLabel').textContent = `Tope K = ${s.effectiveThresholdK}`;

        const ackCard = document.getElementById('ackCard');
        const btnAck = document.getElementById('btnAck');
        const ackTitle = document.getElementById('ackTitle');
        const ackBadge = document.getElementById('ackBadge');
        const ackDesc = document.getElementById('ackDesc');
        if (s.state === 'Outage' || s.state === 'Recovering') {
          ackCard.classList.remove('hidden');
          if (s.isOutageAcknowledged) {
            ackCard.style.borderColor = 'rgba(16,185,129,0.5)';
            ackCard.style.background = 'rgba(6,78,59,0.28)';
            ackTitle.textContent = '✔ Corte confirmado';
            ackBadge.textContent = 'Silenciado';
            ackBadge.className = 'badge up';
            ackDesc.style.color = '#d1fae5';
            ackDesc.textContent = `Alertas silenciadas por ${s.outageAcknowledgedBy || 'vos'} (${fmtShort(s.outageAcknowledgedUtc)}). Te avisaremos al volver la luz.`;
            btnAck.classList.add('hidden');
          } else {
            ackCard.style.borderColor = 'rgba(239,68,68,0.6)';
            ackCard.style.background = 'rgba(127,29,29,0.28)';
            ackTitle.textContent = '⚠️ Corte de luz activo';
            ackBadge.textContent = `Push #${s.pushAlertCount || 1} · Mail #${s.emailAlertCount || 1}`;
            ackBadge.className = 'badge down';
            ackDesc.style.color = '#fecaca';
            ackDesc.textContent = 'Recibirás Push cada 2 min y Email cada 7 min hasta que confirmes o vuelva la luz.';
            btnAck.classList.remove('hidden');
          }
        } else {
          ackCard.classList.add('hidden');
        }

        document.getElementById('btnCheck').disabled = s.isChecking;
        document.getElementById('btnScan').disabled = s.isScanning;

        const cList = document.getElementById('canariesList');
        function element(tag, css, text) {
          const node = document.createElement(tag);
          if (css) node.className = css;
          if (text != null) node.textContent = text;
          return node;
        }

        cList.replaceChildren();
        const canaries = s.priorityQueue || [];
        if (!canaries.length) cList.append(element('div', 'mono', 'Sin canarios activos. Tocá "Escanear LAN".'));
        canaries.slice(0, 6).forEach((d, i) => {
          const row = element('div', 'list-item');
          const info = element('div');
          info.append(element('div', '', '#' + (i + 1) + ' ' + d.ipAddress + (d.hostname ? ' · ' + d.hostname : '')),
            element('div', 'mono', 'Score ' + Math.round(d.reliabilityScore) + '% · Uptime ' + d.uptimePercent + '%'));
          row.append(info, element('span', d.lastProbeUp ? 'badge up' : 'badge down', d.lastProbeUp ? 'UP' : 'DOWN'));
          cList.append(row);
        });

        const eventsList = document.getElementById('eventsList');
        eventsList.replaceChildren();
        const events = s.recentEvents || [];
        if (!events.length) eventsList.append(element('div', 'mono', 'Sin eventos aún.'));
        events.slice(0, 8).forEach(event => {
          const row = element('div', 'list-item event-row');
          row.append(element('strong', '', event.eventType), element('span', 'mono', fmtShort(event.timestampUtc)),
            element('div', '', event.message));
          eventsList.append(row);
        });
      } catch (e) {
        if (!e.message.includes('token')) showToast(e.message);
      }
    }

    async function triggerCheck() {
      showToast('Verificando energía en tu casa...');
      try {
        const r = await apiFetch('/api/check', { method: 'POST' });
        showToast(`Resultado: ${r.currentState} (${r.probesExecuted} canario/s consultado/s).`);
        loadStatus();
      } catch (e) { showToast('Error: ' + e.message); }
    }

    async function triggerScan() {
      showToast('Escaneando red LAN...');
      try {
        const r = await apiFetch('/api/scan', { method: 'POST' });
        showToast(`Escaneo listo: ${r.totalDiscovered} equipos (${r.activeCanaries} activos).`);
        loadStatus();
      } catch (e) { showToast('Error: ' + e.message); }
    }

    async function ackOutage(source = 'App Móvil') {
      try {
        await apiFetch('/api/outage/ack', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ source })
        });
        showToast('Alertas silenciadas. Te avisaremos cuando vuelva la luz.');
        loadStatus();
      } catch (e) {
        showToast('Error confirmando corte: ' + e.message);
      }
    }

    async function sendTest() {
      showToast('Enviando notificación Push de alta prioridad...');
      try {
        const r = await apiFetch('/api/notifications/test-push', { method: 'POST' });
        showToast(`¡Push enviado a ${r.devices} dispositivo(s)! Si no suena en 5s, tocá "🔄 Re-vincular".`);
      } catch (e) { showToast('Error: ' + e.message); }
    }

    function urlBase64ToUint8Array(base64String) {
      const padding = '='.repeat((4 - base64String.length % 4) % 4);
      const base64 = (base64String + padding).replace(/-/g, '+').replace(/_/g, '/');
      const raw = atob(base64);
      const arr = new Uint8Array(raw.length);
      for (let i = 0; i < raw.length; ++i) arr[i] = raw.charCodeAt(i);
      return arr;
    }

    async function updatePushUi() {
      const badge = document.getElementById('pushBadge');
      const btn = document.getElementById('btnPushToggle');
      const info = document.getElementById('pushInfo');

      if (!('serviceWorker' in navigator) || !('PushManager' in window)) {
        badge.textContent = 'No soportado';
        badge.className = 'badge down';
        btn.disabled = true;
        info.textContent = 'Web Push requiere abrir la app por HTTPS (Cloudflare Tunnel) en Chrome Android.';
        return;
      }

      try {
        const reg = await navigator.serviceWorker.register('/sw.js', { updateViaCache: 'none' });
        reg.update().catch(() => {});

        if ('Notification' in window && Notification.permission === 'denied') {
          badge.textContent = 'Bloqueadas';
          badge.className = 'badge down';
          btn.textContent = 'Activar Push';
          btn.className = '';
          btn.disabled = true;
          info.textContent = 'Notificaciones bloqueadas en Android/Chrome. Entrá a Ajustes del sitio → Notificaciones → Permitir para iot.javierborras.ar.';
          return;
        }

        const sub = await reg.pushManager.getSubscription();
        if (sub && ('Notification' in window ? Notification.permission === 'granted' : true)) {
          badge.textContent = 'Activas';
          badge.className = 'badge up';
          btn.textContent = 'Desactivar Push';
          btn.className = '';
          btn.disabled = false;
          btn.onclick = disablePush;
          const tail = sub.endpoint ? sub.endpoint.slice(-8) : 'N/D';
          info.textContent = `Permiso: ${'Notification' in window ? Notification.permission : 'ok'} · Token activo: …${tail}`;
          if (!window.__pushSyncedThisLoad) {
            window.__pushSyncedThisLoad = true;
            const json = sub.toJSON();
            if (json && json.endpoint && json.keys) {
              apiFetch('/api/push/subscribe', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                  endpoint: json.endpoint,
                  p256dh: json.keys.p256dh,
                  auth: json.keys.auth,
                  deviceLabel: navigator.userAgent.includes('Android') ? 'Android PWA' : 'Navegador'
                })
              }).catch(() => {});
            }
          }
        } else {
          badge.textContent = 'Desactivadas';
          badge.className = 'badge warn';
          btn.textContent = 'Activar Push';
          btn.className = 'primary';
          btn.disabled = false;
          btn.onclick = enablePush;
        }
      } catch (e) {
        badge.textContent = 'Requiere HTTPS';
        badge.className = 'badge warn';
      }
    }

    async function rebindPush() {
      try {
        const perm = await Notification.requestPermission();
        if (perm !== 'granted') {
          showToast('Permiso de notificaciones denegado.');
          updatePushUi();
          return;
        }
        showToast('Generando nuevo token Push...');
        const reg = await navigator.serviceWorker.ready;
        const oldSub = await reg.pushManager.getSubscription();
        if (oldSub) {
          await apiFetch('/api/push/unsubscribe', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ endpoint: oldSub.endpoint })
          }).catch(() => {});
          await oldSub.unsubscribe().catch(() => {});
        }
        const { publicKey } = await apiFetch('/api/push/public-key');
        const newSub = await reg.pushManager.subscribe({
          userVisibleOnly: true,
          applicationServerKey: urlBase64ToUint8Array(publicKey)
        });
        const json = newSub.toJSON();
        await apiFetch('/api/push/subscribe', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({
            endpoint: json.endpoint,
            p256dh: json.keys.p256dh,
            auth: json.keys.auth,
            deviceLabel: navigator.userAgent.includes('Android') ? 'Android PWA' : 'Navegador'
          })
        });
        window.__pushSyncedThisLoad = true;
        await updatePushUi();
        await sendTest();
      } catch (e) {
        showToast('Error re-vinculando Push: ' + e.message);
      }
    }

    async function enablePush() {
      try {
        const perm = await Notification.requestPermission();
        if (perm !== 'granted') {
          showToast('Permiso de notificaciones denegado.');
          return;
        }
        const reg = await navigator.serviceWorker.ready;
        const { publicKey } = await apiFetch('/api/push/public-key');
        const sub = await reg.pushManager.subscribe({
          userVisibleOnly: true,
          applicationServerKey: urlBase64ToUint8Array(publicKey)
        });
        const json = sub.toJSON();
        await apiFetch('/api/push/subscribe', {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({
            endpoint: json.endpoint,
            p256dh: json.keys.p256dh,
            auth: json.keys.auth,
            deviceLabel: navigator.userAgent.includes('Android') ? 'Android PWA' : 'Navegador'
          })
        });
        showToast('¡Notificaciones Push activadas en este celular!');
        updatePushUi();
      } catch (e) {
        showToast('Error activando Push: ' + e.message);
      }
    }

    async function disablePush() {
      try {
        const reg = await navigator.serviceWorker.ready;
        const sub = await reg.pushManager.getSubscription();
        if (sub) {
          await apiFetch('/api/push/unsubscribe', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ endpoint: sub.endpoint })
          });
          await sub.unsubscribe();
        }
        showToast('Notificaciones Push desactivadas.');
        updatePushUi();
      } catch (e) {
        showToast('Error: ' + e.message);
      }
    }

    async function testLocalNotification() {
      try {
        if (!('Notification' in window) || !('serviceWorker' in navigator)) {
          showToast('Este navegador no soporta notificaciones.');
          return;
        }
        const perm = Notification.permission === 'granted'
          ? 'granted'
          : await Notification.requestPermission();
        if (perm !== 'granted') {
          showToast('Permiso de notificaciones denegado en Android/Chrome.');
          updatePushUi();
          return;
        }
        const reg = await navigator.serviceWorker.ready;
        await reg.showNotification('Prueba local Detector IoT', {
          body: 'Si ves esto, Android y Chrome permiten notificaciones.',
          icon: '/icon-192.png',
          tag: 'detector-iot-local-test',
          renotify: true
        });
        showToast('Notificación local disparada. Si no la ves, revisá permisos de Android.');
      } catch (e) {
        showToast('Error en test local: ' + e.message);
      }
    }

    const actions = {loadStatus, saveToken, ackOutage, triggerCheck, triggerScan, enablePush, sendTest, rebindPush, testLocalNotification};
    document.querySelectorAll('[data-action]').forEach(button => {
      button.onclick = () => actions[button.dataset.action]();
    });

    (async function init() {
      await loadStatus();
      await updatePushUi();
      if (new URLSearchParams(location.search).get('ack') === '1') {
        await ackOutage('Link directo / Push');
        history.replaceState(null, '', location.pathname);
      }
    })();
    setInterval(loadStatus, 10000);
