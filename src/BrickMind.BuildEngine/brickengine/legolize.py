"""Legolizzazione: dai voxel ai pezzi reali, con verifica degli incastri.

Due pezzi sono incastrati solo se uno poggia sull'altro con almeno un bottoncino in comune
(l'adiacenza laterale non tiene insieme nulla; sulle parti inclinate delle tegole non c'è nessuno stud).
Il modello è valido quando tutti i pezzi formano un'unica struttura collegata alla base.
"""

from __future__ import annotations

import math
import random
import time
from collections.abc import Iterable, Iterator
from dataclasses import dataclass

from .catalog import Catalog, Color, PartType
from .scene import Problem, VoxelGrid
from .shapes import DIRECTIONS, CellShape, cell_shapes, corner_facing

BRICK_PLATES = 3
UNIT_BRICK = "3005"
MAX_REPORTED_REGIONS = 5
DEFAULT_BASE_COLOR = "Green"


@dataclass
class Placement:
    part: PartType
    color_id: int
    x: int
    z: int
    y: int  # quota inferiore, in piastre
    size_x: int
    size_z: int
    layer: int  # strato di mattoncini; -1 per la base
    requested_color_id: int | None = None  # colore richiesto, se diverso da quello usato
    facing: str | None = None  # tegole, angoli e colmi: vedi shapes.py

    @property
    def height(self) -> int:
        return self.part.height

    @property
    def shape(self) -> str:
        return self.part.shape

    @property
    def rotated(self) -> bool:
        return self.size_x != self.part.length

    def cell_shapes(self) -> dict[tuple[int, int], CellShape]:
        return cell_shapes(self.shape, self.facing, self.x, self.z, self.size_x, self.size_z)

    def stud_cells(self) -> list[tuple[int, int]]:
        if self.shape == "box":
            return list(self.cells())
        return [c for c, shape in self.cell_shapes().items() if shape.stud]

    def cells(self) -> Iterator[tuple[int, int]]:
        for dx in range(self.size_x):
            for dz in range(self.size_z):
                yield self.x + dx, self.z + dz


class Stock:
    """Pezzi disponibili (codice, colore) -> quantità; None nel motore significa illimitati."""

    def __init__(self, quantities: dict[tuple[str, int], int]) -> None:
        self._quantities = {k: v for k, v in quantities.items() if v > 0}

    def available(self, part_num: str, color_id: int) -> bool:
        return self._quantities.get((part_num, color_id), 0) > 0

    def take(self, part_num: str, color_id: int) -> None:
        self._quantities[(part_num, color_id)] -= 1

    def entries(self) -> list[tuple[str, int]]:
        return [k for k, v in self._quantities.items() if v > 0]

    def copy(self) -> Stock:
        return Stock(dict(self._quantities))


@dataclass
class Legolization:
    placements: list[Placement]
    issues: list[Problem]
    warnings: list[Problem]
    width: int
    depth: int


class _UnionFind:
    def __init__(self, size: int) -> None:
        self.parent = list(range(size))

    def find(self, i: int) -> int:
        while self.parent[i] != i:
            self.parent[i] = self.parent[self.parent[i]]
            i = self.parent[i]
        return i

    def union(self, a: int, b: int) -> None:
        ra, rb = self.find(a), self.find(b)
        if ra != rb:
            self.parent[rb] = ra


def connections(placements: list[Placement]) -> list[set[int]]:
    """Per ogni pezzo, i pezzi a cui è incastrato (sopra o sotto, con bottoncini in comune).
    Il lato inferiore aggancia tutte le celle; quello superiore solo le celle con stud."""
    top: dict[tuple[int, int, int], int] = {}
    for index, p in enumerate(placements):
        for x, z in p.stud_cells():
            top[(x, z, p.y + p.height)] = index
    links: list[set[int]] = [set() for _ in placements]
    for index, p in enumerate(placements):
        for x, z in p.cells():
            below = top.get((x, z, p.y))
            if below is not None and below != index:
                links[index].add(below)
                links[below].add(index)
    return links


def _components(placements: list[Placement]) -> list[int]:
    uf = _UnionFind(len(placements))
    for index, linked in enumerate(connections(placements)):
        for other in linked:
            uf.union(index, other)
    return [uf.find(i) for i in range(len(placements))]


