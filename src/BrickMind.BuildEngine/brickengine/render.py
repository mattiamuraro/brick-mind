"""Vista isometrica in SVG del modello o di un passo di montaggio.

Ogni pezzo è scomposto in celle di 1 x 1 bottoncini alte una piastra. Le celle delle tegole sono
tronchi di cuneo: a ogni piastra la superficie arretra verso il lato con gli stud. Si disegnano solo
le facce rivolte all'osservatore, dal fondo verso di lui, e i contorni solo dove cambia pezzo.
"""

from __future__ import annotations

import math
from dataclasses import dataclass
from xml.sax.saxutils import escape

from .shapes import cell_shapes

COS30 = math.cos(math.radians(30))
UNIT = 16.0  # pixel per bottoncino
PLATE_STUDS = 0.4  # una piastra è alta 0,4 bottoncini
PLATE_HEIGHT = UNIT * PLATE_STUDS
MARGIN = 12.0
VIEW = (1.0, 1.0, 1.0)  # direzione verso l'osservatore (x, altezza in bottoncini, z)

Point3 = tuple[float, float, float]  # (x, y in piastre, z)


@dataclass(frozen=True)
class RenderBox:
    x: int
    y: int  # piastre
    z: int
    size_x: int
    size_z: int
    height: int  # piastre
    rgb: str
    state: str = "done"  # done | current | faded
    shape: str = "box"
    facing: str | None = None


@dataclass(frozen=True)
class _Cell:
    index: int
    profile: tuple[int, int]
    stud: bool


def _project(x: float, y: float, z: float) -> tuple[float, float]:
    return (x - z) * COS30 * UNIT, (x + z) * 0.5 * UNIT - y * PLATE_HEIGHT


def _shade(rgb: str, factor: float) -> str:
    r, g, b = (int(rgb[i:i + 2], 16) for i in (0, 2, 4))
    return f"#{min(255, int(r * factor)):02x}{min(255, int(g * factor)):02x}{min(255, int(b * factor)):02x}"


def _fade(rgb: str, amount: float = 0.6) -> str:
    r, g, b = (int(rgb[i:i + 2], 16) for i in (0, 2, 4))
    mix = lambda c: int(c + (235 - c) * amount)  # noqa: E731
    return f"{mix(r):02X}{mix(g):02X}{mix(b):02X}"


def _outline(rgb: str) -> str:
    r, g, b = (int(rgb[i:i + 2], 16) for i in (0, 2, 4))
    luminance = 0.299 * r + 0.587 * g + 0.114 * b
    return "#5a5a5a" if luminance < 60 else _shade(rgb, 0.45)


def _span(start: int, extent: float, direction: int) -> tuple[float, float]:
    """Intervallo occupato su un asse: pieno, o ridotto a ``extent`` dal lato opposto a quello basso."""
    if direction > 0:
        return start, start + extent
    if direction < 0:
        return start + 1 - extent, start + 1
    return start, start + 1


def _normal(points: list[Point3]) -> tuple[float, float, float]:
    """Normale (non normalizzata) con l'altezza in bottoncini, per il confronto con la vista."""
    p = [(x, y * PLATE_STUDS, z) for x, y, z in points]
    nx = ny = nz = 0.0
    for i, (x1, y1, z1) in enumerate(p):
        x2, y2, z2 = p[(i + 1) % len(p)]
        nx += (y1 - y2) * (z1 + z2)
        ny += (z1 - z2) * (x1 + x2)
        nz += (x1 - x2) * (y1 + y2)
    return nx, ny, nz


