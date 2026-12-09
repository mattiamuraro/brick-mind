const BASE_URL = '/api/playground/projects';

/** Immagine SVG del modello finito o, con `step`, di un passo delle istruzioni. */
export function buildImageUrl(projectId: string, step?: number): string {
  const url = `${BASE_URL}/${encodeURIComponent(projectId)}/build/image`;
  return step === undefined ? url : `${url}?step=${step}`;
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