def _main_component(placements: list[Placement], roots: list[int], base_index: int | None) -> int:
    if base_index is not None:
        return roots[base_index]
    weight: dict[int, int] = {}
    for p, root in zip(placements, roots):
        weight[root] = weight.get(root, 0) + p.size_x * p.size_z * p.height
    return max(weight, key=lambda r: weight[r])


def _bbox(cells: Iterable[tuple[int, int, int]]) -> dict[str, int]:
    xs, zs, ks = zip(*cells)
    return {"xMin": min(xs), "xMax": max(xs), "zMin": min(zs), "zMax": max(zs), "levelMin": min(ks), "levelMax": max(ks)}


def _describe(box: dict[str, int]) -> str:
    return (
        f"x {box['xMin']}-{box['xMax']}, z {box['zMin']}-{box['zMax']}, "
        f"brick levels {box['levelMin']}-{box['levelMax']} (relative to the model's lowest/front-left corner)"
    )


def floating_regions(grid: VoxelGrid, base: bool) -> list[set[tuple[int, int, int]]]:
    """Gruppi di voxel che nessuna tassellazione può collegare al resto.

    Collegamenti possibili: verticali sempre; orizzontali solo tra celle dello stesso colore
    (un pezzo ha un solo colore); con la base, tutte le celle del primo strato.
    """
    cells = list(grid.cells)
    index = {c: i for i, c in enumerate(cells)}
    ground = len(cells)
    uf = _UnionFind(len(cells) + 1)
    for (x, z, k), color in grid.cells.items():
        i = index[(x, z, k)]
        above = index.get((x, z, k + 1))
        if above is not None:
            uf.union(i, above)
        for nx, nz in ((x + 1, z), (x, z + 1)):
            n = (nx, nz, k)
            if n in index and grid.cells[n] == color:
                uf.union(i, index[n])
        if base and k == 0:
            uf.union(i, ground)

    groups: dict[int, set[tuple[int, int, int]]] = {}
    for c in cells:
        groups.setdefault(uf.find(index[c]), set()).add(c)
    if base:
        main = uf.find(ground)
    else:
        main = max(groups, key=lambda r: len(groups[r]))
    return sorted((g for r, g in groups.items() if r != main), key=len, reverse=True)


def _footprint(x: int, z: int, sx: int, sz: int) -> list[tuple[int, int]]:
    return [(x + dx, z + dz) for dx in range(sx) for dz in range(sz)]


def _color_distance(a: Color, b: Color) -> float:
    (r1, g1, b1), (r2, g2, b2) = a.components, b.components
    mean_r = (r1 + r2) / 2
    d = (2 + mean_r / 256) * (r1 - r2) ** 2 + 4 * (g1 - g2) ** 2 + (2 + (255 - mean_r) / 256) * (b1 - b2) ** 2
    return math.sqrt(d) / 765  # ~0 identici, ~1 opposti


