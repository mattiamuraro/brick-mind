from brickengine.legolize import Stock, connections, legolize
from brickengine.scene import Scene, voxelize

from .conftest import HOUSE, box


def grid(catalog, scene):
    g, issues, _ = voxelize(Scene.model_validate(scene), catalog)
    assert not issues
    return g


def covered_cells(placements, base=True):
    cells = {}
    for p in placements:
        if p.layer < 0:
            continue
        for x, z in p.cells():
            key = (x, z, p.layer)
            assert key not in cells, f"sovrapposizione in {key}"
            cells[key] = p.color_id
    return cells


def single_structure(placements):
    links = connections(placements)
    seen, todo = {0}, [0]
    while todo:
        for n in links[todo.pop()]:
            if n not in seen:
                seen.add(n)
                todo.append(n)
    return len(seen) == len(placements)


def test_every_cell_is_covered_exactly_once_with_real_part_color_combinations(catalog):
    g = grid(catalog, HOUSE)
    result = legolize(g, catalog)
    assert not result.issues
    bricks = [p for p in result.placements if p.layer >= 0]
    base = result.placements[0]
    ox, oz = (base.size_x - g.width) // 2, (base.size_z - g.depth) // 2
    shifted = {(x + ox, z + oz, k): c for (x, z, k), c in g.cells.items()}
    assert covered_cells(bricks) == shifted
    for p in result.placements:
        assert p.color_id in p.part.colors, f"{p.part.part_num} non esiste nel colore {p.color_id}"


def test_whole_model_is_one_interlocked_structure_on_the_base(catalog):
    result = legolize(grid(catalog, HOUSE), catalog)
    base = result.placements[0]
    assert base.layer == -1 and base.part.kind in ("plate", "baseplate")
    assert single_structure(result.placements)


def test_prefers_large_parts_and_staggers_joints(catalog):
    # Muro pieno 8 x 1, alto 4: con giunti sfalsati non serve nessun 1 x 1.
    result = legolize(grid(catalog, {"shapes": [box(0, 0, 0, 8, 2, 4)]}), catalog)
    bricks = [p for p in result.placements if p.layer >= 0]
    assert len(bricks) <= 4 * 3
    assert single_structure(result.placements)


def test_smallest_base_covering_the_model_is_used(catalog):
    result = legolize(grid(catalog, {"shapes": [box(0, 0, 0, 4, 4, 1)]}), catalog)
    assert result.placements[0].part.part_num == "3031"  # piastra 4 x 4
    result = legolize(grid(catalog, {"shapes": [box(0, 0, 0, 20, 4, 1)]}), catalog)
    assert result.placements[0].part.part_num == "3857"  # base 16 x 32


def test_floating_parts_are_reported_in_strict_mode_and_removed_in_repair_mode(catalog):
    scene = {"shapes": [box(0, 0, 0, 4, 4, 2), box(10, 5, 0, 2, 2, 1, "Blue")]}
    strict = legolize(grid(catalog, scene), catalog)
    assert [i.code for i in strict.issues] == ["floating_region"]
    assert strict.issues[0].details["cells"] == 4
    repaired = legolize(grid(catalog, scene), catalog, strict=False)
    assert not repaired.issues
    assert "floating_removed" in [w.code for w in repaired.warnings]
    assert single_structure(repaired.placements)


def test_after_repairs_the_base_fits_and_centers_the_remaining_model(catalog):
    scene = {"shapes": [box(0, 0, 0, 4, 4, 2), box(20, 5, 0, 2, 2, 1, "Blue")]}
    repaired = legolize(grid(catalog, scene), catalog, strict=False)
    base, bricks = repaired.placements[0], repaired.placements[1:]
    assert (base.size_x, base.size_z) == (4, 4)  # non più la base 16 x 32 dell'ingombro originale
    assert min(p.x for p in bricks) == 0 and max(p.x + p.size_x for p in bricks) == 4
    assert (repaired.width, repaired.depth) == (4, 4)


def test_cells_touching_only_other_colors_sideways_are_floating(catalog):
    # Una colonna blu appoggiata di lato a un muro rosso, sospesa sopra la base: niente la regge.
    scene = {"shapes": [box(0, 0, 0, 4, 1, 4), box(0, 2, 1, 1, 1, 2, "Blue")]}
    result = legolize(grid(catalog, scene), catalog)
    assert [i.code for i in result.issues] == ["floating_region"]


def test_thin_horizontal_span_cannot_be_held_together(catalog):
    # Mensola spessa un mattoncino, lunga 20: i pezzi affiancati non sono incastrati tra loro.
    scene = {"shapes": [box(0, 0, 0, 2, 2, 3), box(0, 3, 0, 20, 1, 1)], "base": False}
    strict = legolize(grid(catalog, scene), catalog)
    assert [i.code for i in strict.issues] == ["weak_connection"]
    repaired = legolize(grid(catalog, scene), catalog, strict=False)
    assert "detached_removed" in [w.code for w in repaired.warnings]
    assert single_structure(repaired.placements)


def test_owned_parts_limit_the_model(catalog):
    red = catalog.resolve_color("Red").id
    white = catalog.resolve_color("White").id
    scene = {"shapes": [box(0, 0, 0, 4, 2, 2)]}
    # Bastano quattro 2 x 4 rossi e una piastra 4 x 4.
    enough = Stock({("3001", red): 4, ("3031", 2): 1})
    result = legolize(grid(catalog, scene), catalog, stock=enough)
    assert not result.issues
    assert sorted(p.part.part_num for p in result.placements) == ["3001", "3001", "3031"]

    # Un solo 2 x 4 rosso: in modalità rigorosa si chiede di cambiare progetto...
    short = Stock({("3001", red): 1, ("3031", 2): 1})
    strict = legolize(grid(catalog, scene), catalog, stock=short)
    assert [i.code for i in strict.issues] == ["insufficient_parts"]

    # ...ma se ci sono pezzi di altri colori si usano quelli, segnalandolo.
    mixed = Stock({("3001", red): 1, ("3001", white): 1, ("3031", 2): 1})
    substituted = legolize(grid(catalog, scene), catalog, stock=mixed)
    assert not substituted.issues
    assert "color_substituted" in [w.code for w in substituted.warnings]
    assert {p.color_id for p in substituted.placements if p.layer >= 0} == {red, white}


def test_without_owned_base_the_model_is_built_without_it(catalog):
    red = catalog.resolve_color("Red").id
    result = legolize(grid(catalog, {"shapes": [box(0, 0, 0, 4, 2, 1)]}), catalog, stock=Stock({("3001", red): 2}))
    assert "base_unavailable" in [w.code for w in result.warnings]
    assert all(p.layer >= 0 for p in result.placements)
