/** Lato massimo inviato al modello: oltre non migliora la lettura e rallenta l'inferenza. */
export const MAX_IMAGE_SIDE = 1280;
const JPEG_QUALITY = 0.85;

/**
 * Ridimensiona la foto (mantenendo le proporzioni) e la converte in JPEG prima dell'invio:
 * le foto dei telefoni pesano diversi MB. Se il browser non supporta le API necessarie
 * si invia il file originale.
 */
export async function prepareImage(image: Blob): Promise<Blob> {
  if (typeof createImageBitmap !== 'function') {
    return image;
  }

  try {
    const bitmap = await createImageBitmap(image, { imageOrientation: 'from-image' });
    const scale = Math.min(1, MAX_IMAGE_SIDE / Math.max(bitmap.width, bitmap.height));
    const canvas = document.createElement('canvas');
    canvas.width = Math.round(bitmap.width * scale);
    canvas.height = Math.round(bitmap.height * scale);
    canvas.getContext('2d')?.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
    bitmap.close();
    return (await canvasToJpeg(canvas)) ?? image;
  } catch {
    return image;
  }
}

/** Fotogramma corrente della fotocamera, già ridimensionato. */
export function captureFrame(video: HTMLVideoElement): Promise<Blob | null> {
  const scale = Math.min(1, MAX_IMAGE_SIDE / Math.max(video.videoWidth, video.videoHeight, 1));
  const canvas = document.createElement('canvas');
  canvas.width = Math.round(video.videoWidth * scale);
  canvas.height = Math.round(video.videoHeight * scale);
  canvas.getContext('2d')?.drawImage(video, 0, 0, canvas.width, canvas.height);
  return canvasToJpeg(canvas);
}

function canvasToJpeg(canvas: HTMLCanvasElement): Promise<Blob | null> {
  return new Promise((resolve) =>
    canvas.toBlob((blob) => resolve(blob), 'image/jpeg', JPEG_QUALITY),
  );
}
