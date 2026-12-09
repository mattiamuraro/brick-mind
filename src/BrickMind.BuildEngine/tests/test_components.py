import json
from pathlib import Path

import pytest

from brickengine.engine import BuildRequest, build
from brickengine.scene import Scene, voxelize

# Tazza nera con bordo grigio, manico marrone e croce gialla sul davanti (l'esempio che non riusciva).
MUG = {
    "components": [
        {"id": "corpo", "type": "cylinder", "radius": 4, "height": 8, "color": "Black", "hollow": True},
        {"id": "bordo", "type": "decal", "on": "corpo", "face": "around", "elevation": 7, "height": 1,
         "color": "Light Bluish Gray"},
        {"id": "manico", "type": "handle", "on": "corpo", "face": "right", "height": 5, "color": "Reddish Brown"},
        {"id": "logo", "type": "decal", "on": "corpo", "face": "front", "width": 5, "height": 5,
         "pattern": "cross", "color": "Yellow"},
    ],
    "baseColor": "Dark Bluish Gray",
}


def grid_of(catalog, scene):
    grid, issues, warnings = voxelize(Scene.model_validate(scene), catalog)
    assert not issues, [i.message for i in issues]
    return grid


def color(catalog, name):
    return catalog.resolve_color(name).id


def test_attached_components_are_placed_by_the_engine(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "torre", "type": "block", "width": 4, "depth": 4, "height": 6, "color": "White"},
        {"id": "tetto", "type": "pyramid", "width": 6, "depth": 6, "height": 3, "color": "Red",
         "attach": {"to": "torre", "side": "top"}},
        {"id": "ala", "type": "block", "width": 3, "depth": 2, "height": 2, "color": "Blue",
         "attach": {"to": "torre", "side": "right", "align": "start"}},
    ]})
    red = {(x, z, k) for (x, z, k), c in grid.cells.items() if c == color(catalog, "Red")}
    blue = {(x, z, k) for (x, z, k), c in grid.cells.items() if c == color(catalog, "Blue")}
    # Il tetto (6 x 6) sta sopra la torre, centrato: sporge di un bottoncino per lato.
    assert {k for _, _, k in red} == {6, 7, 8}
    assert min(x for x, _, _ in red) == 0 and max(x for x, _, _ in red) == 5
    # L'ala parte dal fianco destro della torre, a terra, allineata al retro.
    assert {x for x, _, _ in blue} == {5, 6, 7}
    assert {z for _, z, _ in blue} == {1, 2}
    assert {k for _, _, k in blue} == {0, 1}


def test_hollow_cylinder_keeps_floor_and_walls(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "vaso", "type": "cylinder", "radius": 3, "height": 4, "color": "Blue", "hollow": True}]})
    assert (3, 3, 0) in grid.cells  # fondo
    assert all((3, 3, k) not in grid.cells for k in (1, 2, 3))  # interno vuoto
    assert all((0, 3, k) in grid.cells for k in range(4))  # parete


def test_mug_has_rim_handle_and_logo(catalog):
    grid = grid_of(catalog, MUG)
    by_color = {}
    for cell, c in grid.cells.items():
        by_color.setdefault(c, set()).add(cell)

    rim = by_color[color(catalog, "Light Bluish Gray")]
    assert {k for _, _, k in rim} == {7}
    handle = by_color[color(catalog, "Reddish Brown")]
    # Il manico sporge a destra del corpo (x 0..7) ed entra di un bottoncino nella parete.
    assert max(x for x, _, _ in handle) == 9 and min(x for x, _, _ in handle) == 7
    logo = by_color[color(catalog, "Yellow")]
    # Il logo è dipinto sulla faccia frontale: nessuna cella fuori dal corpo.
    assert logo and all(z >= 4 for _, z, _ in logo)
    assert len(logo) < 25


