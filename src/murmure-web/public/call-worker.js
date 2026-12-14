// No cache and no private data in notifications. Check status only on Murmure.
self.addEventListener('push', (event) => {
  event.waitUntil(
    (async () => {
      let body = 'Nouvelle activité';
      let ringing = false;
      try {
        const response = await fetch('/api/call-push/pending', {
          credentials: 'same-origin',
          cache: 'no-store',
          signal: AbortSignal.timeout(3000),
        });
        if (response.ok) {
          ringing = (await response.json()).ringing === true;
          body = ringing ? 'Appel entrant' : 'Appel manqué ou déjà traité';
        }
      } catch {
        /* Offline or session expired. */
      }
      await self.registration.showNotification('Murmure', {
        body,
        icon: '/murmure-192.png',
        tag: 'activity',
        renotify: ringing,
        requireInteraction: ringing,
      });
    })(),
  );
});
self.addEventListener('notificationclick', (event) => {
  event.notification.close();
  event.waitUntil(
    (async () => {
      const windows = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
      if (windows.length) {
        const current = windows.find((client) => client.focused) || windows[0];
        try {
          const client = await current.focus();
          client.postMessage({ checkActivity: true });
          return;
        } catch {
          // The selected tab may have closed while we were focusing it.
        }
      }
      await self.clients.openWindow('/#activity');
    })(),
  );
});
