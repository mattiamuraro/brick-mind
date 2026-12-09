"""Componenti collegati: il progettista descrive le parti e come si attaccano, il motore calcola le posizioni.

I modelli linguistici piccoli sbagliano spesso le coordinate assolute dei solidi. Con i componenti il
progettista indica solo dimensioni e relazioni ("il manico a destra del corpo", "il tetto sopra le pareti",
"il logo sulla faccia frontale") e la geometria è calcolata qui in modo deterministico.

Tipi:
- solidi: block, cylinder, sphere, pyramid, roof (``hollow`` li svuota lasciando pareti spesse ``wall``);
- profile: sagoma disegnata a righe di caratteri (``pixels``) ed estrusa (lettere, cuori, sagome di animali);
- handle: manico a C sul lato ``face`` del componente ``on``;
- wheels: quattro ruote ai lati del componente ``on``;
- decal: decorazione dipinta sulla superficie di ``on`` (ricolora, non aggiunge materiale);
- opening: porta o finestra scavata nella superficie di ``on``.

Decorazioni e aperture possono avere un disegno a griglia (``pixels`` con la legenda ``palette``): scritte,
bandiere, facce, loghi. Solidi, decorazioni e aperture si ripetono con ``repeat`` (file di finestre, colonne,
merli) lungo ``repeatAlong``, distanziati di ``repeatGap``.

Unità come nella scena: X e Z in bottoncini, Y in mattoncini.
"""

from __future__ import annotations

import math
from dataclasses import dataclass
from typing import Literal

from pydantic import Field

from .model import BRICK_HEIGHT_IN_STUDS, ApiModel, Problem, Shape

ComponentType = Literal["block", "cylinder", "sphere", "pyramid", "roof", "profile", "handle", "wheels", "decal",
                        "opening"]
Side = Literal["top", "bottom", "left", "right", "front", "back"]
Face = Literal["front", "back", "left", "right", "top", "around"]
Pattern = Literal["fill", "frame", "cross", "circle", "stripes", "checker"]

SOLID_TYPES = {"block", "cylinder", "sphere", "pyramid", "roof", "profile"}
SHAPE_OF = {"block": "box", "cylinder": "cylinder", "sphere": "sphere", "pyramid": "pyramid", "roof": "roof"}
DEFAULT_WHEEL_COLOR = "Black"
MAX_PIXELS = 32  # righe e colonne di un disegno a griglia
MAX_REPEAT = 16
# Caratteri vuoti di un disegno: la cella resta com'è (decorazioni) o non c'è (sagome).
BLANK = frozenset(". _0")


class Attach(ApiModel):
    """Posizione rispetto a un altro solido: ``side`` del genitore, allineamento sull'altro asse e spostamento."""

    to: str
    side: Side = "top"
    align: Literal["center", "start", "end"] = "center"
    dx: float = 0
    dy: float = 0
    dz: float = 0


class Component(ApiModel):
    id: str | None = None
    type: ComponentType
    color: str | None = None
    width: float | None = None
    depth: float | None = None
    height: float | None = None
    radius: float | None = None
    # Tetti e ruote: "x" o "z". Sagome: asse di estrusione ("z" = vista di fronte, "x" = di lato, "y" = dall'alto).
    axis: Literal["x", "y", "z"] | None = None
    slopes: bool | None = None
    # Solidi cavi: pareti spesse "wall", con o senza fondo e coperchio.
    hollow: bool = False
    wall: int = Field(default=1, ge=1, le=8)
    floor: bool = True
    open_top: bool = True
    # Posizione assoluta (angolo minimo), usata solo senza "attach".
    x: float = 0
    y: float = 0
    z: float = 0
    attach: Attach | None = None
    # Manici, ruote, decorazioni e aperture: componente su cui si applicano e faccia.
    on: str | None = None
    face: Face | None = None
    pattern: Pattern = "fill"
    # Mattoncini dal fondo del componente "on" (default: centrato in altezza).
    elevation: float | None = None
    # Spostamento orizzontale lungo la faccia rispetto al centro, in bottoncini.
    offset: float = 0
    # Disegno a griglia (prima riga = in alto, o il retro per la faccia "top"); "palette": carattere -> colore.
    pixels: list[str] | None = None
    palette: dict[str, str] | None = None
    # Copie in fila: quante, lungo quale asse ("y" = in verticale) e a che distanza (bottoncini o mattoncini).
    repeat: int = Field(default=1, ge=1, le=MAX_REPEAT)
    repeat_along: Literal["x", "y", "z"] | None = None
    repeat_gap: float | None = Field(default=None, ge=0)

    @property
    def rows(self) -> list[str]:
        """Righe del disegno, limitate a MAX_PIXELS x MAX_PIXELS (vuoto senza disegno)."""
        return [row[:MAX_PIXELS] for row in (self.pixels or [])[:MAX_PIXELS]]

    def color_of(self, char: str) -> str | None:
        """Colore di un carattere del disegno (None = cella vuota)."""
        if char in BLANK:
            return None
        if self.palette and char in self.palette:
            return self.palette[char]
        return None if self.palette and self.color is None else (self.color or "")


