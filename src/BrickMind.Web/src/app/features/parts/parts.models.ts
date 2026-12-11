/** Contratti dell'API /api/parts. */

/** `inProduction`: in set recenti; `retired`: solo in set vecchi; `unknown`: mai in un set. */
export type PartStatus = 'inProduction' | 'retired' | 'unknown';

/** Probabilità di trovarlo sugli store ufficiali LEGO (Pick a Brick). */
export type OfficialStoreAvailability = 'likely' | 'unlikely' | 'unknown';

export interface PartListItem {
  partNumber: string;
  name: string;
  categoryName: string | null;
  imageUrl: string | null;
  yearFrom: number | null;
  yearTo: number | null;
  status: PartStatus;
  setCount: number;
  colorCount: number;
  /** Pezzi posseduti (nei set e sfusi, tutti i colori). */
  ownedQuantity: number;
}

export interface PartsCatalogInfo {
  source: string;
  /** Ultimo aggiornamento del catalogo; `null` se non ancora importato. */
  lastImportedUtc: string | null;
  partCount: number;
  lastImportFailed: boolean;
}

export interface PartList {
  items: PartListItem[];
  totalCount: number;
  page: number;
  pageSize: number;
  catalog: PartsCatalogInfo;
}

export interface PartCategory {
  id: number;
  name: string;
  partCount: number;
}

export interface Owned {
  inSets: number;
  loose: number;
  total: number;
}

export interface PartColor {
  /** `null` per un colore presente solo nei set dell'utente (non ancora nel catalogo). */
  colorId: number | null;
  name: string;
  rgb: string | null;
  isTransparent: boolean;
  yearFrom: number | null;
  yearTo: number | null;
  setCount: number;
  status: PartStatus;
  imageUrl: string | null;
  elementIds: string[];
  officialStore: OfficialStoreAvailability;
  officialStoreUrl: string | null;
  marketUrl: string | null;
  hasMarketData: boolean;
  owned: Owned;
}

/** Peso e ingombro: dal catalogo BrickLink o stimati dal nome (`isEstimate`). */
export interface PartPhysical {
  weightGrams: number | null;
  widthStuds: number | null;
  lengthStuds: number | null;
  heightBricks: number | null;
  widthMm: number | null;
  lengthMm: number | null;
  heightMm: number | null;
  source: string;
  isEstimate: boolean;
}

export interface PartDetails {
  partNumber: string;
  name: string;
  categoryId: number | null;
  categoryName: string | null;
  material: string | null;
  imageUrl: string | null;
  yearFrom: number | null;
  yearTo: number | null;
  setCount: number;
  status: PartStatus;
  physical: PartPhysical | null;
  owned: Owned;
  colors: PartColor[];
  links: { rebrickable: string; brickLink: string };
  marketConfigured: boolean;
  /** Anno da cui un pezzo è considerato in produzione. */
  inProductionSinceYear: number;
}

export interface PartStock {
  lots: number;
  quantity: number;
  averagePrice: number | null;
  minPrice: number | null;
}

export interface PartMarket {
  partNumber: string;
  colorId: number;
  configured: boolean;
  availability: {
    new: PartStock | null;
    used: PartStock | null;
    currency: string;
    source: string;
  } | null;
  url: string | null;
}

/** Come è stato trovato il pezzo: codice letto sul pezzo, nome del catalogo o singole parole del nome. */
export type PartMatchSource = 'number' | 'name' | 'words';

export interface PartRecognitionCandidate {
  partNumber: string;
  name: string;
  categoryName: string | null;
  /** Immagine nel colore riconosciuto, se disponibile. */
  imageUrl: string | null;
  yearFrom: number | null;
  yearTo: number | null;
  status: PartStatus;
  /** Colore riconosciuto, solo se il pezzo esiste in quel colore. */
  colorId: number | null;
  colorName: string | null;
  ownedQuantity: number;
  /** Tra 0 e 1. */
  confidence: number;
  matchedBy: PartMatchSource;
}

export interface PartRecognitionResult {
  candidates: PartRecognitionCandidate[];
  /** Nome più probabile, per continuare con la ricerca testuale. */
  searchText: string | null;
  colorName: string | null;
  description: string | null;
}

export interface SetLooseResponse {
  partNumber: string;
  colorId: number;
  owned: Owned;
}

export type PartStatusFilter = 'all' | PartStatus;

export type PartSort = 'popular' | 'name' | '-name' | 'partNumber' | 'newest' | 'oldest';

export interface PartFilters {
  search: string;
  categoryId: number | null;
  status: PartStatusFilter;
  owned: boolean;
  sort: PartSort;
  page: number;
}
