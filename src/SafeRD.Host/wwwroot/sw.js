// Detector IoT SW v4
self.addEventListener('install', () => {
  self.skipWaiting();
});

self.addEventListener('activate', (event) => {
  event.waitUntil(self.clients.claim());
});

self.addEventListener('push', (event) => {
  let data = {
    title: 'Detector IoT',
    body: 'Actualización de estado de energía.',
    kind: 'Info',
    tag: 'detector-iot-status',
    url: '/mobile.html',
    fallbackUrl: '/mobile.html?ack=1',
    canAck: false,
    ackToken: null,
    ackUrls: []
  };

  if (event.data) {
    try {
      data = Object.assign(data, event.data.json());
    } catch {
      data.body = event.data.text();
    }
  }

  const isOutage = data.kind === 'OutageDetected' || data.kind === 'OutageReminder';
  const options = {
    body: data.body,
    icon: '/icon-192.png',
    badge: '/icon-192.png',
    tag: data.tag || (isOutage ? 'detector-iot-outage' : 'detector-iot-status'),
    renotify: true,
    requireInteraction: isOutage,
    vibrate: isOutage ? [400, 150, 400, 150, 500] : [150, 80, 150],
    data: {
      url: data.url || '/mobile.html',
      fallbackUrl: data.fallbackUrl || '/mobile.html?ack=1',
      ackToken: data.ackToken || null,
      ackUrls: Array.isArray(data.ackUrls) ? data.ackUrls : []
    }
  };

  if (data.canAck) {
    options.actions = [
      { action: 'ack', title: '✔ Entendido (Silenciar)' },
      { action: 'open', title: 'Abrir App' }
    ];
  }

  event.waitUntil(
    self.registration.showNotification(data.title, options).catch(() =>
      self.registration.showNotification(data.title, {
        body: data.body,
        icon: '/icon-192.png',
        tag: data.tag || 'detector-iot-fallback'
      })
    )
  );
});

self.addEventListener('notificationclick', (event) => {
  event.notification.close();
  const payload = event.notification.data || {};
  const targetUrl = payload.url || '/mobile.html';
  const fallbackUrl = payload.fallbackUrl || '/mobile.html?ack=1';

  if (event.action === 'ack') {
    const urls = Array.isArray(payload.ackUrls) && payload.ackUrls.length > 0
      ? payload.ackUrls
      : ['/api/outage/ack'];
    const headers = { 'Content-Type': 'application/json' };
    if (payload.ackToken) headers['X-Api-Token'] = payload.ackToken;

    event.waitUntil((async () => {
      try {
        const results = await Promise.allSettled(
          urls.map((u) =>
            fetch(u, {
              method: 'POST',
              headers,
              body: JSON.stringify({ source: 'Notificación Push' })
            }).then((r) => r.ok)
          )
        );
        const anyOk = results.some((r) => r.status === 'fulfilled' && r.value === true);
        if (anyOk) {
          await self.registration.showNotification('🔕 Alertas silenciadas', {
            body: 'Corte confirmado. Te volveremos a avisar cuando regrese la luz.',
            icon: '/icon-192.png',
            badge: '/icon-192.png',
            tag: 'detector-iot-outage',
            silent: true
          });
          return;
        }
      } catch {
        // Fallback to opening the app with ?ack=1
      }
      await openTargetUrl(fallbackUrl);
    })());
    return;
  }

  event.waitUntil(openTargetUrl(targetUrl));
});

async function openTargetUrl(targetUrl) {
  const clientList = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
  for (const client of clientList) {
    if ('focus' in client) {
      try {
        await client.navigate(targetUrl);
      } catch {
        // Cross-origin navigation might be blocked
      }
      return client.focus();
    }
  }
  return self.clients.openWindow(targetUrl);
}
