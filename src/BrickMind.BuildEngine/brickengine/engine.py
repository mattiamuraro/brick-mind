"""Orchestrazione: scena -> voxel -> pezzi -> verifica incastri -> passi -> LDraw."""

from __future__ import annotations

import logging
import time
from typing import Literal

from pydantic import Field

from .catalog import Catalog
from .instructions import plan_steps
from .ldraw import to_ldraw
from .legolize import Placement, Stock, legolize
from .model import MAX_HEIGHT, MAX_SIZE
from .scene import ApiModel, Problem, Scene, scaled_scene, voxelize


class InventoryItem(ApiModel):
    part_num: str
    color: str
    quantity: int = Field(ge=0)


class BuildRequest(ApiModel):
    title: str = "BrickMind"
    scene: Scene
    # Se presente il modello usa solo questi pezzi (vincolo "solo i miei pezzi").
    inventory: list[InventoryItem] | None = None
    # strict: restituisce i problemi da correggere; repair: corregge da solo rimuovendo ciò che non regge.
    mode: Literal["strict", "repair"] = "strict"
    seed: int = 0


class ProblemModel(ApiModel):
    code: str
    message: str
    details: dict = Field(default_factory=dict)


class PartLine(ApiModel):
    part_num: str
    name: str
    color_id: int
    color_name: str
    color_rgb: str
    quantity: int


class PlacementModel(ApiModel):
    part_num: str
    color_id: int
    color_rgb: str
    x: int
    y: int
    z: int
    size_x: int
    size_z: int
    height: int
    rotated: bool
    layer: int
    step: int
    # box | slope | corner | ridge, con l'orientamento (vedi shapes.py): servono al disegno delle tegole.
    shape: str = "box"
    facing: str | None = None


class StepModel(ApiModel):
    number: int
    kind: str
    layer: int
    parts: list[PartLine]


class Stats(ApiModel):
    part_count: int
    unique_part_count: int
    layer_count: int
    width: int
    depth: int
    height_plates: int


class BuildModel(ApiModel):
    parts: list[PartLine]
    placements: list[PlacementModel]
    steps: list[StepModel]
    stats: Stats
    ldraw: str


class BuildResponse(ApiModel):
    status: Literal["ok", "invalid"]
    issues: list[ProblemModel]
    warnings: list[ProblemModel]
    build: BuildModel | None = None
    catalog_source: str


def _problems(items: list[Problem]) -> list[ProblemModel]:
    return [ProblemModel(code=p.code, message=p.message, details=p.details) for p in items]


def _stock(items: list[InventoryItem], catalog: Catalog) -> tuple[Stock, int]:
    """Inventario -> scorte dei soli pezzi della libreria del motore; conta le righe ignorate."""
    quantities: dict[tuple[str, int], int] = {}
    ignored = 0
    for item in items:
        part = catalog.part(item.part_num.strip())
        color = catalog.resolve_color(item.color)
        if part is None or color is None or color.id not in part.colors:
            ignored += 1
            continue
        key = (part.part_num, color.id)
        quantities[key] = quantities.get(key, 0) + item.quantity
    return Stock(quantities), ignored


def _part_lines(placements: list[Placement], catalog: Catalog) -> list[PartLine]:
    counts: dict[tuple[str, int], int] = {}
    for p in placements:
        counts[(p.part.part_num, p.color_id)] = counts.get((p.part.part_num, p.color_id), 0) + 1
    lines = []
    for (part_num, color_id), quantity in counts.items():
        part, color = catalog.part(part_num), catalog.color(color_id)
        lines.append(PartLine(part_num=part_num, name=part.name, color_id=color_id, color_name=color.name,
                              color_rgb=color.rgb, quantity=quantity))
    return sorted(lines, key=lambda l: (-l.quantity, l.part_num, l.color_name))


MAX_FIT_ATTEMPTS = 4

logger = logging.getLogger("brickengine")