def test_mug_is_a_buildable_model(catalog):
    result = build(BuildRequest(title="Tazza", scene=Scene.model_validate(MUG)), catalog)
    assert result.status == "ok", [i.message for i in result.issues]
    names = {p.color_name for p in result.build.parts}
    assert {"Black", "Light Bluish Gray", "Reddish Brown", "Yellow"} <= names


def test_openings_carve_doors_and_windows_through_the_wall(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "casa", "type": "block", "width": 8, "depth": 6, "height": 4, "color": "White", "hollow": True,
         "floor": False},
        {"type": "opening", "on": "casa", "face": "front", "width": 2, "height": 3, "elevation": 0},
        {"type": "opening", "on": "casa", "face": "left", "width": 2, "height": 1, "elevation": 2},
    ]})
    assert all((x, 5, k) not in grid.cells for x in (3, 4) for k in range(3))  # porta
    assert (3, 5, 3) in grid.cells  # architrave
    assert all((0, z, 2) not in grid.cells for z in (2, 3))  # finestra
    assert (1, 2, 2) not in grid.cells  # interno vuoto: la finestra attraversa la parete


def test_wheels_straddle_the_sides_of_the_body(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "auto", "type": "block", "width": 8, "depth": 4, "height": 2, "color": "Red"},
        {"type": "wheels", "on": "auto"},
    ]})
    black = {cell for cell, c in grid.cells.items() if c == color(catalog, "Black")}
    assert {z for _, z, _ in black} == {0, 1, 4, 5}  # dopo lo spostamento all'origine: i due fianchi
    assert {x for x, _, _ in black} == {1, 2, 5, 6}


def test_unknown_references_and_missing_sizes_are_reported(catalog):
    _, issues, _ = voxelize(Scene.model_validate({"components": [
        {"id": "a", "type": "block", "width": 2, "depth": 2, "color": "Red"},
        {"type": "decal", "on": "nessuno", "color": "Blue"},
        {"type": "block", "width": 2, "depth": 2, "height": 1, "color": "Red", "attach": {"to": "a"}},
    ]}), catalog)
    assert [i.code for i in issues] == ["invalid_component", "unknown_reference"]
    assert "height" in issues[0].message


def test_a_component_attached_to_itself_is_simply_not_attached(catalog):
    # Il caso reale: un cubo nero 4x4 che il modello aveva "agganciato" a sé stesso.
    scene = {"components": [{"id": "cube", "type": "block", "color": "Black", "width": 4, "depth": 4, "height": 4,
                             "attach": {"to": "cube", "side": "top"}}], "baseColor": "Dark Bluish Gray"}
    grid = grid_of(catalog, scene)
    assert len(grid.cells) == 64
    result = build(BuildRequest(title="Cubo", scene=Scene.model_validate(scene)), catalog)
    assert result.status == "ok", [i.message for i in result.issues]


def test_checker_pattern_alternates_studs_like_a_chessboard(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "board", "type": "block", "width": 8, "depth": 8, "height": 1, "color": "White"},
        {"id": "squares", "type": "decal", "on": "board", "face": "top", "pattern": "checker", "color": "Black"},
    ]})
    black, white = color(catalog, "Black"), color(catalog, "White")
    assert len(grid.cells) == 64
    for (x, z, k), c in grid.cells.items():
        assert c == (black if (x + z) % 2 == 0 else white), (x, z)


def test_checkerboard_is_a_buildable_model(catalog):
    scene = {"base": True, "baseColor": "Black", "components": [
        {"id": "board", "type": "block", "width": 8, "depth": 8, "height": 1, "color": "White"},
        {"id": "squares", "type": "decal", "on": "board", "face": "top", "pattern": "checker", "color": "Black"},
    ]}
    result = build(BuildRequest(scene=Scene.model_validate(scene)), catalog)
    assert result.status == "ok", [i.message for i in result.issues]


