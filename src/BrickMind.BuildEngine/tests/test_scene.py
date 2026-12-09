from brickengine.scene import Scene, voxelize

from .conftest import box


def grid_of(catalog, *shapes, **scene):
    grid, issues, warnings = voxelize(Scene.model_validate({"shapes": list(shapes), **scene}), catalog)
    return grid, issues, warnings


def test_box_fills_every_cell_and_is_shifted_to_origin(catalog):
    grid, issues, _ = grid_of(catalog, box(5, 2, -3, 4, 2, 3))
    assert not issues
    assert (grid.width, grid.depth, grid.height) == (4, 2, 3)
    assert len(grid.cells) == 24
    assert set(grid.cells.values()) == {catalog.resolve_color("Red").id}


def test_later_shapes_recolor_and_carve(catalog):
    grid, issues, _ = grid_of(catalog, box(0, 0, 0, 4, 4, 2), box(0, 1, 0, 4, 4, 1, "Blue"),
                              box(1, 0, 1, 2, 2, 2, carve=True))
    assert not issues
    assert len(grid.cells) == 32 - 8
    assert grid.cells[(0, 0, 1)] == catalog.resolve_color("Blue").id
    assert (1, 1, 0) not in grid.cells


def test_cylinder_and_sphere_are_round(catalog):
    grid, _, _ = grid_of(catalog, {"type": "cylinder", "x": 0, "y": 0, "z": 0, "radius": 4, "height": 1,
                                   "color": "Yellow"})
    assert (grid.width, grid.depth) == (8, 8)
    assert 40 < len(grid.cells) < 64  # più del 60% del quadrato, meno del quadrato pieno
    sphere, _, _ = grid_of(catalog, {"type": "sphere", "x": 0, "y": 0, "z": 0, "radius": 3, "color": "Blue"})
    assert sphere.height < sphere.width  # i mattoncini sono più alti che larghi


def test_roof_narrows_only_across_the_ridge(catalog):
    grid, _, _ = grid_of(catalog, {"type": "roof", "x": 0, "y": 0, "z": 0, "width": 10, "depth": 8, "height": 4,
                                   "axis": "x", "color": "Dark Red"})
    widths = [len({z for (x, z, k) in grid.cells if k == level}) for level in range(grid.height)]
    lengths = [len({x for (x, z, k) in grid.cells if k == level}) for level in range(grid.height)]
    assert widths == sorted(widths, reverse=True) and widths[0] > widths[-1]
    assert set(lengths) == {10}


def test_invalid_shapes_and_unknown_colors_are_reported(catalog):
    _, issues, _ = grid_of(catalog, {"type": "box", "x": 0, "y": 0, "z": 0, "width": 2, "color": "Red"},
                           box(0, 0, 0, 2, 2, 1, "Rainbow"))
    assert [i.code for i in issues] == ["invalid_shape", "unknown_color"]
    assert "depth" in issues[0].message and "height" in issues[0].message


def test_empty_and_too_large(catalog):
    _, issues, _ = grid_of(catalog)
    assert issues[0].code == "empty_scene"
    _, issues, _ = grid_of(catalog, box(0, 0, 0, 2, 2, 1), box(0, 0, 0, 2, 2, 1, carve=True))
    assert issues[0].code == "empty_scene"
    _, issues, _ = grid_of(catalog, box(0, 0, 0, 40, 2, 1))
    assert issues[0].code == "too_large"
