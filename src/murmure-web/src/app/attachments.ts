import { validDocumentName } from './crypto-core.mjs';

export interface PreparedFile {
  kind: 'photo' | 'document';
  blob: Blob;
  name: string;
}
export async function prepareDocument(file: File): Promise<PreparedFile> {
  if (!validDocumentName(file.name) || !file.size || file.size > 5 * 1024 * 1024) {
    throw new Error('PDF, TXT, DOCX, XLSX ou PPTX de 5 Mo maximum. Nom limité à 140 caractères.');
  }
  return { kind: 'document', blob: file, name: file.name };
}

export async function preparePhoto(file: Blob): Promise<PreparedFile> {
  if (
    !file.size ||
    file.size > 32 * 1024 * 1024 ||
    !['image/jpeg', 'image/png', 'image/webp', 'image/avif', 'image/heic', 'image/heif'].includes(
      file.type,
    )
  ) {
    throw new Error('Choisissez une photo prise en charge de 32 Mo maximum.');
  }
  const image = await createImageBitmap(file).catch(() => {
    throw new Error('Photo illisible. Essayez le format JPEG.');
  });
  try {
    const scale = Math.min(1, 2048 / Math.max(image.width, image.height));
    const canvas = document.createElement('canvas');
    canvas.width = Math.max(1, Math.round(image.width * scale));
    canvas.height = Math.max(1, Math.round(image.height * scale));
    const context = canvas.getContext('2d')!;
    context.fillStyle = 'white';
    context.fillRect(0, 0, canvas.width, canvas.height);
    context.drawImage(image, 0, 0, canvas.width, canvas.height);
    for (const quality of [0.87, 0.75, 0.6, 0.45, 0.3]) {
      const blob = await new Promise<Blob | null>((resolve) =>
        canvas.toBlob(resolve, 'image/jpeg', quality),
      );
      if (blob && blob.size <= 2 * 1024 * 1024) {
        return { kind: 'photo', name: 'photo.jpg', blob };
      }
    }
    throw new Error('Impossible de réduire cette photo à 2 Mo.');
  } finally {
    image.close();
  }
}
