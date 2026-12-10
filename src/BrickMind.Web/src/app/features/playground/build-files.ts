const BASE_URL = '/api/playground/projects';

/**
 * Immagine SVG del modello finito o, con `step`, di un passo delle istruzioni. La versione del progetto
 * completo fa parte dell'indirizzo: l'immagine resta in cache finché il progetto non viene rigenerato.
 */
export function buildImageUrl(projectId: string, version: number, step?: number): string {
  const url = `${BASE_URL}/${encodeURIComponent(projectId)}/build/image?v=${version}`;
  return step === undefined ? url : `${url}&step=${step}`;
}

/**
 * Anteprima SVG del risultato durante ideazione e bozza. Versione e vincolo sui pezzi fanno parte
 * dell'indirizzo: l'immagine è in cache finché non cambia uno dei due.
 */
export function previewImageUrl(projectId: string, version: number, useOwnedPartsOnly = false): string {
  const owned = useOwnedPartsOnly ? '&owned=1' : '';
  return `${BASE_URL}/${encodeURIComponent(projectId)}/preview/image?v=${version}${owned}`;
}

/** File LDraw del modello (LeoCAD, BrickLink Stud.io, LDView…). */
export function modelDownloadUrl(projectId: string): string {
  return `${BASE_URL}/${encodeURIComponent(projectId)}/build/model.ldr`;
}