class _Tiler:
    def __init__(self, grid: VoxelGrid, catalog: Catalog, stock: Stock | None, y_offset: int) -> None:
        self.grid = grid
        self.catalog = catalog
        self.stock = stock
        self.y_offset = y_offset
        self.layers = {k: grid.layer(k) for k in grid.layers()}
        self._bricks = {c: catalog.bricks(c) for c in set(grid.cells.values())}

    def run(self, rng: random.Random | None, focus: set[int] | None = None,
            ) -> tuple[list[Placement], list[tuple[int, int, int]]]:
        """Tassella strato per strato; con ``rng`` introduce variazioni (solo negli strati ``focus``, se indicati)."""
        stock = self.stock.copy() if self.stock else None
        placements: list[Placement] = []
        missing: list[tuple[int, int, int]] = []
        below: dict[tuple[int, int], int] = {}
        for k in sorted(self.layers):
            cells = self.layers[k]
            current: dict[tuple[int, int], int] = {}
            layer_rng = rng if focus is None or k in focus else None
            prefer_x = k % 2 == 0
            if layer_rng is not None and layer_rng.random() < 0.3:
                prefer_x = not prefer_x
            self._slopes(cells, k, stock, placements, current)
            leftover = self._tile(cells, below if k - 1 in self.layers else {}, k, prefer_x, stock, layer_rng,
                                  placements, current)
            if leftover and stock is not None:
                leftover = self._substitute(cells, leftover, k, stock, placements, current)
            missing.extend((x, z, k) for x, z in leftover)
            below = current
        return placements, missing

    def _place(self, part: PartType, color_id: int, x: int, z: int, sx: int, sz: int, k: int,
               placements: list[Placement], current: dict[tuple[int, int], int], requested: int | None = None,
               facing: str | None = None) -> None:
        placements.append(Placement(part, color_id, x, z, self.y_offset + k * BRICK_PLATES, sx, sz, k, requested,
                                    facing))
        for cell in _footprint(x, z, sx, sz):
            current[cell] = len(placements) - 1

    def _slopes(self, cells: dict[tuple[int, int], int], k: int, stock: Stock | None,
                placements: list[Placement], current: dict[tuple[int, int], int]) -> None:
        """Trasforma i gradini dei solidi inclinati in angoli, colmi e tegole 45°.

        Una cella è inclinabile se appartiene a un solido con le tegole, non ha nulla sopra ed è esposta
        verso il lato basso; la tegola ha bisogno anche della cella "posteriore" (con lo stud) dello stesso colore.
        """
        grid = self.grid

        def occupied(x: int, z: int, level: int = k) -> bool:
            return (x, z, level) in grid.cells

        def free(c: tuple[int, int], color: int) -> bool:
            return cells.get(c) == color and c not in current and (c[0], c[1], k) in grid.sloped

        def open_above(c: tuple[int, int]) -> bool:
            return not occupied(c[0], c[1], k + 1)

        def exposed(c: tuple[int, int], dx: int, dz: int) -> bool:
            return not occupied(c[0] + dx, c[1] + dz)

        def pick(parts: list[PartType], color: int) -> PartType | None:
            return next((p for p in parts if stock is None or stock.available(p.part_num, color)), None)

        def place(part: PartType, color: int, footprint: list[tuple[int, int]], facing: str) -> None:
            if stock is not None:
                stock.take(part.part_num, color)
            xs, zs = [c[0] for c in footprint], [c[1] for c in footprint]
            x0, z0 = min(xs), min(zs)
            self._place(part, color, x0, z0, max(xs) - x0 + 1, max(zs) - z0 + 1, k, placements, current,
                        facing=facing)

        order = sorted(c for c in cells if (c[0], c[1], k) in grid.sloped)
        if not order:
            return

        # 1. Angoli convessi: cella esterna esposta su due lati, due celle di bordo e una posteriore con lo stud.
        for c in order:
            color = cells[c]
            if not free(c, color) or not open_above(c):
                continue
            for dx, dz in ((1, 1), (1, -1), (-1, 1), (-1, -1)):
                edge_z = (c[0] - dx, c[1])  # sul bordo esposto verso dz
                edge_x = (c[0], c[1] - dz)  # sul bordo esposto verso dx
                back = (c[0] - dx, c[1] - dz)
                if not (exposed(c, dx, 0) and exposed(c, 0, dz)):
                    continue
                # La cella con lo stud deve reggere lo strato sopra: altrimenti è la cima (meglio un colmo).
                if not all(free(e, color) and open_above(e) for e in (edge_z, edge_x)) or not free(back, color)                         or open_above(back):
                    continue
                if not (exposed(edge_z, 0, dz) and exposed(edge_x, dx, 0)):
                    continue
                part = pick(self.catalog.corners(color), color)
                if part is not None:
                    place(part, color, [c, edge_z, edge_x, back], corner_facing(dx, dz))
                    break

        # 2. Colmi: due celle affiancate, scoperte sopra, esposte ai due lati opposti.
        for c in order:
            color = cells[c]
            for (dx, dz), axis in (((0, 1), "x"), ((1, 0), "z")):
                other = (c[0] + dx, c[1] + dz)
                pair = [c, other]
                if not all(free(e, color) and open_above(e) for e in pair):
                    continue
                if not (exposed(c, -dx, -dz) and exposed(other, dx, dz)):
                    continue
                parts = self.catalog.ridges(color)
                along = (1, 0) if axis == "x" else (0, 1)
                wide = [(e[0] + along[0], e[1] + along[1]) for e in pair]
                part = None
                if all(free(e, color) and open_above(e) for e in wide) and                         exposed(wide[0], -dx, -dz) and exposed(wide[1], dx, dz):
                    part = pick([p for p in parts if p.length == 2], color)
                    footprint = pair + wide
                if part is None:
                    part = pick([p for p in parts if p.length == 1], color)
                    footprint = pair
                if part is not None:
                    place(part, color, footprint, axis)
                    break

        # 3. Tegole: file di celle esposte verso lo stesso lato, ciascuna con la cella posteriore.
        for facing, (dx, dz) in DIRECTIONS.items():
            along = (0, 1) if dx else (1, 0)

            def front(c: tuple[int, int], color: int) -> bool:
                back = (c[0] - dx, c[1] - dz)
                # Gradino vero: la cella con gli stud regge lo strato sopra (altrimenti la superficie
                # non scende verso questo lato, es. le testate verticali di un tetto a capanna).
                return free(c, color) and open_above(c) and exposed(c, dx, dz) and free(back, color)                     and not open_above(back)

            for c in order:
                color = cells.get(c)
                if color is None or not front(c, color):
                    continue
                # Fila contigua a partire da c.
                row = [c]
                while True:
                    n = (row[-1][0] + along[0], row[-1][1] + along[1])
                    if not front(n, color):
                        break
                    row.append(n)
                while row:
                    part = pick([p for p in self.catalog.slopes(color) if p.length <= len(row)], color)
                    if part is None:
                        break
                    run = row[:part.length]
                    row = row[part.length:]
                    place(part, color, run + [(e[0] - dx, e[1] - dz) for e in run], facing)

    def _tile(self, cells: dict[tuple[int, int], int], below: dict[tuple[int, int], int], k: int, prefer_x: bool,
              stock: Stock | None, rng: random.Random | None, placements: list[Placement],
              current: dict[tuple[int, int], int]) -> set[tuple[int, int]]:
        order = sorted(cells, key=(lambda c: (c[1], c[0])) if prefer_x else (lambda c: (c[0], c[1])))
        leftover: set[tuple[int, int]] = set()
        for x, z in order:
            if (x, z) in current:
                continue
            color = cells[(x, z)]
            best: tuple[float, PartType, int, int] | None = None
            for part in self._bricks[color]:
                if stock is not None and not stock.available(part.part_num, color):
                    continue
                for sx, sz in part.orientations():
                    fp = _footprint(x, z, sx, sz)
                    if any(cells.get(c) != color or c in current for c in fp):
                        continue
                    linked = {below[c] for c in fp if c in below}
                    # Più grande = meno pezzi; più pezzi sotto = giunti sfalsati e struttura più solida.
                    score = part.area * 4 + len(linked) * 5 + (1 if (sx >= sz) == prefer_x else 0)
                    if rng is not None:
                        score += rng.random() * 8
                    if best is None or score > best[0]:
                        best = (score, part, sx, sz)
            if best is None:
                leftover.add((x, z))
                continue
            _, part, sx, sz = best
            if stock is not None:
                stock.take(part.part_num, color)
            self._place(part, color, x, z, sx, sz, k, placements, current)
        return leftover

    def _substitute(self, cells: dict[tuple[int, int], int], leftover: set[tuple[int, int]], k: int, stock: Stock,
                    placements: list[Placement], current: dict[tuple[int, int], int]) -> set[tuple[int, int]]:
        """Copre le celle rimaste con pezzi posseduti di altri colori, i più simili possibile."""
        remaining = set(leftover)
        for x, z in sorted(leftover, key=lambda c: (c[1], c[0])):
            if (x, z) not in remaining:
                continue
            wanted = self.catalog.color(cells[(x, z)])
            best: tuple[float, PartType, int, int, int] | None = None
            for part_num, color_id in stock.entries():
                part = self.catalog.part(part_num)
                if part is None or part.kind != "brick":
                    continue
                distance = _color_distance(wanted, self.catalog.color(color_id))
                for sx, sz in part.orientations():
                    fp = _footprint(x, z, sx, sz)
                    if any(c not in remaining for c in fp):
                        continue
                    score = part.area - distance * 40
                    if best is None or score > best[0]:
                        best = (score, part, color_id, sx, sz)
            if best is None:
                continue
            _, part, color_id, sx, sz = best
            stock.take(part.part_num, color_id)
            self._place(part, color_id, x, z, sx, sz, k, placements, current, requested=cells[(x, z)])
            remaining.difference_update(_footprint(x, z, sx, sz))
        return remaining