def test_modifiers_without_target_use_the_previous_solid(catalog):
    grid = grid_of(catalog, {"components": [
        {"type": "block", "width": 4, "depth": 4, "height": 2, "color": "Red"},
        {"type": "decal", "face": "top", "color": "Blue"},
    ]})
    assert {c for (x, z, k), c in grid.cells.items() if k == 1} == {color(catalog, "Blue")}
    assert {c for (x, z, k), c in grid.cells.items() if k == 0} == {color(catalog, "Red")}


def test_shapes_and_components_can_be_combined(catalog):
    grid = grid_of(catalog, {
        "shapes": [{"type": "box", "x": 0, "y": 0, "z": 0, "width": 2, "depth": 2, "height": 1, "color": "Red"}],
        "components": [{"type": "block", "x": 2, "width": 2, "depth": 2, "height": 1, "color": "Blue"}],
    })
    assert grid.width == 4


PROMPT_FILE = (Path(__file__).resolve().parents[2]
               / "BrickMind.ApiService" / "Infrastructure" / "Playground" / "LlmBuildDesigner.cs")


def prompt_examples():
    """Scene di esempio del prompt del progettista (BrickMind.ApiService): devono essere costruibili."""
    if not PROMPT_FILE.exists():
        return []
    lines = PROMPT_FILE.read_text(encoding="utf-8").split("Examples:", 1)[1].split('"""', 1)[0].splitlines()
    examples, current = [], None
    for line in (l.strip() for l in lines):
        if line.startswith('{"approach"'):
            current = line
        elif current is not None:
            current += line
        if current is not None and current.endswith("]}"):
            examples.append(json.loads(current))
            current = None
    return examples


@pytest.mark.skipif(not PROMPT_FILE.exists(), reason="prompt del progettista non disponibile")
def test_prompt_examples_are_buildable_without_repairs(catalog):
    examples = prompt_examples()
    assert len(examples) == 6
    for example in examples:
        example.pop("approach")
        result = build(BuildRequest(scene=Scene.model_validate(example)), catalog)
        assert result.status == "ok", [i.message for i in result.issues]
        assert not [w for w in result.warnings if w.code != "color_substituted"]


# --- Disegni a griglia, ripetizioni e sagome -------------------------------------------------------------

def cells_of(grid, catalog, name):
    return {cell for cell, c in grid.cells.items() if c == color(catalog, name)}


def test_pixel_decal_paints_the_drawing_as_seen_from_the_front(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "wall", "type": "block", "width": 6, "depth": 2, "height": 4, "color": "White"},
        # Una "L" rossa con un punto blu: prima riga in alto, colonne da sinistra a destra.
        {"id": "sign", "type": "decal", "on": "wall", "face": "front", "palette": {"R": "Red", "B": "Blue"},
         "pixels": ["R...", "R...", "R..B", "RRR."]},
    ]})
    red, blue = cells_of(grid, catalog, "Red"), cells_of(grid, catalog, "Blue")
    # Il disegno (4 x 4) è centrato sulla faccia larga 6: colonne 1..4, sul davanti (z = 1).
    assert red == {(1, 1, 3), (1, 1, 2), (1, 1, 1), (1, 1, 0), (2, 1, 0), (3, 1, 0)}
    assert blue == {(4, 1, 1)}
    assert all(z == 1 for _, z, _ in red | blue)


def test_pixel_decal_reads_left_to_right_also_from_the_back(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "wall", "type": "block", "width": 3, "depth": 1, "height": 1, "color": "White"},
        {"id": "sign", "type": "decal", "on": "wall", "face": "back", "pixels": ["X.."], "color": "Red"},
    ]})
    # Chi guarda il retro ha la sinistra dalla parte delle x più grandi.
    assert cells_of(grid, catalog, "Red") == {(2, 0, 0)}


def test_pixel_decal_on_top_starts_from_the_back_row(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "board", "type": "block", "width": 3, "depth": 3, "height": 1, "color": "White"},
        {"id": "flag", "type": "decal", "on": "board", "face": "top", "palette": {"B": "Blue", "R": "Red"},
         "pixels": ["BBB", "...", "RRR"]},
    ]})
    assert {z for _, z, _ in cells_of(grid, catalog, "Blue")} == {0}
    assert {z for _, z, _ in cells_of(grid, catalog, "Red")} == {2}