@dataclass(frozen=True)
class Box:
    x: int
    y: int
    z: int
    w: int
    h: int
    d: int

    @property
    def x1(self) -> int:
        return self.x + self.w

    @property
    def y1(self) -> int:
        return self.y + self.h

    @property
    def z1(self) -> int:
        return self.z + self.d


@dataclass
class Decal:
    """Ricolora (o scava, con ``carve``) le celle in superficie viste dalla faccia ``face``, entro la regione."""

    x0: int
    x1: int
    y0: int
    y1: int
    z0: int
    z1: int
    face: str
    pattern: str = "fill"
    color: str | None = None
    carve: bool = False
    layers: int = 1
    # Disegno a griglia: righe dall'alto (dal retro per "top") e legenda carattere -> colore.
    pixels: tuple[str, ...] | None = None
    palette: dict[str, str] | None = None

    def shifted(self, dx: int = 0, dy: int = 0, dz: int = 0) -> Decal:
        return Decal(self.x0 + dx, self.x1 + dx, self.y0 + dy, self.y1 + dy, self.z0 + dz, self.z1 + dz, self.face,
                     self.pattern, self.color, self.carve, self.layers, self.pixels, self.palette)


Operation = Shape | Decal


def _snap(value: float) -> int:
    return math.floor(value + 0.5)


def _size(c: Component) -> tuple[float, float, float] | list[str]:
    """(larghezza, altezza, profondità) del solido, o i campi mancanti."""
    if c.type in ("block", "pyramid", "roof"):
        missing = [n for n in ("width", "depth", "height") if not getattr(c, n) or getattr(c, n) <= 0]
        return missing or (c.width, c.height, c.depth)
    if c.type == "cylinder":
        missing = [n for n in ("radius", "height") if not getattr(c, n) or getattr(c, n) <= 0]
        return missing or (2 * c.radius, c.height, 2 * c.radius)
    if c.type == "profile":
        rows = c.rows
        if not rows or not any(ch not in BLANK for row in rows for ch in row):
            return ["pixels"]
        cols = max(len(row) for row in rows)
        thick = lambda value: value if value and value > 0 else 1  # noqa: E731
        if c.axis == "x":
            return thick(c.width), len(rows), cols
        if c.axis == "y":
            return cols, thick(c.height), len(rows)
        return cols, len(rows), thick(c.depth)
    if not c.radius or c.radius <= 0:
        return ["radius"]
    return 2 * c.radius, 2 * c.radius / BRICK_HEIGHT_IN_STUDS, 2 * c.radius


def _gap(c: Component, along: str) -> float:
    if c.repeat_gap is not None:
        return c.repeat_gap
    return 0 if along == "y" else 1


