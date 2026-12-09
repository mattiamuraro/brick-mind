"""Modelli comuni della scena: solidi semplici e problemi segnalati al progettista."""

from __future__ import annotations

from dataclasses import dataclass, field
from typing import Literal

from pydantic import BaseModel, ConfigDict
from pydantic.alias_generators import to_camel

BRICK_HEIGHT_IN_STUDS = 1.2
MAX_SIZE = 32  # bottoncini, limite della base 32 x 32
MAX_HEIGHT = 40  # mattoncini
MAX_SHAPES = 300


class ApiModel(BaseModel):
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True)


ShapeType = Literal["box", "cylinder", "sphere", "pyramid", "roof"]
SLOPED_BY_DEFAULT = {"roof", "pyramid", "sphere"}


class Shape(ApiModel):
    """Solido della scena. Campi richiesti per tipo:

    - box: x, y, z (angolo minimo), width, depth, height
    - cylinder (verticale): x, z (centro), y (base), radius, height
    - sphere: x, y, z (centro), radius
    - pyramid: come box; si restringe verso l'alto su entrambi gli assi
    - roof (tetto a capanna): come box, con axis = direzione del colmo ("x" o "z")

    ``slopes``: i gradini del solido diventano tegole 45° (di default per roof, pyramid e sphere).
    """

    type: ShapeType
    x: float = 0
    y: float = 0
    z: float = 0
    width: float | None = None
    depth: float | None = None
    height: float | None = None
    radius: float | None = None
    axis: Literal["x", "z"] | None = None
    color: str | None = None
    carve: bool = False
    slopes: bool | None = None

    @property
    def uses_slopes(self) -> bool:
        return self.slopes if self.slopes is not None else self.type in SLOPED_BY_DEFAULT


@dataclass
class Problem:
    code: str
    message: str
    details: dict = field(default_factory=dict)
