// Genera le icone raster dell'app (favicon.ico, apple-touch-icon, icone del manifest) da public/favicon.svg.
// Usa il Chromium di Playwright già presente tra le dipendenze di sviluppo: `node scripts/generate-icons.mjs`.
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from '@playwright/test';

const publicDir = join(dirname(fileURLToPath(import.meta.url)), '..', 'public');
const svg = readFileSync(join(publicDir, 'favicon.svg'), 'utf8');
const dataUrl = `data:image/svg+xml;base64,${Buffer.from(svg).toString('base64')}`;

const browser = await chromium.launch();
const page = await browser.newPage();

/**
 * @param size lato in pixel
 * @param options.background sfondo pieno (le icone iOS/Android non gestiscono bene la trasparenza)
 * @param options.padding margine attorno al logo, in frazione del lato (zona sicura delle icone "maskable")
 */
async function render(size, { background = 'transparent', padding = 0 } = {}) {
  const inner = Math.round(size * (1 - 2 * padding));
  await page.setViewportSize({ width: size, height: size });
  await page.setContent(
    `<html><body style="margin:0;width:${size}px;height:${size}px;display:grid;place-items:center;background:${background}">
       <img src="${dataUrl}" width="${inner}" height="${inner}"></body></html>`,
  );
  await page.locator('img').evaluate((img) => img.decode());
  return page.screenshot({ omitBackground: background === 'transparent', type: 'png' });
}

/** ICO con immagini PNG incorporate (supportato da tutti i browser attuali). */
function ico(pngs) {
  const header = Buffer.alloc(6);
  header.writeUInt16LE(0, 0);
  header.writeUInt16LE(1, 2);
  header.writeUInt16LE(pngs.length, 4);
  let offset = 6 + 16 * pngs.length;
  const entries = pngs.map(({ size, data }) => {
    const entry = Buffer.alloc(16);
    entry.writeUInt8(size >= 256 ? 0 : size, 0);
    entry.writeUInt8(size >= 256 ? 0 : size, 1);
    entry.writeUInt16LE(1, 4);
    entry.writeUInt16LE(32, 6);
    entry.writeUInt32LE(data.length, 8);
    entry.writeUInt32LE(offset, 12);
    offset += data.length;
    return entry;
  });
  return Buffer.concat([header, ...entries, ...pngs.map((p) => p.data)]);
}

const icoSizes = [16, 32, 48];
const icoImages = [];
for (const size of icoSizes) icoImages.push({ size, data: await render(size) });
writeFileSync(join(publicDir, 'favicon.ico'), ico(icoImages));

// Sfondo pieno e margine: iOS e Android ritagliano l'icona con i propri angoli arrotondati.
const tile = '#c8102e';
writeFileSync(join(publicDir, 'apple-touch-icon.png'), await render(180, { background: tile, padding: 0.08 }));
writeFileSync(join(publicDir, 'icon-192.png'), await render(192));
writeFileSync(join(publicDir, 'icon-512.png'), await render(512));
writeFileSync(join(publicDir, 'icon-maskable-512.png'), await render(512, { background: tile, padding: 0.12 }));

await browser.close();
console.log('Icone generate in', publicDir);
