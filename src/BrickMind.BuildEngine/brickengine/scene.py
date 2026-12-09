"""Scena descritta dall'LLM (solidi semplici) e sua conversione in voxel.

Unità: X e Z in bottoncini, Y in mattoncini (1 mattoncino = 3 piastre = 1,2 bottoncini di altezza reale).
Ogni voxel è una cella di 1 x 1 bottoncini alta un mattoncino; i solidi sono applicati in ordine
(i successivi ricolorano i precedenti, quelli con ``carve`` scavano).
"""

from __future__ import annotations

import math
from dataclasses import dataclass, field
from typing import Literal

from pydantic import Field, field_validator

from .catalog import Catalog
from .components import Component, Decal, apply_decal, decal_colors, expand_components
from .model import (BRICK_HEIGHT_IN_STUDS, MAX_HEIGHT, MAX_SHAPES, MAX_SIZE, SLOPED_BY_DEFAULT, ApiModel,
                    Problem, Shape, ShapeType)

class Scene(ApiModel):
    """Solidi con coordinate assolute (``shapes``) e/o componenti collegati (``components``, vedi components.py).
    I componenti sono applicati dopo i solidi."""

    shapes: list[Shape] = Field(default_factory=list)
    components: list[Component] = Field(default_factory=list)
    base: bool = True
    base_color: str | None = None

    @field_validator("shapes", "components", mode="before")
    @classmethod
    def _none_is_empty(cls, value: object) -> object:
        return [] if value is None else value


@dataclass
class VoxelGrid:
    """Voxel occupati: (x, z, livello) -> id colore. Coordinate già traslate a partire da 0.
    ``sloped``: celle dove i gradini possono diventare tegole."""

    cells: dict[tuple[int, int, int], int]
    width: int
    depth: int
    height: int
    sloped: frozenset[tuple[int, int, int]] = frozenset()

    def without(self, removed: set[tuple[int, int, int]]) -> VoxelGrid:
        return VoxelGrid({c: v for c, v in self.cells.items() if c not in removed}, self.width, self.depth,
                         self.height, frozenset(self.sloped - removed))

    def layer(self, k: int) -> dict[tuple[int, int], int]:
        return {(x, z): c for (x, z, kk), c in self.cells.items() if kk == k}

    def layers(self) -> list[int]:
        return sorted({k for (_, _, k) in self.cells})


def _required(shape: Shape, *names: str) -> list[str]:
    return [n for n in names if getattr(shape, n) is None or getattr(shape, n) <= 0]


def _bounds(shape: Shape) -> tuple[float, float, float, float, float, float]:
    """Ingombro (x0, x1, y0, y1, z0, z1) del solido nelle unità della scena."""
    if shape.type == "cylinder":
        r = shape.radius or 0
        return shape.x - r, shape.x + r, shape.y, shape.y + (shape.height or 0), shape.z - r, shape.z + r
    if shape.type == "sphere":
        r = shape.radius or 0
        ry = r / BRICK_HEIGHT_IN_STUDS
        return shape.x - r, shape.x + r, shape.y - ry, shape.y + ry, shape.z - r, shape.z + r
    return (
        shape.x, shape.x + (shape.width or 0),
        shape.y, shape.y + (shape.height or 0),
        shape.z, shape.z + (shape.depth or 0),
    )