def _choose_base(catalog: Catalog, width: int, depth: int, color: Color | None,
                 stock: Stock | None) -> tuple[PartType, int, int, int] | None:
    """Piastra più piccola che copre l'ingombro: (pezzo, colore, lato X, lato Z)."""
    for plate in catalog.base_plates():
        for sx, sz in plate.orientations():
            if sx < width or sz < depth:
                continue
            if stock is not None:
                owned = [c for p, c in stock.entries() if p == plate.part_num]
                if owned:
                    pick = color.id if color and color.id in owned else owned[0]
                    return plate, pick, sx, sz
                continue
            options = [catalog.color(c) for c in plate.colors]
            if not options:
                continue
            target = color or catalog.resolve_color(DEFAULT_BASE_COLOR)
            pick = target if target and target.id in plate.colors else catalog.nearest(target.rgb, options)
            return plate, pick.id, sx, sz
    return None


def legolize(grid: VoxelGrid, catalog: Catalog, *, base: bool = True, base_color: Color | None = None,
             stock: Stock | None = None, strict: bool = True, seed: int = 0,
             time_budget: float = 3.0) -> Legolization:
    issues: list[Problem] = []
    warnings: list[Problem] = []

    base_choice = None
    if base:
        base_choice = _choose_base(catalog, grid.width, grid.depth, base_color, stock)
        if base_choice is None:
            base = False
            warnings.append(Problem(
                "base_unavailable",
                "No base plate large enough is available: the model is built without a base.",
            ))
        elif stock is not None:
            stock = stock.copy()
            stock.take(base_choice[0].part_num, base_choice[1])

    # 1. Parti che nessuna disposizione di pezzi potrebbe collegare al modello.
    floating = floating_regions(grid, base)
    if floating:
        if strict:
            for region in floating[:MAX_REPORTED_REGIONS]:
                box = _bbox(region)
                issues.append(Problem(
                    "floating_region",
                    f"{len(region)} cells at {_describe(box)} are not attached to the rest of the model: "
                    "nothing supports them from below (or they touch only bricks of other colors sideways). "
                    "Add a support under them, move them onto the model or remove them.",
                    {**box, "cells": len(region)},
                ))
            return Legolization([], issues, warnings, grid.width, grid.depth)
        removed = {c for region in floating for c in region}
        grid = grid.without(removed)
        warnings.append(Problem(
            "floating_removed",
            f"{len(removed)} unsupported cells were removed.",
            {"count": len(removed)},
        ))

    # 2. Tassellazione, ritentata con variazioni casuali finché tutti i pezzi sono incastrati.
    y_offset = 1 if base else 0
    tiler = _Tiler(grid, catalog, stock, y_offset)
    base_part = Placement(base_choice[0], base_choice[1], 0, 0, 0, base_choice[2], base_choice[3], -1) if base_choice else None

    def evaluate(placements: list[Placement]) -> tuple[list[Placement], set[int]]:
        full = ([base_part] if base_part else []) + placements
        if base_part:
            # In valutazione la base copre l'intero ingombro del modello, già allineato all'origine.
            full[0] = Placement(base_part.part, base_part.color_id, 0, 0, 0, grid.width, grid.depth, -1)
        roots = _components(full)
        main = _main_component(full, roots, 0 if base_part else None)
        detached = {i for i, r in enumerate(roots) if r != main}
        return full, detached

    rng = random.Random(seed)
    placements, missing = tiler.run(None)
    full, detached = evaluate(placements)
    started = time.monotonic()
    attempts = stale = 0
    while detached and time.monotonic() - started < time_budget and attempts < 200 and stale < 30:
        attempts += 1
        stale += 1
        # Si varia solo attorno ai pezzi staccati (e, ogni tanto, ovunque) per non rompere ciò che regge.
        focus = None if attempts % 5 == 0 else {l for i in detached for l in range(full[i].layer - 1, full[i].layer + 2)}
        candidate, candidate_missing = tiler.run(rng, focus)
        candidate_full, candidate_detached = evaluate(candidate)
        if (len(candidate_missing), len(candidate_detached)) < (len(missing), len(detached)):
            placements, missing, full, detached = candidate, candidate_missing, candidate_full, candidate_detached
            stale = 0

    # 3. Pezzi mancanti (solo con il vincolo dei pezzi posseduti).
    if missing:
        by_color: dict[int, int] = {}
        for cell in missing:
            color = grid.cells[cell]
            by_color[color] = by_color.get(color, 0) + 1
        summary = ", ".join(f"{n} x {catalog.color(c).name}" for c, n in sorted(by_color.items(), key=lambda i: -i[1]))
        if strict:
            issues.append(Problem(
                "insufficient_parts",
                f"The owned parts are not enough: {len(missing)} cells (1 x 1 brick each) cannot be covered "
                f"({summary}). Make the model smaller or use colors the user owns more of.",
                {"cells": len(missing), "byColor": {catalog.color(c).name: n for c, n in by_color.items()}},
            ))
        else:
            warnings.append(Problem(
                "missing_cells",
                f"{len(missing)} cells were left empty for lack of owned parts ({summary}).",
                {"count": len(missing)},
            ))

    # 4. Pezzi che non si incastrano con il resto.
    if detached:
        if strict:
            cells = [(x, z, full[i].layer) for i in detached for x, z in full[i].cells()]
            issues.append(Problem(
                "weak_connection",
                f"{len(detached)} parts at {_describe(_bbox(cells))} would not be held by any stud: thin overhangs or "
                "sections one brick thick spanning sideways cannot be built. Support them from below, "
                "make them at least two bricks tall overlapping the structure, or shorten them.",
                {**_bbox(cells), "parts": len(detached)},
            ))
        else:
            warnings.append(Problem(
                "detached_removed",
                f"{len(detached)} parts that could not be attached were removed.",
                {"count": len(detached)},
            ))
            full = [p for i, p in enumerate(full) if i not in detached]
            # Rimuovendo pezzi possono staccarsene altri: si ripete finché la struttura è unica.
            while True:
                roots = _components(full)
                main = _main_component(full, roots, 0 if base_part else None)
                kept = [p for p, r in zip(full, roots) if r == main]
                if len(kept) == len(full):
                    break
                full = kept

    if issues:
        return Legolization([], issues, warnings, grid.width, grid.depth)

    substituted = [p for p in full if p.requested_color_id is not None]
    if substituted:
        warnings.append(Problem(
            "color_substituted",
            f"{len(substituted)} parts use a different color because the owned parts were not enough.",
            {"count": len(substituted)},
        ))

    # 5. Base reale centrata sotto i pezzi effettivamente posati: in modalità repair le parti rimosse
    #    possono ridurre l'ingombro, e allora basta una piastra più piccola.
    width, depth = grid.width, grid.depth
    if base_part:
        bricks = full[1:]
        min_x = min((p.x for p in bricks), default=0)
        min_z = min((p.z for p in bricks), default=0)
        used_x = max((p.x + p.size_x for p in bricks), default=width) - min_x
        used_z = max((p.z + p.size_z for p in bricks), default=depth) - min_z
        if stock is None and (used_x, used_z) != (width, depth):
            smaller = _choose_base(catalog, used_x, used_z, base_color, None)
            if smaller:
                base_part = Placement(smaller[0], smaller[1], 0, 0, 0, smaller[2], smaller[3], -1)
        ox = (base_part.size_x - used_x) // 2 - min_x
        oz = (base_part.size_z - used_z) // 2 - min_z
        for p in bricks:
            p.x += ox
            p.z += oz
        full = [base_part] + bricks
        width, depth = base_part.size_x, base_part.size_z

    return Legolization(full, issues, warnings, width, depth)
