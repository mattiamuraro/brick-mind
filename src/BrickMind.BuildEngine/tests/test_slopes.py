from collections import Counter

from brickengine.legolize import Stock, connections, legolize
from brickengine.scene import Scene, voxelize

from .conftest import HOUSE, box


def build(catalog, scene, **options):
    grid, issues, _ = voxelize(Scene.model_validate(scene), catalog)
    assert not issues
    result = legolize(grid, catalog, **options)
    assert not result.issues, result.issues
    return result.placements


def test_gable_roof_is_covered_by_slopes_and_closed_by_ridges(catalog):
    placements = build(catalog, HOUSE)
    roof = [p for p in placements if p.color_id == catalog.resolve_color("Dark Red").id]
    shapes = Counter(p.shape for p in roof)
    assert shapes["slope"] > 0 and shapes["ridge"] > 0
    # Le falde scendono solo verso i lati lunghi (il colmo corre lungo X): le testate restano verticali.
    assert {p.facing for p in roof if p.shape == "slope"} == {"-z", "+z"}
    assert {p.facing for p in roof if p.shape == "ridge"} == {"x"}
    # Tutte le celle scoperte del tetto sono inclinate: niente stud a vista sulle falde.
    occupied = {(x, z, p.layer) for p in placements if p.layer >= 0 for x, z in p.cells()}
    for p in roof:
        for (x, z), cell in p.cell_shapes().items():
            if (x, z, p.layer + 1) not in occupied:
                assert not cell.stud, f"stud scoperto sul tetto in {(x, z, p.layer)} ({p.part.part_num})"


def test_slope_parts_exist_in_their_color(catalog):
    for p in build(catalog, HOUSE):
        assert p.color_id in p.part.colors


def test_nothing_rests_on_inclined_cells_and_everything_interlocks(catalog):
    placements = build(catalog, HOUSE)
    inclined = {(x, z, p.y + p.height) for p in placements for (x, z), c in p.cell_shapes().items() if not c.stud}
    for p in placements:
        for x, z in p.cells():
            assert (x, z, p.y) not in inclined
    links = connections(placements)
    seen, todo = {0}, [0]
    while todo:
        for n in links[todo.pop()] - seen:
            seen.add(n)
            todo.append(n)
    assert len(seen) == len(placements)


def test_pyramid_uses_convex_corners(catalog):
    placements = build(catalog, {"shapes": [{"type": "pyramid", "x": 0, "y": 0, "z": 0, "width": 10, "depth": 10,
                                             "height": 5, "color": "Tan"}]})
    corners = [p for p in placements if p.shape == "corner"]
    assert {p.facing for p in corners} == {"+x+z", "+x-z", "-x+z", "-x-z"}


def test_slopes_can_be_disabled_and_boxes_stay_flat(catalog):
    stepped = build(catalog, {**HOUSE, "shapes": [*HOUSE["shapes"][:-1], {**HOUSE["shapes"][-1], "slopes": False}]})
    assert {p.shape for p in stepped} == {"box"}
    flat = build(catalog, {"shapes": [box(0, 0, 0, 6, 6, 3)]})
    assert {p.shape for p in flat} == {"box"}


def test_without_owned_slopes_the_roof_is_stepped(catalog):
    red = catalog.resolve_color("Red").id
    scene = {"shapes": [{"type": "roof", "x": 0, "y": 0, "z": 0, "width": 4, "depth": 4, "height": 2, "axis": "x",
                         "color": "Red"}], "base": False}
    bricks_only = build(catalog, scene, stock=Stock({("3001", red): 10, ("3003", red): 10, ("3004", red): 10}))
    assert {p.shape for p in bricks_only} == {"box"}
    with_slopes = build(catalog, scene, stock=Stock({("3037", red): 2, ("3043", red): 2, ("3001", red): 10}))
    assert {p.part.part_num for p in with_slopes} >= {"3037", "3043"}