def render_svg(boxes: list[RenderBox], title: str = "Modello") -> str:
    owner: dict[tuple[int, int, int], _Cell] = {}
    for index, box in enumerate(boxes):
        shapes = cell_shapes(box.shape, box.facing, box.x, box.z, box.size_x, box.size_z)
        for (cx, cz), cell in shapes.items():
            for dy in range(box.height):
                owner[(cx, box.y + dy, cz)] = _Cell(index, cell.profile, cell.stud)

    if not owner:
        return ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 60" role="img">'
                f"<title>{escape(title)}</title></svg>")

    def same(cell: tuple[int, int, int], index: int) -> bool:
        other = owner.get(cell)
        return other is not None and other.index == index

    def full(cell: tuple[int, int, int]) -> bool:
        other = owner.get(cell)
        return other is not None and other.profile == (0, 0)

    elements: list[str] = []
    xs: list[float] = []
    ys: list[float] = []

    def polygon(points: list[Point3], fill: str) -> None:
        projected = [_project(*pt) for pt in points]
        for px, py in projected:
            xs.append(px)
            ys.append(py)
        coords = " ".join(f"{px:.1f},{py:.1f}" for px, py in projected)
        elements.append(f'<polygon points="{coords}" fill="{fill}"/>')

    def line(a: Point3, b: Point3, stroke: str, width: float) -> None:
        (x1, y1), (x2, y2) = _project(*a), _project(*b)
        elements.append(f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" '
                        f'stroke="{stroke}" stroke-width="{width}" stroke-linecap="round"/>')

    # Dal più lontano al più vicino: l'osservatore guarda da +X, +Z, dall'alto.
    depth = lambda item: (item[0][0] + item[0][2] + item[0][1] * PLATE_STUDS, item[0][1])  # noqa: E731
    for (x, y, z), cell in sorted(owner.items(), key=depth):
        box = boxes[cell.index]
        rgb = _fade(box.rgb) if box.state == "faded" else box.rgb
        stroke = _outline(rgb)
        width = 1.6 if box.state == "current" else 0.9
        px, pz = cell.profile
        level = y - box.y
        if px or pz:
            bottom, top = 1 - level / box.height, 1 - (level + 1) / box.height
        else:
            bottom = top = 1.0
        bx0, bx1 = _span(x, bottom, px)
        bz0, bz1 = _span(z, bottom, pz)
        tx0, tx1 = _span(x, top, px)
        tz0, tz1 = _span(z, top, pz)
        y0, y1 = y, y + 1

        # Facce laterali: (lato, poligono, inclinata); i vertici sono a, b in basso e c, d in alto.
        sides = [
            ((1, 0), [(bx1, y0, bz0), (bx1, y0, bz1), (tx1, y1, tz1), (tx1, y1, tz0)], px > 0),
            ((-1, 0), [(bx0, y0, bz1), (bx0, y0, bz0), (tx0, y1, tz0), (tx0, y1, tz1)], px < 0),
            ((0, 1), [(bx1, y0, bz1), (bx0, y0, bz1), (tx0, y1, tz1), (tx1, y1, tz1)], pz > 0),
            ((0, -1), [(bx0, y0, bz0), (bx1, y0, bz0), (tx1, y1, tz0), (tx0, y1, tz0)], pz < 0),
        ]
        for (dx, dz), points, slanted in sides:
            normal = _normal(points)
            if normal[0] * dx + normal[2] * dz < 0:  # orientata verso l'esterno della cella
                normal = (-normal[0], -normal[1], -normal[2])
            if sum(n * v for n, v in zip(normal, VIEW)) <= 1e-9:
                continue
            if not slanted and full((x + dx, y, z + dz)):
                continue
            shade = 0.93 if slanted else (0.72 if dx else 0.86)
            polygon(points, _shade(rgb, shade))
            a, b, c, d = points
            lateral = (0, 1) if dx else (1, 0)
            # Spigoli laterali: quelli sul lato a/d e b/c, verso il vicino perpendicolare corrispondente.
            first, second = (a, d), (b, c)
            first_side = -1 if (first[0][0] + first[0][2]) < (second[0][0] + second[0][2]) else 1
            edges = [
                ((x, y - 1, z), a, b),
                ((x, y + 1, z), d, c),
                ((x + lateral[0] * first_side, y, z + lateral[1] * first_side), *first),
                ((x - lateral[0] * first_side, y, z - lateral[1] * first_side), *second),
            ]
            for neighbour, p1, p2 in edges:
                if not same(neighbour, cell.index):
                    line(p1, p2, stroke, width)

        has_top = (tx1 - tx0) > 1e-9 and (tz1 - tz0) > 1e-9
        if has_top and (x, y + 1, z) not in owner:
            corners = [(tx0, y1, tz0), (tx1, y1, tz0), (tx1, y1, tz1), (tx0, y1, tz1)]
            polygon(corners, f"#{rgb}")
            for (dx, dz), a, b in (((0, -1), corners[0], corners[1]), ((1, 0), corners[1], corners[2]),
                                   ((0, 1), corners[2], corners[3]), ((-1, 0), corners[3], corners[0])):
                if not same((x + dx, y, z + dz), cell.index):
                    line(a, b, stroke, width)
            if cell.stud and level == box.height - 1:
                cx, cy = _project(x + 0.5, y1, z + 0.5)
                rx, ry, lift = UNIT * 0.3 * COS30 * 1.15, UNIT * 0.3 * 0.58, PLATE_HEIGHT * 0.45
                elements.append(
                    f'<rect x="{cx - rx:.1f}" y="{cy - lift:.1f}" width="{2 * rx:.1f}" height="{lift:.1f}" '
                    f'fill="{_shade(rgb, 0.8)}"/>'
                    f'<ellipse cx="{cx:.1f}" cy="{cy:.1f}" rx="{rx:.1f}" ry="{ry:.1f}" fill="{_shade(rgb, 0.8)}"/>'
                    f'<ellipse cx="{cx:.1f}" cy="{cy - lift:.1f}" rx="{rx:.1f}" ry="{ry:.1f}" fill="#{rgb}" '
                    f'stroke="{stroke}" stroke-width="0.5"/>'
                )
                ys.append(cy - lift - ry)

    min_x, max_x, min_y, max_y = min(xs) - MARGIN, max(xs) + MARGIN, min(ys) - MARGIN, max(ys) + MARGIN
    w, h = max_x - min_x, max_y - min_y
    return (
        f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{min_x:.1f} {min_y:.1f} {w:.1f} {h:.1f}" '
        f'width="{w:.0f}" height="{h:.0f}" role="img"><title>{escape(title)}</title>'
        + "".join(elements) + "</svg>"
    )
