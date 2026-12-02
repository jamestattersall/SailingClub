// Makes a web-sized copy of a picture in the browser before it is uploaded, so phone photos (often 4-8 MB) are stored
// at a few hundred KB. Pictures live in the database, so this keeps it small. Re-drawing the picture also drops its
// hidden camera data (EXIF), such as the GPS position where it was taken.
const MAX_EDGE = 2000;      // longest side in pixels: still sharp across a large screen
const JPEG_QUALITY = 0.85;

/** Returns a smaller File to upload, or the original when it cannot be read or is already as small. */
export async function shrinkPicture(file) {
  let bitmap;
  try { bitmap = await createImageBitmap(file, { imageOrientation: 'from-image' }); }
  catch { return file; }   // not a picture the browser can read: send it as it is and let the server explain
  try {
    const scale = Math.min(1, MAX_EDGE / Math.max(bitmap.width, bitmap.height));
    const width = Math.max(1, Math.round(bitmap.width * scale));
    const height = Math.max(1, Math.round(bitmap.height * scale));
    const canvas = document.createElement('canvas');
    canvas.width = width; canvas.height = height;
    const ctx = canvas.getContext('2d', { willReadFrequently: true });
    ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(bitmap, 0, 0, width, height);

    // JPEG is smallest for photos, but it has no see-through areas, so a transparent PNG or WebP stays a PNG.
    const type = file.type !== 'image/jpeg' && hasTransparency(ctx, width, height) ? 'image/png' : 'image/jpeg';
    const blob = await new Promise(resolve => canvas.toBlob(resolve, type, JPEG_QUALITY));
    if (!blob || (scale === 1 && blob.size >= file.size)) return file;

    const base = file.name.replace(/\.[^.]*$/, '') || 'picture';
    return new File([blob], `${base}${type === 'image/png' ? '.png' : '.jpg'}`, { type });
  } finally {
    bitmap.close();
  }
}

function hasTransparency(ctx, width, height) {
  const pixels = ctx.getImageData(0, 0, width, height).data;
  for (let i = 3; i < pixels.length; i += 4) if (pixels[i] < 255) return true;
  return false;
}
