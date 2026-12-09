"""Le posizioni LDraw devono far coincidere l'ingombro reale del pezzo con le celle del modello.

Ingombri locali ricavati dai file ufficiali della libreria LDraw (in LDU, origine come nel file):
3040b x -10..10, z -30..10; 3037 x -40..40, z -30..10; 3045 x -10..30, z -30..10;
3044c x -10..10, z -20..20; 3043 x -20..20, z -20..20; 3001 x -40..40, z -20..20.
"""

import pytest

from brickengine.catalog import default_catalog
from brickengine.ldraw import placement_transform
from brickengine.legolize import Placement

LOCAL = {
    "3040b": (-10, 10, -30, 10),
    "3037": (-40, 40, -30, 10),
    "3045": (-10, 30, -30, 10),
    "3044c": (-10, 10, -20, 20),
    "3043": (-20, 20, -20, 20),
    "3001": (-40, 40, -20, 20),
}


def world_footprint(placement):
    x, z, matrix = placement_transform(placement)
    a, _, c, _, _, _, g, _, i = (float(v) for v in matrix.split())
    x0, x1, z0, z1 = LOCAL[placement.part.part_num]
    points = [(x + a * lx + c * lz, z + g * lx + i * lz) for lx in (x0, x1) for lz in (z0, z1)]
    xs, zs = [p[0] for p in points], [p[1] for p in points]
    return min(xs), max(xs), min(zs), max(zs)


def expected(placement):
    return placement.x * 20, (placement.x + placement.size_x) * 20, placement.z * 20, (placement.z + placement.size_z) * 20


CASES = [
    ("3040b", "-z", 1, 2), ("3040b", "+z", 1, 2), ("3040b", "+x", 2, 1), ("3040b", "-x", 2, 1),
    ("3037", "-z", 4, 2), ("3037", "+z", 4, 2), ("3037", "+x", 2, 4), ("3037", "-x", 2, 4),
    ("3045", "+x-z", 2, 2), ("3045", "+x+z", 2, 2), ("3045", "-x-z", 2, 2), ("3045", "-x+z", 2, 2),
    ("3044c", "x", 1, 2), ("3044c", "z", 2, 1), ("3043", "x", 2, 2), ("3043", "z", 2, 2),
    ("3001", None, 4, 2), ("3001", None, 2, 4),
]


@pytest.mark.parametrize(("part_num", "facing", "size_x", "size_z"), CASES)
def test_footprint_matches_the_cells(part_num, facing, size_x, size_z):
    part = default_catalog().part(part_num)
    placement = Placement(part, 4, 3, 5, 1, size_x, size_z, 0, facing=facing)
    assert world_footprint(placement) == pytest.approx(expected(placement))


@pytest.mark.parametrize("facing", ["-z", "+z", "+x", "-x"])
def test_slope_studs_are_on_the_back_row(facing):
    # Nel file 3040b lo stud è all'origine: deve cadere al centro della cella con lo stud del modello.
    part = default_catalog().part("3040b")
    size_x, size_z = (1, 2) if facing[1] == "z" else (2, 1)
    placement = Placement(part, 4, 3, 5, 1, size_x, size_z, 0, facing=facing)
    x, z, _ = placement_transform(placement)
    (sx, sz), = placement.stud_cells()
    assert (x, z) == ((sx + 0.5) * 20, (sz + 0.5) * 20)


def test_corner_stud_is_at_the_origin():
    part = default_catalog().part("3045")
    for facing in ("+x-z", "+x+z", "-x-z", "-x+z"):
        placement = Placement(part, 4, 0, 0, 1, 2, 2, 0, facing=facing)
        x, z, _ = placement_transform(placement)
        (sx, sz), = placement.stud_cells()
        assert (x, z) == ((sx + 0.5) * 20, (sz + 0.5) * 20)
