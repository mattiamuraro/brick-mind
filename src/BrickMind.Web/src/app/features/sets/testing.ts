import {
  CatalogSet,
  RecognitionCandidate,
  SetPriceComparison,
  UserSet,
  UserSetList,
  UserSetListItem,
} from './sets.models';

/** Dati di esempio condivisi dai test della feature. */
export function catalogSet(overrides: Partial<CatalogSet> = {}): CatalogSet {
  return {
    setNumber: '75192-1',
    name: 'Millennium Falcon',
    year: 2017,
    numParts: 7541,
    imageUrl: 'https://cdn.example.com/75192.jpg',
    isAvailable: true,
    lastSyncedUtc: '2026-12-01T10:00:00Z',
    images: ['https://cdn.example.com/75192.jpg', 'https://cdn.example.com/75192-b.jpg'],
    parts: [
      {
        partNumber: '3001',
        name: 'Brick 2 x 4',
        colorName: 'Red',
        colorRgb: 'C91A09',
        quantity: 10,
        isSpare: false,
        imageUrl: null,
      },
      {
        partNumber: '3023',
        name: 'Plate 1 x 2',
        colorName: 'Black',
        colorRgb: '05131D',
        quantity: 2,
        isSpare: true,
        imageUrl: null,
      },
    ],
    ...overrides,
  };
}

export function userSet(overrides: Partial<UserSet> = {}): UserSet {
  return {
    id: 'a1',
    quantity: 1,
    notes: 'Regalo',
    createdAtUtc: '2026-12-01T10:00:00Z',
    updatedAtUtc: '2026-12-01T10:00:00Z',
    set: catalogSet(),
    ...overrides,
  };
}

export function listItem(overrides: Partial<UserSetListItem> = {}): UserSetListItem {
  return {
    id: 'a1',
    setNumber: '75192-1',
    name: 'Millennium Falcon',
    year: 2017,
    numParts: 7541,
    imageUrl: null,
    isAvailable: true,
    quantity: 1,
    createdAtUtc: '2026-12-01T10:00:00Z',
    ...overrides,
  };
}

export function setList(items: UserSetListItem[], overrides: Partial<UserSetList> = {}): UserSetList {
  return {
    items,
    totalCount: items.length,
    page: 1,
    pageSize: 24,
    partsRange: items.length ? { min: 100, max: 8000 } : null,
    ...overrides,
  };
}

export function recognitionCandidate(overrides: Partial<RecognitionCandidate> = {}): RecognitionCandidate {
  return {
    setNumber: '75192-1',
    name: 'Millennium Falcon',
    year: 2017,
    numParts: 7541,
    imageUrl: null,
    isAvailable: true,
    confidence: 0.9,
    matchedBy: 'number',
    isInCollection: false,
    ...overrides,
  };
}

export function priceComparison(overrides: Partial<SetPriceComparison> = {}): SetPriceComparison {
  return {
    setNumber: '75192-1',
    retail: { amount: 800, currency: 'EUR', region: 'DE', source: 'LEGO.com (via Brickset)' },
    collector: {
      newAverage: 1000,
      newSales: 12,
      usedAverage: 600,
      usedSales: 30,
      currency: 'EUR',
      source: 'BrickLink (vendite ultimi 6 mesi)',
    },
    looseParts: {
      amount: 1200,
      currency: 'EUR',
      partCount: 7541,
      estimatedPartCount: 2000,
      source: 'Stima su listino LEGO Pick a Brick',
    },
    ...overrides,
  };
}
