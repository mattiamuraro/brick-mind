"""Rigenera brickengine/data/catalog.json dalle esportazioni pubbliche di Rebrickable.

Il motore usa solo una libreria ristretta di pezzi a geometria nota (mattoncini, piastre,
tegole 45°, angoli e colmi): per ciascuno lo snapshot registra i colori in cui il pezzo esiste davvero
come elemento LEGO, così il motore non propone mai combinazioni pezzo/colore inesistenti.

Uso:  python scripts/update_catalog.py
Fonte dati: https://rebrickable.com/downloads/ (attribuzione richiesta da Rebrickable).
"""

from __future__ import annotations

import csv
import datetime as dt
import gzip
import io
import json
import sys
import urllib.request
from pathlib import Path

DOWNLOADS = "https://cdn.rebrickable.com/media/downloads/{name}.csv.gz"
TARGET = Path(__file__).resolve().parent.parent / "brickengine" / "data" / "catalog.json"

# (codice, tipo, lato Z, lato X, altezza in piastre), con le misure nell'orientamento LDraw del pezzo:
# i mattoncini e le piastre hanno il lato lungo lungo X; le tegole scendono verso -Z con gli stud sul lato +Z;
# l'angolo convesso scende verso +X e -Z; i colmi hanno il colmo lungo X.
LIBRARY: list[tuple[str, str, int, int, int]] = [
    # Mattoncini
    ("3005", "brick", 1, 1, 3), ("3004", "brick", 1, 2, 3), ("3622", "brick", 1, 3, 3),
    ("3010", "brick", 1, 4, 3), ("3009", "brick", 1, 6, 3), ("3008", "brick", 1, 8, 3),
    ("6111", "brick", 1, 10, 3), ("6112", "brick", 1, 12, 3), ("2465", "brick", 1, 16, 3),
    ("3003", "brick", 2, 2, 3), ("3002", "brick", 2, 3, 3), ("3001", "brick", 2, 4, 3),
    ("2456", "brick", 2, 6, 3), ("3007", "brick", 2, 8, 3), ("3006", "brick", 2, 10, 3),
    ("2356", "brick", 4, 6, 3), ("6212", "brick", 4, 10, 3),
    # Piastre
    ("3024", "plate", 1, 1, 1), ("3023", "plate", 1, 2, 1), ("3623", "plate", 1, 3, 1),
    ("3710", "plate", 1, 4, 1), ("3666", "plate", 1, 6, 1), ("3460", "plate", 1, 8, 1),
    ("4477", "plate", 1, 10, 1), ("60479", "plate", 1, 12, 1),
    ("3022", "plate", 2, 2, 1), ("3021", "plate", 2, 3, 1), ("3020", "plate", 2, 4, 1),
    ("3795", "plate", 2, 6, 1), ("3034", "plate", 2, 8, 1), ("3832", "plate", 2, 10, 1),
    ("2445", "plate", 2, 12, 1), ("4282", "plate", 2, 16, 1), ("3031", "plate", 4, 4, 1),
    ("3032", "plate", 4, 6, 1), ("3035", "plate", 4, 8, 1), ("3030", "plate", 4, 10, 1),
    ("3029", "plate", 4, 12, 1), ("3958", "plate", 6, 6, 1), ("3036", "plate", 6, 8, 1),
    ("3033", "plate", 6, 10, 1), ("3028", "plate", 6, 12, 1), ("3456", "plate", 6, 14, 1),
    ("3027", "plate", 6, 16, 1), ("41539", "plate", 8, 8, 1), ("92438", "plate", 8, 16, 1),
    ("91405", "plate", 16, 16, 1),
    # Tegole 45° (2 di profondità: una fila con gli stud, una inclinata)
    ("3040b", "slope", 2, 1, 3), ("3039", "slope", 2, 2, 3), ("3038", "slope", 2, 3, 3), ("3037", "slope", 2, 4, 3),
    # Angolo convesso 45° 2 x 2 (uno stud) e colmi 45° (nessuno stud)
    ("3045", "corner", 2, 2, 3),
    ("3044c", "ridge", 2, 1, 3), ("3044b", "ridge", 2, 1, 3), ("3043", "ridge", 2, 2, 3),
    # Basi
    ("3867", "baseplate", 16, 16, 1), ("3857", "baseplate", 16, 32, 1), ("3811", "baseplate", 32, 32, 1),
]


def download(name: str) -> list[dict[str, str]]:
    with urllib.request.urlopen(DOWNLOADS.format(name=name), timeout=120) as response:
        data = gzip.decompress(response.read()).decode("utf-8")
    return list(csv.DictReader(io.StringIO(data)))


def main() -> int:
    parts = {row["part_num"]: row["name"] for row in download("parts")}
    colors = {int(row["id"]): row for row in download("colors")}
    availability: dict[str, set[int]] = {}
    for row in download("elements"):
        availability.setdefault(row["part_num"], set()).add(int(row["color_id"]))

    library = []
    used_colors: set[int] = set()
    for part_num, kind, width, length, height in LIBRARY:
        if part_num not in parts:
            print(f"ATTENZIONE: {part_num} non esiste nel catalogo Rebrickable", file=sys.stderr)
            continue
        # Solo colori opachi e noti: i trasparenti non sono adatti a strutture portanti.
        available = sorted(
            c for c in availability.get(part_num, set())
            if c in colors and c >= 0 and colors[c]["is_trans"] != "True"
        )
        used_colors.update(available)
        library.append({
            "partNum": part_num, "name": parts[part_num], "kind": kind,
            "width": width, "length": length, "height": height, "colors": available,
        })

    snapshot = {
        "source": "Rebrickable (https://rebrickable.com/downloads/)",
        "generatedAt": dt.datetime.now(dt.UTC).strftime("%Y-%m-%d"),
        "colors": [
            {"id": c, "name": colors[c]["name"], "rgb": colors[c]["rgb"].upper()}
            for c in sorted(used_colors)
        ],
        "parts": library,
    }
    TARGET.parent.mkdir(parents=True, exist_ok=True)
    TARGET.write_text(json.dumps(snapshot, ensure_ascii=False, indent=1), encoding="utf-8")
    print(f"{len(library)} pezzi, {len(used_colors)} colori -> {TARGET}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
