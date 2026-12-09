"""API HTTP del motore di costruzione."""

from __future__ import annotations

import logging
import sys
from typing import Literal

from fastapi import FastAPI, Response
from fastapi.responses import JSONResponse
from pydantic import Field

from .catalog import default_catalog
from .engine import BuildRequest, BuildResponse, build
from .render import RenderBox, render_svg
from .scene import ApiModel

app = FastAPI(title="BrickMind Build Engine", version="1.0.0")

# Una riga per costruzione (esito, pezzi, correzioni, durata) accanto ai log di accesso di uvicorn.
_log = logging.getLogger("brickengine")
if not _log.handlers:
    _handler = logging.StreamHandler(sys.stderr)
    _handler.setFormatter(logging.Formatter("%(levelname)s:     %(name)s - %(message)s"))
    _log.addHandler(_handler)
    _log.setLevel(logging.INFO)
    _log.propagate = False


class RenderPlacement(ApiModel):
    x: int
    y: int
    z: int
    size_x: int = Field(ge=1, le=64)
    size_z: int = Field(ge=1, le=64)
    height: int = Field(ge=1, le=12)
    color_rgb: str = Field(pattern=r"^[0-9A-Fa-f]{6}$")
    step: int = 0
    shape: Literal["box", "slope", "corner", "ridge"] = "box"
    facing: str | None = Field(default=None, pattern=r"^([+-][xz]){1,2}$|^[xz]$")


class RenderRequest(ApiModel):
    title: str = "Modello"
    placements: list[RenderPlacement] = Field(max_length=20000)
    # Passo da evidenziare: i precedenti sono attenuati, i successivi nascosti. Assente = modello finito.
    step: int | None = None


class CatalogColor(ApiModel):
    id: int
    name: str
    rgb: str


class CatalogResponse(ApiModel):
    source: str
    colors: list[CatalogColor]
    parts: list[str]


@app.get("/health")
def health() -> dict[str, str]:
    default_catalog()
    return {"status": "healthy"}


@app.get("/v1/catalog", response_model=CatalogResponse, response_model_by_alias=True)
def catalog() -> CatalogResponse:
    c = default_catalog()
    return CatalogResponse(
        source=c.source,
        colors=[CatalogColor(id=x.id, name=x.name, rgb=x.rgb) for x in c.buildable_colors()],
        parts=[p.part_num for p in c.parts],
    )


@app.post("/v1/builds", response_model=BuildResponse, response_model_by_alias=True)
def create_build(request: BuildRequest) -> BuildResponse:
    return build(request, default_catalog())


@app.post("/v1/render", response_class=Response)
def render(request: RenderRequest) -> Response:
    boxes = []
    for p in request.placements:
        if request.step is not None and p.step > request.step:
            continue
        state = "done" if request.step is None else ("current" if p.step == request.step else "faded")
        boxes.append(RenderBox(p.x, p.y, p.z, p.size_x, p.size_z, p.height, p.color_rgb.upper(), state,
                               p.shape, p.facing))
    return Response(render_svg(boxes, request.title), media_type="image/svg+xml")


@app.post("/v1/preview", response_class=Response)
def preview(request: BuildRequest) -> Response:
    """Anteprima di una scena (anche abbozzata): costruita in modalità repair e disegnata come modello finito.

    Serve a mostrare all'utente il risultato atteso mentre l'idea prende forma. 422 se non c'è nulla
    di costruibile.
    """
    result = build(request.model_copy(update={"mode": "repair"}), default_catalog())
    if result.build is None:
        return JSONResponse(status_code=422, content={
            "status": "invalid",
            "issues": [i.model_dump(by_alias=True) for i in result.issues],
        })
    boxes = [RenderBox(p.x, p.y, p.z, p.size_x, p.size_z, p.height, p.color_rgb.upper(), "done", p.shape, p.facing)
             for p in result.build.placements]
    return Response(render_svg(boxes, request.title), media_type="image/svg+xml")