def _row_size(size: tuple[float, float, float], c: Component) -> tuple[float, float, float]:
    """Dimensione dell'intera fila di copie (una sola copia senza ``repeat``)."""
    if c.repeat <= 1:
        return size
    along = c.repeat_along or "x"
    w, h, d = size
    n, gap = c.repeat, _gap(c, along)
    if along == "x":
        return n * w + (n - 1) * gap, h, d
    if along == "z":
        return w, h, n * d + (n - 1) * gap
    return w, n * h + (n - 1) * gap, d


def _copies(size: tuple[float, float, float], c: Component, row: Box) -> list[Box]:
    """Le copie di un solido ripetuto, dentro la fila ``row``."""
    w, h, d = max(1, _snap(size[0])), max(1, math.ceil(size[1] - 1e-9)), max(1, _snap(size[2]))
    if c.repeat <= 1:
        return [row]
    along = c.repeat_along or "x"
    gap = _gap(c, along)
    boxes = []
    for i in range(c.repeat):
        if along == "x":
            boxes.append(Box(row.x + _snap(i * (size[0] + gap)), row.y, row.z, w, h, d))
        elif along == "z":
            boxes.append(Box(row.x, row.y, row.z + _snap(i * (size[2] + gap)), w, h, d))
        else:
            boxes.append(Box(row.x, row.y + _snap(i * (size[1] + gap)), row.z, w, h, d))
    return boxes


def _along(start: int, end: int, length: float, align: str) -> float:
    if align == "start":
        return start
    if align == "end":
        return end - length
    return (start + end - length) / 2


def _place(size: tuple[float, float, float], c: Component, parent: Box | None) -> Box:
    w, h, d = size
    if parent is None or c.attach is None:
        x, y, z = c.x, c.y, c.z
    else:
        a = c.attach
        if a.side in ("top", "bottom"):
            x = _along(parent.x, parent.x1, w, a.align)
            z = _along(parent.z, parent.z1, d, a.align)
            y = parent.y1 if a.side == "top" else parent.y - h
        elif a.side in ("left", "right"):
            x = parent.x - w if a.side == "left" else parent.x1
            z = _along(parent.z, parent.z1, d, a.align)
            y = parent.y
        else:
            z = parent.z1 if a.side == "front" else parent.z - d
            x = _along(parent.x, parent.x1, w, a.align)
            y = parent.y
        x, y, z = x + a.dx, y + a.dy, z + a.dz
    return Box(_snap(x), _snap(y), _snap(z), max(1, _snap(w)), max(1, math.ceil(h - 1e-9)), max(1, _snap(d)))


def _profile_shapes(c: Component, box: Box) -> list[Shape]:
    """Sagoma estrusa: una barra per ogni tratto di caratteri uguali di una riga."""
    shapes = []
    for r, row in enumerate(c.rows):
        u = 0
        while u < len(row):
            char = row[u]
            end = u
            while end < len(row) and row[end] == char:
                end += 1
            color = c.color_of(char)
            if color is not None:
                run = end - u
                if c.axis == "x":  # vista di lato: colonne dal retro al davanti, righe dall'alto
                    dims = dict(x=box.x, y=box.y + box.h - 1 - r, z=box.z + u, width=box.w, height=1, depth=run)
                elif c.axis == "y":  # vista dall'alto: righe dal retro al davanti
                    dims = dict(x=box.x + u, y=box.y, z=box.z + r, width=run, height=box.h, depth=1)
                else:  # vista di fronte
                    dims = dict(x=box.x + u, y=box.y + box.h - 1 - r, z=box.z, width=run, height=1, depth=box.d)
                shapes.append(Shape(type="box", color=color or None, slopes=False, **dims))
            u = end
    return shapes


