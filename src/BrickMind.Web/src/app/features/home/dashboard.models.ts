export interface TopPart {
  partNumber: string;
  name: string;
  colorName: string;
  colorRgb: string | null;
  imageUrl: string | null;
  quantity: number;
}

export interface PartStats {
  /** Pezzi ufficiali dei set registrati, moltiplicati per le copie possedute. */
  total: number;
  /** Pezzi (forma + colore) più presenti, ricambi esclusi. */
  top: TopPart[];
  estimatedWeightGrams: number;
  estimatedStackHeightMeters: number;
  /** Valore stimato dei pezzi comprati sfusi a prezzo di listino LEGO (Pick a Brick), in euro. */
  estimatedValueEur: number;
}

export interface Dashboard {
  displayName: string;
  memberSinceUtc: string;
  parts: PartStats;
}
