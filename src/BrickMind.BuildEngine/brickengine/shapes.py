"""Forma delle celle occupate da un pezzo: dove ha gli stud e quali celle sono inclinate.

Forme:
- box: mattoncini, piastre e basi; tutte le celle piene, con stud.
- slope: tegola 45°; ``facing`` ("+x", "-x", "+z", "-z") è il lato basso. La fila verso ``facing`` è
  inclinata, l'altra ha gli stud.
- corner: angolo convesso 2 x 2; ``facing`` = due lati bassi, es. "+x-z". Uno stud nella cella opposta.
- ridge: colmo; ``facing`` = asse del colmo ("x" o "z"); le due file scendono ai lati, nessuno stud.

Il profilo di una cella (px, pz) indica verso dove scende la sua superficie su ciascun asse
(0 = piena su quell'asse).
"""

from __future__ import annotations

from dataclasses import dataclass

DIRECTIONS: dict[str, tuple[int, int]] = {"+x": (1, 0), "-x": (-1, 0), "+z": (0, 1), "-z": (0, -1)}


@dataclass(frozen=True)
class CellShape:
    profile: tuple[int, int]
    stud: bool


def corner_facing(dx: int, dz: int) -> str:
    return ("+x" if dx > 0 else "-x") + ("+z" if dz > 0 else "-z")


def parse_corner(facing: str) -> tuple[int, int]:
    return DIRECTIONS[facing[:2]][0], DIRECTIONS[facing[2:]][1]


def cell_shapes(shape: str, facing: str | None, x: int, z: int, size_x: int, size_z: int,
                ) -> dict[tuple[int, int], CellShape]:
    cells = [(x + dx, z + dz) for dx in range(size_x) for dz in range(size_z)]
    full = CellShape((0, 0), True)

    if shape == "slope" and facing in DIRECTIONS:
        fx, fz = DIRECTIONS[facing]

        def front(cx: int, cz: int) -> bool:
            if fx:
                return cx == (x + size_x - 1 if fx > 0 else x)
            return cz == (z + size_z - 1 if fz > 0 else z)

        return {c: CellShape((fx, fz), False) if front(*c) else full for c in cells}

    if shape == "corner" and facing and facing[:2] in ("+x", "-x") and facing[2:] in ("+z", "-z"):
        dx, dz = parse_corner(facing)
        outer_x = x + 1 if dx > 0 else x
        outer_z = z + 1 if dz > 0 else z
        result = {}
        for cx, cz in cells:
            on_x, on_z = cx == outer_x, cz == outer_z
            if on_x and on_z:
                result[(cx, cz)] = CellShape((dx, dz), False)
            elif on_x:
                result[(cx, cz)] = CellShape((dx, 0), False)
            elif on_z:
                result[(cx, cz)] = CellShape((0, dz), False)
            else:
                result[(cx, cz)] = full
        return result

    if shape == "ridge":
        if facing == "z":
            return {(cx, cz): CellShape((-1 if cx == x else 1, 0), False) for cx, cz in cells}
        return {(cx, cz): CellShape((0, -1 if cz == z else 1), False) for cx, cz in cells}

    return {c: full for c in cells}
