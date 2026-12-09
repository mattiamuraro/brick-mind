"""Esportazione LDraw (.ldr), apribile con LeoCAD, Stud.io, LDView e simili.

Convenzioni LDraw: 1 bottoncino = 20 LDU, 1 piastra = 8 LDU, asse Y verso il basso.
L'origine dei mattoncini e delle piastre è al centro della faccia superiore, con il lato lungo lungo X.
Tegole (3040b, 3039, 3038, 3037): scendono verso -Z, origine al centro della fila con gli stud (lato +Z).
Angolo convesso 3045: scende verso +X e -Z, origine al centro della cella con lo stud.
Colmi (3044b/c, 3043): colmo lungo X, origine al centro.
Riferimento: file ufficiali della libreria LDraw (https://library.ldraw.org).
"""

from __future__ import annotations

from .catalog import Catalog
from .instructions import Step
from .legolize import Placement
from .shapes import DIRECTIONS, parse_corner

STUD = 20
PLATE = 8

# Colori il cui id Rebrickable coincide con il codice LDraw; gli altri usano un colore diretto RGB.
LDRAW_COMPATIBLE = {0, 1, 2, 4, 14, 15, 19, 25, 28, 70, 71, 72, 272, 288, 320}

IDENTITY = "1 0 0 0 1 0 0 0 1"
ROTATED = "0 0 1 0 1 0 -1 0 0"

# Rotazioni attorno a Y che portano il lato basso locale (-Z) sul lato indicato.
SLOPE_MATRIX = {
    "-z": IDENTITY,
    "+x": "0 0 -1 0 1 0 1 0 0",
    "-x": "0 0 1 0 1 0 -1 0 0",
    "+z": "-1 0 0 0 1 0 0 0 -1",
}
# Angolo convesso: i due lati bassi locali sono +X e -Z.
CORNER_MATRIX = {
    (1, -1): IDENTITY,
    (1, 1): "0 0 -1 0 1 0 1 0 0",
    (-1, -1): "0 0 1 0 1 0 -1 0 0",
    (-1, 1): "-1 0 0 0 1 0 0 0 -1",
}


def placement_transform(p: Placement) -> tuple[float, float, str]:
    """Posizione (X, Z) dell'origine LDraw del pezzo e matrice di rotazione."""
    cx = (p.x + p.size_x / 2) * STUD
    cz = (p.z + p.size_z / 2) * STUD
    half = STUD / 2
    if p.shape == "slope" and p.facing in SLOPE_MATRIX:
        fx, fz = DIRECTIONS[p.facing]
        return cx - fx * half, cz - fz * half, SLOPE_MATRIX[p.facing]
    if p.shape == "corner" and p.facing:
        dx, dz = parse_corner(p.facing)
        return cx - dx * half, cz - dz * half, CORNER_MATRIX[(dx, dz)]
    if p.shape == "ridge":
        return cx, cz, ROTATED if p.facing == "z" else IDENTITY
    return cx, cz, ROTATED if p.rotated else IDENTITY


def ldraw_color(color_id: int, catalog: Catalog) -> str:
    if color_id in LDRAW_COMPATIBLE:
        return str(color_id)
    return f"0x2{catalog.color(color_id).rgb}"


def _number(value: float) -> str:
    return f"{value:g}"


def to_ldraw(title: str, placements: list[Placement], steps: list[Step], catalog: Catalog) -> str:
    safe_title = " ".join(title.split()) or "BrickMind"
    lines = [
        f"0 {safe_title}",
        "0 Name: model.ldr",
        "0 Author: BrickMind",
        "0 !LICENSE Licensed under CC BY 4.0 : see CAreadme.txt",
        "",
    ]
    for step in steps:
        for index in step.placements:
            p = placements[index]
            cx, cz, matrix = placement_transform(p)
            top = -(p.y + p.height) * PLATE
            lines.append(
                f"1 {ldraw_color(p.color_id, catalog)} {_number(cx)} {_number(top)} {_number(cz)} {matrix} {p.part.part_num}.dat"
            )
        lines.append("0 STEP")
    return "\n".join(lines) + "\n"
