from brickengine.shapes import CellShape, cell_shapes

FULL = CellShape((0, 0), True)


def test_box_has_studs_everywhere():
    assert cell_shapes("box", None, 0, 0, 2, 1) == {(0, 0): FULL, (1, 0): FULL}


def test_slope_front_row_is_inclined_and_has_no_studs():
    shapes = cell_shapes("slope", "-z", 3, 5, 2, 2)
    assert shapes[(3, 5)] == shapes[(4, 5)] == CellShape((0, -1), False)
    assert shapes[(3, 6)] == shapes[(4, 6)] == FULL
    shapes = cell_shapes("slope", "+x", 0, 0, 2, 1)
    assert shapes == {(1, 0): CellShape((1, 0), False), (0, 0): FULL}


def test_corner_has_one_stud_opposite_the_low_corner():
    shapes = cell_shapes("corner", "+x-z", 0, 0, 2, 2)
    assert shapes[(1, 0)] == CellShape((1, -1), False)  # angolo esterno
    assert shapes[(1, 1)] == CellShape((1, 0), False)
    assert shapes[(0, 0)] == CellShape((0, -1), False)
    assert shapes[(0, 1)] == FULL


def test_ridge_slopes_on_both_sides_without_studs():
    assert cell_shapes("ridge", "x", 0, 0, 1, 2) == {(0, 0): CellShape((0, -1), False), (0, 1): CellShape((0, 1), False)}
    assert cell_shapes("ridge", "z", 0, 0, 2, 1) == {(0, 0): CellShape((-1, 0), False), (1, 0): CellShape((1, 0), False)}


def test_malformed_orientation_falls_back_to_a_full_box():
    assert set(cell_shapes("corner", "+x", 0, 0, 2, 2).values()) == {FULL}
    assert set(cell_shapes("slope", "up", 0, 0, 1, 2).values()) == {FULL}