def test_pixel_opening_carves_its_shape(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "wall", "type": "block", "width": 5, "depth": 1, "height": 3, "color": "White"},
        {"id": "arch", "type": "opening", "on": "wall", "face": "front", "pixels": [".#.", "###", "###"],
         "elevation": 0},
    ]})
    assert (2, 0, 2) not in grid.cells and (1, 0, 2) in grid.cells and (3, 0, 2) in grid.cells
    assert all((x, 0, k) not in grid.cells for x in (1, 2, 3) for k in (0, 1))


def test_repeated_windows_are_spread_along_the_face(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "house", "type": "block", "width": 12, "depth": 4, "height": 3, "color": "White"},
        {"id": "windows", "type": "decal", "on": "house", "face": "front", "width": 2, "height": 1,
         "elevation": 1, "color": "Medium Azure", "repeat": 3, "repeatGap": 2},
    ]})
    windows = cells_of(grid, catalog, "Medium Azure")
    # 3 finestre larghe 2 a distanza 2: 10 bottoncini centrati sui 12 della facciata.
    assert sorted({x for x, _, _ in windows}) == [1, 2, 5, 6, 9, 10]
    assert {k for _, _, k in windows} == {1}


def test_repeated_solids_form_a_row_that_others_can_attach_to(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "base", "type": "block", "width": 10, "depth": 2, "height": 1, "color": "Dark Bluish Gray"},
        {"id": "posts", "type": "block", "width": 1, "depth": 1, "height": 3, "color": "Reddish Brown",
         "repeat": 4, "repeatGap": 2, "attach": {"to": "base", "side": "top"}},
        {"id": "rail", "type": "block", "width": 10, "depth": 1, "height": 1, "color": "Tan",
         "attach": {"to": "posts", "side": "top"}},
    ]})
    posts = cells_of(grid, catalog, "Reddish Brown")
    # 4 paletti larghi 1 a distanza 2 = fila di 10, centrata sulla base.
    assert sorted({x for x, _, _ in posts}) == [0, 3, 6, 9]
    assert {k for _, _, k in posts} == {1, 2, 3}
    # La traversa poggia sulla fila intera.
    assert {k for _, _, k in cells_of(grid, catalog, "Tan")} == {4}


def test_vertical_repeat_stacks_bands(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "tower", "type": "block", "width": 2, "depth": 2, "height": 6, "color": "White"},
        {"id": "bands", "type": "decal", "on": "tower", "face": "front", "height": 1, "elevation": 0,
         "color": "Red", "repeat": 3, "repeatAlong": "y", "repeatGap": 1},
    ]})
    assert {k for _, _, k in cells_of(grid, catalog, "Red")} == {0, 2, 4}


def test_profile_extrudes_a_front_silhouette(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "heart", "type": "profile", "depth": 2, "color": "Red",
         "pixels": [".#.#.", "#####", ".###.", "..#.."]},
    ]})
    red = cells_of(grid, catalog, "Red")
    assert len(red) == (2 + 5 + 3 + 1) * 2
    # Prima riga in alto: la punta del cuore è in basso al centro.
    assert {(x, k) for x, _, k in red if k == 0} == {(2, 0)}
    assert {(x, k) for x, _, k in red if k == 3} == {(1, 3), (3, 3)}


def test_profile_from_above_with_palette_and_repeat(catalog):
    grid = grid_of(catalog, {"components": [
        {"id": "tiles", "type": "profile", "axis": "y", "height": 1, "palette": {"W": "White", "K": "Black"},
         "pixels": ["WK", "KW"], "repeat": 2, "repeatGap": 0},
    ]})
    assert grid.width == 4 and grid.depth == 2 and grid.height == 1
    assert cells_of(grid, catalog, "Black") == {(1, 0, 0), (0, 1, 0), (3, 0, 0), (2, 1, 0)}


