import {
  PartColor,
  PartDetails,
  PartList,
  PartListItem,
  PartRecognitionCandidate,
} from './parts.models';

/** Dati di esempio condivisi dai test della feature. */
export function partItem(overrides: Partial<PartListItem> = {}): PartListItem {
  return {
    partNumber: '3001',
    name: 'Brick 2 x 4',
    categoryName: 'Bricks',
    imageUrl: null,
    yearFrom: 1958,
    yearTo: 2026,
    status: 'inProduction',
    setCount: 4304,
    colorCount: 89,
    ownedQuantity: 0,
    ...overrides,
  };
}

export function partList(items: PartListItem[], overrides: Partial<PartList> = {}): PartList {
  return {
    items,
    totalCount: items.length,
    page: 1,
    pageSize: 48,
    catalog: {
      source: 'Rebrickable',
      lastImportedUtc: '2026-12-10T07:30:00Z',
      partCount: 65060,
      lastImportFailed: false,
    },
    ...overrides,
  };
}

export function partColor(overrides: Partial<PartColor> = {}): PartColor {
  return {
    colorId: 4,
    name: 'Red',
    rgb: 'C91A09',
    isTransparent: false,
    yearFrom: 1958,
    yearTo: 2026,
    setCount: 1017,
    status: 'inProduction',
    imageUrl: null,
    elementIds: ['300121'],
    officialStore: 'likely',
    officialStoreUrl: 'https://www.lego.com/it-it/pick-and-build/pick-a-brick?query=300121',
    marketUrl: 'https://www.bricklink.com/v2/catalog/catalogitem.page?P=3001#T=S&C=5',
    hasMarketData: true,
    owned: { inSets: 6, loose: 2, total: 8 },
    ...overrides,
  };
}

export function partDetails(overrides: Partial<PartDetails> = {}): PartDetails {
  return {
    partNumber: '3001',
    name: 'Brick 2 x 4',
    categoryId: 11,
    categoryName: 'Bricks',
    material: 'Plastic',
    imageUrl: null,
    yearFrom: 1958,
    yearTo: 2026,
    setCount: 4304,
    status: 'inProduction',
    physical: {
      weightGrams: 2.32,
      widthStuds: 2,
      lengthStuds: 4,
      heightBricks: 1,
      widthMm: 16,
      lengthMm: 32,
      heightMm: 9.6,
      source: 'Catalogo BrickLink',
      isEstimate: false,
    },
    owned: { inSets: 6, loose: 2, total: 8 },
    colors: [
      partColor(),
      partColor({
        colorId: 7,
        name: 'Light Gray',
        rgb: '9BA19D',
        yearFrom: 1958,
        yearTo: 2003,
        status: 'retired',
        elementIds: [],
        officialStore: 'unlikely',
        officialStoreUrl: null,
        hasMarketData: false,
        owned: { inSets: 0, loose: 0, total: 0 },
      }),
    ],
    links: {
      rebrickable: 'https://rebrickable.com/parts/3001/',
      brickLink: 'https://www.bricklink.com/v2/catalog/catalogitem.page?P=3001',
    },
    marketConfigured: true,
    inProductionSinceYear: 2025,
    ...overrides,
  };
}

export function recognizedPart(
  overrides: Partial<PartRecognitionCandidate> = {},
): PartRecognitionCandidate {
  return {
    partNumber: '3001',
    name: 'Brick 2 x 4',
    categoryName: 'Bricks',
    imageUrl: null,
    yearFrom: 1958,
    yearTo: 2026,
    status: 'inProduction',
    colorId: 4,
    colorName: 'Red',
    ownedQuantity: 0,
    confidence: 0.9,
    matchedBy: 'name',
    ...overrides,
  };
}