def _contains(shape: Shape, px: float, py: float, pz: float) -> bool:
    """Il centro di un voxel (px, py, pz) è dentro il solido?"""
    x0, x1, y0, y1, z0, z1 = _bounds(shape)
    if shape.type == "box":
        return x0 <= px <= x1 and y0 <= py <= y1 and z0 <= pz <= z1
    if shape.type == "cylinder":
        return y0 <= py <= y1 and (px - shape.x) ** 2 + (pz - shape.z) ** 2 <= (shape.radius or 0) ** 2
    if shape.type == "sphere":
        dy = (py - shape.y) * BRICK_HEIGHT_IN_STUDS
        return (px - shape.x) ** 2 + dy ** 2 + (pz - shape.z) ** 2 <= (shape.radius or 0) ** 2
    if not (y0 <= py <= y1 and x0 <= px <= x1 and z0 <= pz <= z1):
        return False
    # pyramid / roof: la sezione si restringe linearmente con l'altezza.
    t = (py - y0) / (y1 - y0)
    shrink = 1 - t
    cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
    half_x, half_z = (x1 - x0) / 2, (z1 - z0) / 2
    inside_x = abs(px - cx) <= half_x * shrink + 1e-9
    inside_z = abs(pz - cz) <= half_z * shrink + 1e-9
    if shape.type == "pyramid":
        return inside_x and inside_z
    # roof: il colmo corre lungo "axis", quindi si restringe solo l'altro asse.
    return inside_z if (shape.axis or "x") == "x" else inside_x


def _resolve_color(name: str | None, label: str, catalog: Catalog, issues: list[Problem],
                   warnings: list[Problem]) -> int | None:
    color = catalog.resolve_color(name)
    if color is None:
        issues.append(Problem(
            "unknown_color",
            f"{label}: unknown color \"{name}\". Use a Rebrickable color name such as "
            "Red, White, Black, Light Bluish Gray, Dark Bluish Gray, Tan, Reddish Brown, Blue, Yellow, Green.",
            {"color": name},
        ))
        return None
    if not catalog.is_buildable(color.id):
        replacement = catalog.nearest(color.rgb, catalog.buildable_colors())
        warnings.append(Problem(
            "color_substituted",
            f"{color.name} bricks do not exist: replaced with {replacement.name}.",
            {"from": color.name, "to": replacement.name, "count": None},
        ))
        color = replacement
    return color.id