def _fit(scene: Scene, catalog: Catalog):
    """Voxel della scena; se è solo troppo grande la rimpicciolisce in proporzione finché sta nei limiti."""
    grid, issues, warnings = voxelize(scene, catalog)
    factor = 1.0
    for _ in range(MAX_FIT_ATTEMPTS):
        if grid is not None or [i.code for i in issues] != ["too_large"]:
            break
        size = issues[0].details
        factor *= min(MAX_SIZE / size["width"], MAX_SIZE / size["depth"], MAX_HEIGHT / size["height"]) * 0.97
        grid, issues, more = voxelize(scaled_scene(scene, factor), catalog)
        warnings = more
    if grid is not None and factor < 1:
        warnings.append(Problem(
            "scaled_down",
            f"The model was too large and was scaled down to {round(factor * 100)}% to fit "
            f"{MAX_SIZE} x {MAX_SIZE} studs and {MAX_HEIGHT} bricks.",
            {"factor": round(factor, 3)},
        ))
    return grid, issues, warnings


def build(request: BuildRequest, catalog: Catalog) -> BuildResponse:
    started = time.perf_counter()
    response = _build(request, catalog)
    issues = ", ".join(i.code for i in response.issues) or "-"
    warnings = "; ".join(w.message for w in response.warnings) or "-"
    parts = response.build.stats.part_count if response.build else 0
    log = logger.info if response.status == "ok" else logger.warning
    log("build %s \"%s\" (%s): %d parts, %d components, issues: %s, corrections/warnings: %s, %.0f ms",
        response.status, request.title, request.mode, parts, len(request.scene.components), issues, warnings,
        (time.perf_counter() - started) * 1000)
    return response


def _build(request: BuildRequest, catalog: Catalog) -> BuildResponse:
    strict = request.mode == "strict"
    # In modalità repair un modello troppo grande è rimpicciolito; in strict il problema va al progettista.
    grid, issues, warnings = voxelize(request.scene, catalog) if strict else _fit(request.scene, catalog)

    base_color = None
    if request.scene.base_color:
        base_color = catalog.resolve_color(request.scene.base_color)
        if base_color is None:
            warnings.append(Problem("unknown_base_color",
                                    f"Unknown base color \"{request.scene.base_color}\": the default is used."))

    if grid is None:
        return BuildResponse(status="invalid", issues=_problems(issues), warnings=_problems(warnings),
                             catalog_source=catalog.source)

    stock = None
    if request.inventory is not None:
        stock, ignored = _stock(request.inventory, catalog)
        if ignored:
            warnings.append(Problem(
                "inventory_ignored",
                f"{ignored} owned part types are not standard bricks or plates and are not used by the generator.",
                {"count": ignored},
            ))

    result = legolize(grid, catalog, base=request.scene.base, base_color=base_color, stock=stock,
                      strict=strict, seed=request.seed)
    warnings.extend(result.warnings)
    if result.issues or not result.placements:
        problems = result.issues or [Problem("empty_model", "No part could be placed.")]
        return BuildResponse(status="invalid", issues=_problems(problems), warnings=_problems(warnings),
                             catalog_source=catalog.source)

    placements = result.placements
    steps = plan_steps(placements)
    step_of = {i: s.number for s in steps for i in s.placements}

    model = BuildModel(
        parts=_part_lines(placements, catalog),
        placements=[
            PlacementModel(part_num=p.part.part_num, color_id=p.color_id, color_rgb=catalog.color(p.color_id).rgb,
                           x=p.x, y=p.y, z=p.z, size_x=p.size_x, size_z=p.size_z, height=p.height,
                           rotated=p.rotated, layer=p.layer, step=step_of[i], shape=p.shape, facing=p.facing)
            for i, p in enumerate(placements)
        ],
        steps=[
            StepModel(number=s.number, kind=s.kind, layer=s.layer,
                      parts=_part_lines([placements[i] for i in s.placements], catalog))
            for s in steps
        ],
        stats=Stats(
            part_count=len(placements),
            unique_part_count=len({(p.part.part_num, p.color_id) for p in placements}),
            layer_count=len({p.layer for p in placements if p.layer >= 0}),
            width=result.width,
            depth=result.depth,
            height_plates=max(p.y + p.height for p in placements),
        ),
        ldraw=to_ldraw(request.title, placements, steps, catalog),
    )
    return BuildResponse(status="ok", issues=[], warnings=_problems(warnings), build=model,
                         catalog_source=catalog.source)