def _solid_shapes(c: Component, box: Box) -> list[Shape]:
    if c.type == "profile":
        return _profile_shapes(c, box)
    common = {"color": c.color, "slopes": c.slopes}
    if c.type == "cylinder":
        r = box.w / 2
        shapes = [Shape(type="cylinder", x=box.x + r, y=box.y, z=box.z + r, radius=r, height=box.h, **common)]
    elif c.type == "sphere":
        r = box.w / 2
        shapes = [Shape(type="sphere", x=box.x + r, y=box.y + box.h / 2, z=box.z + r, radius=r, **common)]
    else:
        axis = c.axis if c.axis in ("x", "z") else None
        shapes = [Shape(type=SHAPE_OF[c.type], x=box.x, y=box.y, z=box.z, width=box.w, depth=box.d, height=box.h,
                        axis=axis, **common)]

    if c.hollow and c.type in ("block", "cylinder"):
        bottom = 1 if c.floor else 0
        # Un coperchio di un solo strato sopra la cavità non sta insieme (i mattoncini non si agganciano di lato)
        # e il motore lo toglierebbe con tutto ciò che vi poggia: con due strati sfalsati i pezzi si legano.
        top = 0 if c.open_top else 2
        inner_h = box.h - bottom - top
        if c.type == "block" and box.w > 2 * c.wall and box.d > 2 * c.wall and inner_h > 0:
            shapes.append(Shape(type="box", x=box.x + c.wall, y=box.y + bottom, z=box.z + c.wall,
                                width=box.w - 2 * c.wall, depth=box.d - 2 * c.wall, height=inner_h, carve=True))
        elif c.type == "cylinder" and box.w / 2 > c.wall and inner_h > 0:
            r = box.w / 2
            shapes.append(Shape(type="cylinder", x=box.x + r, y=box.y + bottom, z=box.z + r, radius=r - c.wall,
                                height=inner_h, carve=True))
    return shapes


