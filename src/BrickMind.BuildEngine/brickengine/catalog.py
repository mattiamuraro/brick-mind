"""Libreria dei pezzi e dei colori: solo combinazioni pezzo/colore esistenti come elementi LEGO."""

from __future__ import annotations

import json
import re
from dataclasses import dataclass
from functools import lru_cache
from pathlib import Path

DEFAULT_PATH = Path(__file__).resolve().parent / "data" / "catalog.json"

# Nomi ufficiali LEGO e grafie comuni -> nome Rebrickable.
ALIASES: dict[str, str] = {
    "bright red": "Red",
    "bright blue": "Blue",
    "bright yellow": "Yellow",
    "bright orange": "Orange",
    "dark green": "Dark Green",
    "earth green": "Dark Green",
    "earth blue": "Dark Blue",
    "dark stone gray": "Dark Bluish Gray",
    "medium stone gray": "Light Bluish Gray",
    "light stone gray": "Very Light Bluish Gray",
    "light bluish grey": "Light Bluish Gray",
    "gray": "Light Bluish Gray",
    "light gray": "Light Bluish Gray",
    "dark gray": "Dark Bluish Gray",
    "grey": "Light Bluish Gray",
    "brick yellow": "Tan",
    "sand yellow": "Dark Tan",
    "beige": "Tan",
    "brown": "Reddish Brown",
    "bright yellowish green": "Lime",
    "new dark red": "Dark Red",
    "bright purple": "Dark Pink",
    "medium blue": "Medium Blue",
    "light blue": "Medium Azure",
    "sky blue": "Medium Azure",
    "silver": "Flat Silver",
    "gold": "Pearl Gold",
}

HEX = re.compile(r"^#?([0-9a-fA-F]{6})$")


@dataclass(frozen=True)
class Color:
    id: int
    name: str
    rgb: str

    @property
    def components(self) -> tuple[int, int, int]:
        return int(self.rgb[0:2], 16), int(self.rgb[2:4], 16), int(self.rgb[4:6], 16)


@dataclass(frozen=True)
class PartType:
    part_num: str
    name: str
    kind: str  # brick | plate | baseplate | slope | corner | ridge
    width: int  # lato lungo l'asse Z del pezzo in orientamento LDraw, in bottoncini
    length: int  # lato lungo l'asse X del pezzo in orientamento LDraw (il lato lungo dei mattoncini)
    height: int  # in piastre (mattoncino = 3)
    colors: frozenset[int]

    @property
    def area(self) -> int:
        return self.width * self.length

    @property
    def shape(self) -> str:
        """Forma per incastri e disegno (vedi ``shapes.py``)."""
        return self.kind if self.kind in ("slope", "corner", "ridge") else "box"

    def orientations(self) -> list[tuple[int, int]]:
        """Ingombri (x, z) possibili: lato lungo lungo X (orientamento LDraw) e, se diverso, lungo Z."""
        return [(self.length, self.width)] if self.width == self.length else [
            (self.length, self.width),
            (self.width, self.length),
        ]


def _normalize(name: str) -> str:
    return re.sub(r"\s+", " ", name.strip().lower().replace("grey", "gray"))


class Catalog:
    def __init__(self, colors: list[Color], parts: list[PartType], source: str = "") -> None:
        self.source = source
        self.colors = colors
        self.parts = parts
        self._colors_by_id = {c.id: c for c in colors}
        self._colors_by_name = {_normalize(c.name): c for c in colors}
        self._parts_by_num = {p.part_num: p for p in parts}

    @classmethod
    def load(cls, path: Path = DEFAULT_PATH) -> Catalog:
        data = json.loads(path.read_text(encoding="utf-8"))
        colors = [Color(c["id"], c["name"], c["rgb"]) for c in data["colors"]]
        parts = [
            PartType(p["partNum"], p["name"], p["kind"], p["width"], p["length"], p["height"], frozenset(p["colors"]))
            for p in data["parts"]
        ]
        return cls(colors, parts, data.get("source", ""))

    def color(self, color_id: int) -> Color:
        return self._colors_by_id[color_id]

    def part(self, part_num: str) -> PartType | None:
        return self._parts_by_num.get(part_num)

    def resolve_color(self, name: str | None) -> Color | None:
        """Colore per nome Rebrickable, nome ufficiale LEGO o esadecimale (#RRGGBB → il più vicino)."""
        if not name or not name.strip():
            return None
        match = HEX.match(name.strip())
        if match:
            return self.nearest(match.group(1).upper(), self.colors)
        key = _normalize(name)
        if key in self._colors_by_name:
            return self._colors_by_name[key]
        alias = ALIASES.get(key)
        return self._colors_by_name.get(_normalize(alias)) if alias else None

    @staticmethod
    def nearest(rgb: str, candidates: list[Color]) -> Color | None:
        if not candidates:
            return None
        target = Color(-1, "", rgb).components

        def distance(color: Color) -> float:
            r, g, b = color.components
            mean_r = (r + target[0]) / 2
            # Distanza "redmean": approssima la percezione umana meglio della distanza euclidea.
            return (2 + mean_r / 256) * (r - target[0]) ** 2 + 4 * (g - target[1]) ** 2 + (
                2 + (255 - mean_r) / 256
            ) * (b - target[2]) ** 2

        return min(candidates, key=distance)

    def bricks(self, color_id: int) -> list[PartType]:
        """Mattoncini disponibili nel colore, dal più grande."""
        return sorted(
            (p for p in self.parts if p.kind == "brick" and color_id in p.colors),
            key=lambda p: (-p.area, -p.length),
        )

    def slopes(self, color_id: int) -> list[PartType]:
        """Tegole 45° disponibili nel colore, dalla più larga."""
        return sorted((p for p in self.parts if p.kind == "slope" and color_id in p.colors), key=lambda p: -p.length)

    def corners(self, color_id: int) -> list[PartType]:
        return [p for p in self.parts if p.kind == "corner" and color_id in p.colors]

    def ridges(self, color_id: int) -> list[PartType]:
        """Colmi disponibili nel colore, dal più lungo."""
        return sorted((p for p in self.parts if p.kind == "ridge" and color_id in p.colors), key=lambda p: -p.length)

    def base_plates(self) -> list[PartType]:
        """Piastre utilizzabili come base, dalla più piccola."""
        return sorted((p for p in self.parts if p.kind in ("plate", "baseplate")), key=lambda p: (p.area, p.length))

    def is_buildable(self, color_id: int) -> bool:
        """Un colore è utilizzabile se esiste almeno il mattoncino 1 x 1 (copre qualunque forma)."""
        unit = self._parts_by_num.get("3005")
        return unit is not None and color_id in unit.colors

    def buildable_colors(self) -> list[Color]:
        return [c for c in self.colors if self.is_buildable(c.id)]


@lru_cache(maxsize=1)
def default_catalog() -> Catalog:
    return Catalog.load()