def voxelize(scene: Scene, catalog: Catalog) -> tuple[VoxelGrid | None, list[Problem], list[Problem]]:
    """Restituisce griglia, problemi bloccanti (da correggere nella scena) e avvisi."""
    issues: list[Problem] = []
    warnings: list[Problem] = []

    if not scene.shapes and not scene.components:
        return None, [Problem("empty_scene", "The scene has no shapes.")], warnings
    if len(scene.shapes) + len(scene.components) > MAX_SHAPES:
        issues.append(Problem("too_many_shapes", f"Use at most {MAX_SHAPES} shapes and components."))
        return None, issues, warnings

    operations: list[tuple[str, Shape | Decal]] = []
    for index, shape in enumerate(scene.shapes):
        missing = {
            "box": _required(shape, "width", "depth", "height"),
            "pyramid": _required(shape, "width", "depth", "height"),
            "roof": _required(shape, "width", "depth", "height"),
            "cylinder": _required(shape, "radius", "height"),
            "sphere": _required(shape, "radius"),
        }[shape.type]
        if missing:
            issues.append(Problem(
                "invalid_shape",
                f"Shape #{index} ({shape.type}) needs positive values for: {', '.join(missing)}.",
                {"shape": index},
            ))
            continue
        operations.append((f"Shape #{index}", shape))

    expanded, component_issues = expand_components(scene.components)
    issues.extend(component_issues)
    operations.extend((f"Component {label}", op) for label, op in expanded)

    colors: list[int | None] = []
    # Decorazioni con disegno: id colore di ogni carattere.
    pixel_colors: list[dict[str, int | None] | None] = []
    resolved: dict[str | None, int | None] = {}

    def resolve(name: str | None, label: str) -> int | None:
        if name not in resolved:
            resolved[name] = _resolve_color(name, label, catalog, issues, warnings)
        return resolved[name]

    for label, op in operations:
        if isinstance(op, Decal) and op.pixels is not None and not op.carve:
            pixel_colors.append({char: None if name is None else resolve(name, label)
                                 for char, name in decal_colors(op).items()})
        else:
            pixel_colors.append(None)
        if op.carve or (isinstance(op, Decal) and op.color is None):
            colors.append(None)
            continue
        colors.append(resolve(op.color, label))

    if issues:
        return None, issues, warnings

    cells: dict[tuple[int, int, int], int] = {}
    sloped: set[tuple[int, int, int]] = set()
    for (_, shape), color_id, by_char in zip(operations, colors, pixel_colors):
        if isinstance(shape, Decal):
            apply_decal(cells, sloped, shape, color_id, by_char)
            continue
        x0, x1, y0, y1, z0, z1 = _bounds(shape)
        for ix in range(math.floor(x0), math.ceil(x1)):
            for iz in range(math.floor(z0), math.ceil(z1)):
                for k in range(math.floor(y0), math.ceil(y1)):
                    if not _contains(shape, ix + 0.5, k + 0.5, iz + 0.5):
                        continue
                    if shape.carve:
                        cells.pop((ix, iz, k), None)
                        sloped.discard((ix, iz, k))
                    else:
                        cells[(ix, iz, k)] = color_id  # type: ignore[assignment]
                        if shape.uses_slopes:
                            sloped.add((ix, iz, k))
                        else:
                            sloped.discard((ix, iz, k))

    if not cells:
        return None, [Problem("empty_scene", "The shapes do not produce any brick (too small or carved away).")], warnings

    min_x = min(x for x, _, _ in cells)
    min_z = min(z for _, z, _ in cells)
    min_k = min(k for _, _, k in cells)
    shifted = {(x - min_x, z - min_z, k - min_k): c for (x, z, k), c in cells.items()}
    shifted_sloped = frozenset((x - min_x, z - min_z, k - min_k) for (x, z, k) in sloped if (x, z, k) in cells)
    width = max(x for x, _, _ in shifted) + 1
    depth = max(z for _, z, _ in shifted) + 1
    height = max(k for _, _, k in shifted) + 1

    if width > MAX_SIZE or depth > MAX_SIZE or height > MAX_HEIGHT:
        return None, [Problem(
            "too_large",
            f"The model is {width} x {depth} studs and {height} bricks tall: the limit is "
            f"{MAX_SIZE} x {MAX_SIZE} studs and {MAX_HEIGHT} bricks.",
            {"width": width, "depth": depth, "height": height},
        )], warnings

    return VoxelGrid(shifted, width, depth, height, shifted_sloped), issues, warnings


def _scaled_size(value: float | None, factor: float) -> float | None:
    return None if value is None else max(1.0, value * factor)


def _scaled(value: float | None, factor: float) -> float | None:
    return None if value is None else value * factor


def scaled_scene(scene: Scene, factor: float) -> Scene:
    """La stessa scena rimpicciolita in proporzione (dimensioni, posizioni e spostamenti); i disegni a griglia
    restano com'erano. Serve a far stare nei limiti un modello appena troppo grande."""
    shapes = [shape.model_copy(update={
        "x": shape.x * factor, "y": shape.y * factor, "z": shape.z * factor,
        "width": _scaled_size(shape.width, factor), "depth": _scaled_size(shape.depth, factor),
        "height": _scaled_size(shape.height, factor), "radius": _scaled_size(shape.radius, factor),
    }) for shape in scene.shapes]
    components = []
    for c in scene.components:
        update = {
            "x": c.x * factor, "y": c.y * factor, "z": c.z * factor, "offset": c.offset * factor,
            "elevation": _scaled(c.elevation, factor), "repeat_gap": _scaled(c.repeat_gap, factor),
        }
        if c.type != "profile":  # le sagome hanno la misura del disegno
            update |= {"width": _scaled_size(c.width, factor), "depth": _scaled_size(c.depth, factor),
                       "height": _scaled_size(c.height, factor), "radius": _scaled_size(c.radius, factor)}
        if c.attach is not None:
            update["attach"] = c.attach.model_copy(update={
                "dx": c.attach.dx * factor, "dy": c.attach.dy * factor, "dz": c.attach.dz * factor})
        components.append(c.model_copy(update=update))
    return scene.model_copy(update={"shapes": shapes, "components": components})

