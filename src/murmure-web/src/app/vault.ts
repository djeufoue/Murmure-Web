import { getKeyFingerprint } from './crypto-core.mjs';

function openVaultDatabase(): Promise<IDBDatabase> {
  return new Promise((resolve, reject) => {
    const request = indexedDB.open('murmure-vault', 1);
    request.onupgradeneeded = () => request.result.createObjectStore('vault');
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(new Error('Stockage local indisponible.'));
  });
}
async function read(id: string): Promise<any> {
  const database = await openVaultDatabase();

  try {
    return await new Promise((resolve, reject) => {
      const transaction = database.transaction('vault');
      transaction.onabort = () => reject(transaction.error);
      const storageRequest = transaction.objectStore('vault').get(id);
      storageRequest.onsuccess = () => resolve(storageRequest.result);
      storageRequest.onerror = () => reject(storageRequest.error);
    });
  } finally {
    database.close();
  }
}
async function write(id: string, value: any) {
  const database = await openVaultDatabase();

  try {
    await new Promise<void>((resolve, reject) => {
      const transaction = database.transaction('vault', 'readwrite', { durability: 'strict' });
      transaction.objectStore('vault').put(value, id);
      transaction.oncomplete = () => resolve();
      transaction.onabort = () => reject(transaction.error);
    });
  } finally {
    database.close();
  }
}
export async function storePrivateKey(userId: string, privateKey: string) {
  const wrappingKey = await crypto.subtle.generateKey({ name: 'AES-GCM', length: 256 }, false, [
    'encrypt',
    'decrypt',
  ]);

  const iv = crypto.getRandomValues(new Uint8Array(12));

  const ciphertext = await crypto.subtle.encrypt(
    { name: 'AES-GCM', iv },
    wrappingKey,
    new TextEncoder().encode(privateKey),
  );
  await write('key:' + userId, { wrappingKey, iv, ciphertext });
  // Relire depuis une nouvelle connexion avant d’annoncer le coffre aux autres onglets.
  if ((await loadPrivateKey(userId)) !== privateKey) {
    throw new Error('La mémorisation du coffre a échoué.');
  }
  void navigator.storage?.persist?.().catch(() => false);
}
export async function loadPrivateKey(userId: string): Promise<string | null> {
  // Une lecture indisponible au démarrage ne signifie pas que la clé a disparu.
  for (const delay of [180, 550]) {
    try {
      const key = await readPrivateKey(userId);
      if (key) {
        return key;
      }
    } catch {
      // Réouvrir la base si le navigateur a interrompu la transaction.
    }
    await new Promise((resolve) => setTimeout(resolve, delay));
  }
  return readPrivateKey(userId);
}

async function readPrivateKey(userId: string): Promise<string | null> {
  const data = await read('key:' + userId);

  if (!data) {
    return null;
  }

  return new TextDecoder().decode(
    await crypto.subtle.decrypt(
      { name: 'AES-GCM', iv: data.iv },
      data.wrappingKey,
      data.ciphertext,
    ),
  );
}
export async function removePrivateKey(userId: string) {
  const database = await openVaultDatabase();

  try {
    await new Promise<void>((resolve, reject) => {
      const transaction = database.transaction('vault', 'readwrite', { durability: 'strict' });
      transaction.objectStore('vault').delete('key:' + userId);
      transaction.oncomplete = () => resolve();
      transaction.onabort = () => reject(transaction.error);
    });
  } finally {
    database.close();
  }
}
export async function verifyContactKey(owner: string, peerId: string, publicKey: string) {
  const keyFingerprint = await getKeyFingerprint(publicKey);

  const id = 'trust:' + owner + ':' + peerId;

  const old = await read(id);

  if (old && old !== keyFingerprint) {
    throw new Error('La clé de ce contact a changé. Envoi bloqué : vérifiez son identité.');
  }

  if (!old) {
    await write(id, keyFingerprint);
  }

  return keyFingerprint;
}

export async function changedFingerprint(owner: string, peerId: string, publicKey: string) {
  const fingerprint = await getKeyFingerprint(publicKey);
  const saved = await read('trust:' + owner + ':' + peerId);
  return saved === fingerprint ? '' : fingerprint;
}

export async function acceptContactKey(
  owner: string,
  peerId: string,
  publicKey: string,
  compared: string,
) {
  const fingerprint = await getKeyFingerprint(publicKey);
  if (!compared || fingerprint !== compared) {
    throw new Error('La clé a changé. Vérifiez la nouvelle empreinte.');
  }
  await write('trust:' + owner + ':' + peerId, fingerprint);
}