def test_profile_letters_are_a_buildable_model(catalog):
    scene = {"base": True, "baseColor": "White", "components": [
        {"id": "name", "type": "profile", "depth": 2, "color": "Blue",
         "pixels": ["#.#.###", "#.#..#.", "###..#.", "#.#..#.", "#.#.###"]},
    ]}
    result = build(BuildRequest(scene=Scene.model_validate(scene)), catalog)
    assert result.status == "ok", [i.message for i in result.issues]


def test_profile_without_drawing_is_reported(catalog):
    _, issues, _ = voxelize(Scene.model_validate({"components": [
        {"id": "p", "type": "profile", "color": "Red", "pixels": ["...", ""]}]}), catalog)
    assert [i.code for i in issues] == ["invalid_component"]


def test_repair_scales_down_a_model_that_is_slightly_too_large(catalog):
    # Il caso reale: un faro su una scogliera già larga 32 bottoncini, con la lanterna che sporge.
    scene = {"base": True, "components": [
        {"id": "cliff", "type": "block", "width": 32, "depth": 32, "height": 4, "color": "Light Bluish Gray"},
        {"id": "tower", "type": "cylinder", "radius": 2, "height": 6, "color": "White",
         "attach": {"to": "cliff", "side": "top"}},
        {"id": "lamp", "type": "block", "width": 2, "depth": 2, "height": 1, "color": "Red",
         "attach": {"to": "cliff", "side": "front"}},
    ]}
    strict = build(BuildRequest(scene=Scene.model_validate(scene)), catalog)
    assert [i.code for i in strict.issues] == ["too_large"], "in strict il problema va al progettista"

    repaired = build(BuildRequest(scene=Scene.model_validate(scene), mode="repair"), catalog)
    assert repaired.status == "ok", [i.message for i in repaired.issues]
    assert "scaled_down" in [w.code for w in repaired.warnings]
    assert repaired.build.stats.width <= 32 and repaired.build.stats.depth <= 32


def test_a_closed_hollow_solid_holds_what_stands_on_it(catalog):
    # Il caso reale: una scogliera cava chiusa in alto con sopra il faro. Con un coperchio di un solo strato
    # il motore lo rimuoveva insieme al faro, lasciando una vasca vuota.
    scene = {"base": True, "components": [
        {"id": "cliff", "type": "block", "width": 16, "depth": 16, "height": 5, "color": "Dark Bluish Gray",
         "hollow": True, "floor": False, "openTop": False},
        {"id": "tower", "type": "cylinder", "radius": 2, "height": 12, "color": "White",
         "attach": {"to": "cliff", "side": "top"}},
    ]}
    result = build(BuildRequest(scene=Scene.model_validate(scene), mode="repair"), catalog)
    assert result.status == "ok", [i.message for i in result.issues]
    assert not [w for w in result.warnings if w.code == "detached_removed"]
    assert any(p.color_name == "White" for p in result.build.parts)


def test_every_build_is_logged_with_outcome_and_corrections(catalog, caplog):
    import logging
    scene = {"components": [
        {"id": "cliff", "type": "block", "width": 32, "depth": 32, "height": 2, "color": "Light Bluish Gray"},
        {"id": "lamp", "type": "block", "width": 2, "depth": 2, "height": 1, "color": "Red",
         "attach": {"to": "cliff", "side": "front"}},
    ]}
    logger = logging.getLogger("brickengine")
    logger.addHandler(caplog.handler)
    try:
        with caplog.at_level(logging.INFO, logger="brickengine"):
            build(BuildRequest(title="Faro", scene=Scene.model_validate(scene), mode="repair"), catalog)
    finally:
        logger.removeHandler(caplog.handler)
    line = caplog.records[-1].getMessage()
    assert 'build ok "Faro" (repair)' in line
    assert "scaled down" in line
