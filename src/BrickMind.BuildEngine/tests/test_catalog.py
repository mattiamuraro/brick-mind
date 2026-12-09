def test_snapshot_contains_library_with_real_colors(catalog):
    brick = catalog.part("3001")
    assert brick is not None and (brick.width, brick.length, brick.height) == (2, 4, 3)
    red = catalog.resolve_color("Red")
    assert red.id in brick.colors
    assert catalog.part("3811").kind == "baseplate"
    assert all(p.colors for p in catalog.parts)


def test_resolves_rebrickable_names_lego_names_and_hex(catalog):
    assert catalog.resolve_color("light bluish grey").name == "Light Bluish Gray"
    assert catalog.resolve_color("Medium Stone Gray").name == "Light Bluish Gray"
    assert catalog.resolve_color("Bright Red").name == "Red"
    assert catalog.resolve_color("#C91A09").name == "Red"
    assert catalog.resolve_color("#FEFEFE").name == "White"
    assert catalog.resolve_color("Unicorn sparkle") is None
    assert catalog.resolve_color("") is None


def test_bricks_are_only_offered_in_existing_colors(catalog):
    for color in catalog.buildable_colors():
        for part in catalog.bricks(color.id):
            assert color.id in part.colors
    sizes = [p.area for p in catalog.bricks(catalog.resolve_color("Red").id)]
    assert sizes == sorted(sizes, reverse=True)


def test_orientations(catalog):
    assert catalog.part("3001").orientations() == [(4, 2), (2, 4)]
    assert catalog.part("3003").orientations() == [(2, 2)]