def _handle(c: Component, t: Box) -> list[Shape]:
    """Manico a C: due bracci che entrano di un bottoncino nella parete (per incastrarsi) e un montante."""
    face = c.face if c.face in ("left", "right", "front", "back") else "right"
    height = max(2, _snap(c.height)) if c.height else max(2, _snap(t.h * 0.6))
    height = min(height, max(2, t.h))
    reach = max(1, _snap(c.width)) if c.width else 2
    y0 = t.y + (_snap(c.elevation) if c.elevation is not None else (t.h - height) // 2)
    top = y0 + height - 1

    def box(x: int, y: int, z: int, w: int, h: int, d: int) -> Shape:
        return Shape(type="box", x=x, y=y, z=z, width=w, height=h, depth=d, color=c.color, slopes=False)

    if face in ("left", "right"):
        z = (t.z + t.z1 - 1) // 2 + _snap(c.offset)
        arm_x = t.x1 - 1 if face == "right" else t.x - reach
        bar_x = t.x1 + reach - 1 if face == "right" else t.x - reach
        return [box(arm_x, y0, z, reach + 1, 1, 1), box(arm_x, top, z, reach + 1, 1, 1),
                box(bar_x, y0, z, 1, height, 1)]
    x = (t.x + t.x1 - 1) // 2 + _snap(c.offset)
    arm_z = t.z1 - 1 if face == "front" else t.z - reach
    bar_z = t.z1 + reach - 1 if face == "front" else t.z - reach
    return [box(x, y0, arm_z, 1, 1, reach + 1), box(x, top, arm_z, 1, 1, reach + 1),
            box(x, y0, bar_z, 1, height, 1)]


def _wheels(c: Component, t: Box) -> list[Shape]:
    """Quattro ruote a cavallo dei due fianchi, a un quarto e tre quarti della lunghezza: metà dentro la
    carrozzeria (che le blocca dall'alto) e metà fuori."""
    axis = c.axis if c.axis in ("x", "z") else ("x" if t.w >= t.d else "z")
    diameter = max(1, _snap(2 * c.radius)) if c.radius else 2
    height = max(1, _snap(diameter / BRICK_HEIGHT_IN_STUDS))
    if t.h > 1:
        # La carrozzeria deve coprire la metà interna della ruota almeno per uno strato: è lì che la aggancia.
        height = min(height, t.h - 1)
    color = c.color or DEFAULT_WHEEL_COLOR
    y = t.y + (_snap(c.elevation) if c.elevation is not None else 0)
    shapes = []
    length = t.w if axis == "x" else t.d
    start = t.x if axis == "x" else t.z
    for fraction in (0.25, 0.75):
        along = _snap(start + length * fraction - diameter / 2)
        for side in ((t.z - 1, t.z1 - 1) if axis == "x" else (t.x - 1, t.x1 - 1)):
            if axis == "x":
                shapes.append(Shape(type="box", x=along, y=y, z=side, width=diameter, height=height, depth=2,
                                    color=color, slopes=False))
            else:
                shapes.append(Shape(type="box", x=side, y=y, z=along, width=2, height=height, depth=diameter,
                                    color=color, slopes=False))
    return shapes


def _surface(c: Component, t: Box, layers: int) -> Decal:
    rows = c.rows
    face = c.face or "front"
    if rows and face == "around":
        face = "front"  # un disegno sta su una faccia sola
    # Con un disegno l'area è quella del disegno (centrata sulla faccia), altrimenti width/height o tutta la faccia.
    cols = max((len(row) for row in rows), default=0)
    size_w = cols if rows else (max(1, _snap(c.width)) if c.width else None)
    size_h = len(rows) if rows else (max(1, _snap(c.height)) if c.height else None)
    height = min(size_h or t.h, t.h) if face != "top" else t.h
    y0 = t.y + (_snap(c.elevation) if c.elevation is not None else (t.h - height) // 2)
    x0, x1, z0, z1 = t.x, t.x1, t.z, t.z1
    if face in ("front", "back", "top"):
        width = min(size_w or t.w, t.w)
        x0 = _snap((t.x + t.x1 - width) / 2 + c.offset)
        x1 = x0 + width
    if face in ("left", "right"):
        width = min(size_w or t.d, t.d)
        z0 = _snap((t.z + t.z1 - width) / 2 + c.offset)
        z1 = z0 + width
    if face == "top":
        depth = min((len(rows) if rows else (max(1, _snap(c.depth)) if c.depth else None)) or t.d, t.d)
        z0 = _snap((t.z + t.z1 - depth) / 2)
        z1 = z0 + depth
        y0 = t.y
    return Decal(x0, x1, y0, y0 + height, z0, z1, face, c.pattern, c.color, carve=c.type == "opening", layers=layers,
                 pixels=tuple(rows) if rows else None, palette=dict(c.palette) if c.palette else None)


def _repeat_surface(c: Component, decal: Decal) -> list[Decal]:
    """Copie in fila di una decorazione o apertura (es. una fila di finestre), centrate sulla posizione
    indicata; in verticale partono da ``elevation`` se c'è."""
    if c.repeat <= 1:
        return [decal]
    vertical = c.repeat_along == "y" and decal.face != "top"
    if vertical:
        axis, span = "y", decal.y1 - decal.y0
    elif decal.face in ("left", "right") or (decal.face == "top" and c.repeat_along == "z"):
        axis, span = "z", decal.z1 - decal.z0
    else:
        axis, span = "x", decal.x1 - decal.x0
    gap = c.repeat_gap if c.repeat_gap is not None else (1 if vertical else 2)
    total = c.repeat * span + (c.repeat - 1) * gap
    start = 0.0 if vertical and c.elevation is not None else -(total - span) / 2
    copies = []
    for i in range(c.repeat):
        shift = _snap(start + i * (span + gap))
        copies.append(decal.shifted(**{f"d{axis}": shift}))
    return copies


def expand_components(components: list[Component]) -> tuple[list[tuple[str, Operation]], list[Problem]]:
    """Calcola posizioni e geometrie; restituisce (etichetta, operazione) nell'ordine di applicazione:
    solidi, decorazioni, aperture, manici e ruote."""
    issues: list[Problem] = []
    labels = [c.id or f"#{i}" for i, c in enumerate(components)]
    solids = {c.id: i for i, c in enumerate(components) if c.id and c.type in SOLID_TYPES}
    duplicated = sorted({c.id for c in components if c.id and sum(1 for o in components if o.id == c.id) > 1})
    for name in duplicated:
        issues.append(Problem("duplicate_id", f"Component id \"{name}\" is used more than once: ids must be unique.",
                              {"id": name}))

    boxes: dict[int, Box] = {}
    failed: set[int] = set()

    def unknown(index: int, ref: str) -> None:
        issues.append(Problem(
            "unknown_reference",
            f"Component {labels[index]} refers to \"{ref}\", which is not the id of a solid component "
            "(block, cylinder, sphere, pyramid, roof) of the scene.",
            {"component": labels[index], "reference": ref},
        ))

    def layout(index: int, visiting: set[int]) -> Box | None:
        if index in boxes:
            return boxes[index]
        if index in failed:
            return None
        c = components[index]
        size = _size(c)
        if isinstance(size, list):
            issues.append(Problem(
                "invalid_component",
                f"Component {labels[index]} ({c.type}) needs positive values for: {', '.join(size)}.",
                {"component": labels[index]},
            ))
            failed.add(index)
            return None
        parent = None
        # Un componente agganciato a sé stesso (errore frequente dei modelli piccoli, a cui lo schema JSON
        # chiede sempre "attach") non è un ciclo da segnalare: semplicemente non è agganciato.
        if c.attach is not None and c.attach.to != c.id:
            target = solids.get(c.attach.to)
            if target is None:
                unknown(index, c.attach.to)
                failed.add(index)
                return None
            if target in visiting:
                issues.append(Problem("attach_cycle", f"Component {labels[index]} is attached in a cycle.",
                                      {"component": labels[index]}))
                failed.add(index)
                return None
            parent = layout(target, visiting | {index})
            if parent is None:
                failed.add(index)
                return None
        boxes[index] = _place(_row_size(size, c), c, parent)
        return boxes[index]

    operations: list[tuple[str, Operation]] = []
    for i, c in enumerate(components):
        if c.type in SOLID_TYPES and (box := layout(i, {i})) is not None:
            size = _size(c)
            for copy in _copies(size, c, box):  # type: ignore[arg-type]
                operations.extend((labels[i], shape) for shape in _solid_shapes(c, copy))

    def target_of(index: int) -> tuple[Component, Box] | None:
        c = components[index]
        ref = c.on or (c.attach.to if c.attach and c.attach.to != c.id else None)
        if ref is None:
            # Senza "on" si usa il solido più vicino che lo precede.
            previous = [j for j in range(index - 1, -1, -1) if components[j].type in SOLID_TYPES]
            if not previous:
                issues.append(Problem("missing_target", f"Component {labels[index]} ({c.type}) needs \"on\": "
                                                        "the id of the solid it belongs to.",
                                      {"component": labels[index]}))
                return None
            j = previous[0]
        else:
            j = solids.get(ref)
            if j is None:
                unknown(index, ref)
                return None
        box = layout(j, {j})
        return (components[j], box) if box is not None else None

    later: dict[str, list[tuple[str, Operation]]] = {"decal": [], "opening": [], "attachment": []}
    for i, c in enumerate(components):
        if c.type in SOLID_TYPES:
            continue
        found = target_of(i)
        if found is None:
            continue
        owner, box = found
        if c.type == "decal":
            later["decal"].extend((labels[i], d) for d in _repeat_surface(c, _surface(c, box, layers=1)))
        elif c.type == "opening":
            depth = owner.wall if owner.hollow else 1
            later["opening"].extend((labels[i], d) for d in _repeat_surface(c, _surface(c, box, layers=depth)))
        elif c.type == "handle":
            later["attachment"].extend((labels[i], s) for s in _handle(c, box))
        else:
            later["attachment"].extend((labels[i], s) for s in _wheels(c, box))

    return operations + later["decal"] + later["opening"] + later["attachment"], issues


def _mask(pattern: str, u: int, v: int, width: int, height: int) -> bool:
    if pattern == "frame":
        return u in (0, width - 1) or v in (0, height - 1)
    if pattern == "cross":
        thickness = max(1, round(min(width, height) / 4))
        return abs(2 * u - (width - 1)) <= thickness or abs(2 * v - (height - 1)) <= thickness
    if pattern == "circle":
        a = (2 * u - (width - 1)) / width
        b = (2 * v - (height - 1)) / height
        return a * a + b * b <= 1
    if pattern == "stripes":
        return v % 2 == 0
    if pattern == "checker":
        # Scacchiera: celle alternate in entrambe le direzioni, a partire dall'angolo.
        return (u + v) % 2 == 0
    return True


def decal_colors(decal: Decal) -> dict[str, str | None]:
    """Colore di ogni carattere usato nel disegno (None: cella da lasciare com'è, o da scavare)."""
    colors: dict[str, str | None] = {}
    for row in decal.pixels or ():
        for char in row:
            if char in colors:
                continue
            if char in BLANK:
                continue
            if decal.palette and char in decal.palette:
                colors[char] = decal.palette[char]
            elif not decal.palette or decal.color is not None:
                colors[char] = decal.color
    return colors


def _pixel(decal: Decal, u: int, v: int, width: int, height: int) -> str | None:
    """Carattere del disegno alla cella (u, v) della faccia, vista da davanti alla faccia stessa (v dal basso;
    per "top" v va dal retro al davanti)."""
    if decal.face in ("back", "right"):
        u = width - 1 - u
    row = v if decal.face == "top" else height - 1 - v
    rows = decal.pixels or ()
    if row >= len(rows) or u >= len(rows[row]):
        return None
    char = rows[row][u]
    if char in BLANK:
        return None
    if decal.palette and char not in decal.palette and decal.color is None and not decal.carve:
        return None
    return char


def apply_decal(cells: dict[tuple[int, int, int], int], sloped: set[tuple[int, int, int]], decal: Decal,
                color_id: int | None, pixel_colors: dict[str, int | None] | None = None) -> None:
    """Applica la decorazione alle celle (x, z, livello) già presenti. ``pixel_colors``: id colore di ogni
    carattere del disegno."""
    current: list[int | None] = [color_id]

    def touch(cell: tuple[int, int, int]) -> None:
        if decal.carve:
            cells.pop(cell, None)
            sloped.discard(cell)
        elif current[0] is not None:
            cells[cell] = current[0]

    def ray(points: list[tuple[int, int, int]]) -> None:
        hits = 0
        for cell in points:
            if cell in cells:
                touch(cell)
                hits += 1
                if hits >= decal.layers:
                    return
            elif hits:
                return

    def paints(u: int, v: int, width: int, height: int) -> bool:
        if decal.pixels is None:
            return _mask(decal.pattern, u, v, width, height)
        char = _pixel(decal, u, v, width, height)
        if char is None:
            return False
        current[0] = (pixel_colors or {}).get(char, color_id)
        return True

    xs, ys, zs = range(decal.x0, decal.x1), range(decal.y0, decal.y1), range(decal.z0, decal.z1)
    w, h, d = len(xs), len(ys), len(zs)
    face = decal.face
    if face in ("front", "back"):
        for u, x in enumerate(xs):
            for v, k in enumerate(ys):
                if paints(u, v, w, h):
                    ray([(x, z, k) for z in (reversed(zs) if face == "front" else zs)])
    elif face in ("left", "right"):
        for u, z in enumerate(zs):
            for v, k in enumerate(ys):
                if paints(u, v, d, h):
                    ray([(x, z, k) for x in (reversed(xs) if face == "right" else xs)])
    elif face == "top":
        for u, x in enumerate(xs):
            for v, z in enumerate(zs):
                if paints(u, v, w, d):
                    ray([(x, z, k) for k in reversed(ys)])
    else:
        # around: ogni cella con un lato orizzontale scoperto (fasce, bordi, strisce).
        exposed = [
            (x, z, k) for (x, z, k) in cells
            if decal.x0 <= x < decal.x1 and decal.z0 <= z < decal.z1 and decal.y0 <= k < decal.y1
            and _mask("stripes" if decal.pattern == "stripes" else "fill", 0, k - decal.y0, 1, h)
            and any((x + dx, z + dz, k) not in cells for dx, dz in ((1, 0), (-1, 0), (0, 1), (0, -1)))
        ]
        for cell in exposed:
            touch(cell)
