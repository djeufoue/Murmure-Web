import * as pgp from 'openpgp';

// Standard OpenPGP packets and signatures; no custom cryptographic primitives.
export async function generateIdentityKeys(userId) {
  return pgp.generateKey({
    type: 'ecc',
    curve: 'nistP256',
    userIDs: [{ name: userId }],
    format: 'armored',
  });
}
export async function getKeyFingerprint(publicKey) {
  return (await pgp.readKey({ armoredKey: publicKey })).getFingerprint();
}
export function generateRecoverySecret() {
  return Array.from(crypto.getRandomValues(new Uint8Array(32)), (x) =>
    x.toString(16).padStart(2, '0'),
  )
    .join('')
    .match(/.{1,8}/g)
    .join('-');
}
function normalizeSecret(secret) {
  const clean = secret.replace(/[-\s]/g, '').toLowerCase();

  if (!/^[0-9a-f]{64}$/.test(clean)) {
    throw new Error('Le secret doit contenir 64 caractères hexadécimaux.');
  }

  return clean;
}
export async function encryptPrivateKeyBackup(privateKey, secret) {
  const key = await pgp.readPrivateKey({ armoredKey: privateKey });

  return (await pgp.encryptKey({ privateKey: key, passphrase: normalizeSecret(secret) })).armor();
}
export async function restorePrivateKey(encryptedKey, secret, expectedPublicKey) {
  const key = await pgp.decryptKey({
    privateKey: await pgp.readPrivateKey({ armoredKey: encryptedKey }),
    passphrase: normalizeSecret(secret),
  });

  if (key.getFingerprint() !== (await getKeyFingerprint(expectedPublicKey))) {
    throw new Error('Le coffre ne correspond pas à ce compte.');
  }

  return key.armor();
}
export async function encryptAndSignPayload(payload, privateKey, recipients) {
  const keys = await Promise.all(recipients.map((armoredKey) => pgp.readKey({ armoredKey })));

  return pgp.encrypt({
    message: await pgp.createMessage({ text: JSON.stringify(payload) }),
    encryptionKeys: keys,
    signingKeys: await pgp.readPrivateKey({ armoredKey: privateKey }),
    format: 'armored',
  });
}
export async function decryptAndVerifyPayload(ciphertext, privateKey, senderPublicKey) {
  const result = await pgp.decrypt({
    message: await pgp.readMessage({ armoredMessage: ciphertext }),
    decryptionKeys: await pgp.readPrivateKey({ armoredKey: privateKey }),
    verificationKeys: await pgp.readKey({ armoredKey: senderPublicKey }),
    expectSigned: true,
    format: 'utf8',
  });

  if (result.signatures.length !== 1) {
    throw new Error('Signature absente ou ambiguë.');
  }
  await result.signatures[0].verified;

  return JSON.parse(result.data);
}
export function validDocumentName(name) {
  return (
    typeof name === 'string' &&
    name.length <= 140 &&
    !/[\x00-\x1f\x7f/\\:\u202a-\u202e\u2066-\u2069]/u.test(name) &&
    /\.(pdf|txt|docx|xlsx|pptx)$/i.test(name)
  );
}

export function validateMessage(payload, record, userId) {
  if (
    payload.v !== 1 ||
    payload.id !== record.id ||
    payload.conversationId !== record.conversationId ||
    payload.senderId !== record.senderId ||
    payload.revision !== record.revision ||
    !Array.isArray(payload.participants) ||
    payload.participants.length !== 2 ||
    !payload.participants.includes(userId) ||
    !payload.participants.includes(record.senderId) ||
    typeof payload.text !== 'string' ||
    payload.text.length > 4000 ||
    !Array.isArray(payload.quotes) ||
    payload.quotes.length > 5 ||
    payload.quotes.some(
      (quote) =>
        typeof quote.id !== 'string' ||
        typeof quote.text !== 'string' ||
        quote.text.length > 500 ||
        typeof quote.senderId !== 'string',
    )
  ) {
    throw new Error('Le contenu signé ne correspond pas au message attendu.');
  }

  if (
    payload.audio &&
    (!/^audio\/(webm|mp4|ogg)(;.*)?$/.test(payload.audio.mime) ||
      !Number.isFinite(payload.audio.duration) ||
      payload.audio.duration <= 0 ||
      payload.audio.duration > 300 ||
      !/^[a-f0-9]{64}$/.test(payload.audio.hash))
  ) {
    throw new Error('Métadonnées audio invalides.');
  }
  const file = payload.attachment;
  if (
    file !== undefined &&
    (!file ||
      payload.audio ||
      !record.attachmentBytes ||
      !Number.isInteger(file.size) ||
      file.size < 1 ||
      typeof file.hash !== 'string' ||
      !/^[a-f0-9]{64}$/.test(file.hash) ||
      !(
        (file.kind === 'photo' && file.name === 'photo.jpg' && file.size <= 2 * 1024 * 1024) ||
        (file.kind === 'document' && validDocumentName(file.name) && file.size <= 5 * 1024 * 1024)
      ))
  ) {
    throw new Error('Pièce jointe invalide.');
  }
  if (record.attachmentBytes && !file) {
    throw new Error('Description de fichier absente.');
  }
  return payload;
}

export async function fileHash(ciphertext) {
  const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(ciphertext));
  return Array.from(new Uint8Array(digest), (value) => value.toString(16).padStart(2, '0')).join(
    '',
  );
}
export async function encodeFile(blob) {
  const bytes = new Uint8Array(await blob.arrayBuffer());
  let binary = '';
  for (let offset = 0; offset < bytes.length; offset += 8192) {
    binary += String.fromCharCode(...bytes.subarray(offset, offset + 8192));
  }
  return btoa(binary);
}
