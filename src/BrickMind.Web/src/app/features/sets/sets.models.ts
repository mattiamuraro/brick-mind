/** Contratti dell'API /api/sets e /api/catalog/sets. */

export interface CatalogSetPart {
  partNumber: string;
  name: string;
  colorName: string;
  colorRgb: string | null;
  quantity: number;
  isSpare: boolean;
  imageUrl: string | null;
}

export interface CatalogSet {
  setNumber: string;
  name: string;
  year: number | null;
  numParts: number;
  imageUrl: string | null;
  /** `true` in commercio, `false` fuori produzione, `null` non nota. */
  isAvailable: boolean | null;
  lastSyncedUtc: string;
  images: string[];
  parts: CatalogSetPart[];
}

export interface UserSet {
  id: string;
  quantity: number;
  notes: string | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  set: CatalogSet;
}

export interface UserSetListItem {
  id: string;
  setNumber: string;
  name: string;
  year: number | null;
  numParts: number;
  imageUrl: string | null;
  isAvailable: boolean | null;
  quantity: number;
  createdAtUtc: string;
}

export interface PartsRange {
  min: number;
  max: number;
}

export interface UserSetList {
  items: UserSetListItem[];
  totalCount: number;
  page: number;
  pageSize: number;
  /** Minimo/massimo dei pezzi nell'intera collezione; `null` se la collezione è vuota. */
  partsRange: PartsRange | null;
}

export type Availability = 'all' | 'available' | 'unavailable';

export type SetSort = '-added' | 'added' | 'name' | '-name' | 'setNumber' | 'parts' | '-parts';

export interface SetFilters {
  setNumber: string;
  name: string;
  availability: Availability;
  sort: SetSort;
  minParts: number | null;
  maxParts: number | null;
  page: number;
}

export interface CreateUserSetRequest {
  setNumber: string;
  quantity: number;
  notes: string | null;
}

export interface UpdateUserSetRequest {
  quantity: number;
  notes: string | null;
  refreshCatalog: boolean;
}
