import re

import pytest
from fastapi.testclient import TestClient

from brickengine.main import app

from .conftest import HOUSE, box


@pytest.fixture(scope="module")
def client():
    return TestClient(app)


def test_health(client):
    assert client.get("/health").json() == {"status": "healthy"}


def test_catalog_lists_buildable_colors(client):
    body = client.get("/v1/catalog").json()
    assert "Rebrickable" in body["source"]
    assert "3001" in body["parts"]
    assert any(c["name"] == "Red" for c in body["colors"])


def test_build_returns_parts_steps_and_ldraw(client):
    body = client.post("/v1/builds", json={"title": "Casetta", "scene": HOUSE}).json()

    assert body["status"] == "ok", body["issues"]
    build = body["build"]
    assert build["stats"]["partCount"] == len(build["placements"]) == sum(p["quantity"] for p in build["parts"])
    assert sum(sum(p["quantity"] for p in s["parts"]) for s in build["steps"]) == build["stats"]["partCount"]
    assert build["steps"][0]["kind"] == "base"
    assert [s["number"] for s in build["steps"]] == list(range(1, len(build["steps"]) + 1))
    # La distinta usa codici e nomi reali.
    assert {p["partNum"] for p in build["parts"]} <= {p for p in client.get("/v1/catalog").json()["parts"]}
    assert all(re.fullmatch(r"[0-9A-F]{6}", p["colorRgb"]) for p in build["parts"])

    ldraw = build["ldraw"]
    assert ldraw.startswith("0 Casetta")
    assert ldraw.count("0 STEP") == len(build["steps"])
    assert len([l for l in ldraw.splitlines() if l.startswith("1 ")]) == build["stats"]["partCount"]


def test_steps_only_add_parts_attached_to_the_model(client):
    build = client.post("/v1/builds", json={"scene": HOUSE}).json()["build"]
    by_step = {}
    for p in build["placements"]:
        by_step.setdefault(p["step"], []).append(p)
    placed = []
    for number in sorted(by_step):
        for p in by_step[number]:
            if placed:
                assert any(_touch(p, q) for q in placed), f"pezzo non incastrato al passo {number}"
        placed.extend(by_step[number])


def _touch(a, b):
    overlap = a["x"] < b["x"] + b["sizeX"] and b["x"] < a["x"] + a["sizeX"] and \
        a["z"] < b["z"] + b["sizeZ"] and b["z"] < a["z"] + a["sizeZ"]
    return overlap and (a["y"] == b["y"] + b["height"] or b["y"] == a["y"] + a["height"])


def test_invalid_scene_returns_issues_for_the_designer(client):
    body = client.post("/v1/builds", json={"scene": {"shapes": [box(0, 0, 0, 2, 2, 1, "Rainbow")]}}).json()
    assert body["status"] == "invalid"
    assert body["build"] is None
    assert body["issues"][0]["code"] == "unknown_color"


def test_repair_mode_always_produces_a_model_when_something_is_buildable(client):
    scene = {"shapes": [box(0, 0, 0, 4, 4, 2), box(10, 6, 0, 2, 2, 1, "Blue")]}
    assert client.post("/v1/builds", json={"scene": scene}).json()["status"] == "invalid"
    body = client.post("/v1/builds", json={"scene": scene, "mode": "repair"}).json()
    assert body["status"] == "ok"
    assert body["warnings"][0]["code"] == "floating_removed"


def test_inventory_restricts_parts(client):
    scene = {"shapes": [box(0, 0, 0, 4, 2, 1)]}
    inventory = [
        {"partNum": "3001", "color": "Red", "quantity": 1},
        {"partNum": "3031", "color": "Green", "quantity": 1},
        {"partNum": "3069b", "color": "Red", "quantity": 50},
    ]
    body = client.post("/v1/builds", json={"scene": scene, "inventory": inventory}).json()
    assert body["status"] == "ok", body["issues"]
    assert sorted((p["partNum"], p["quantity"]) for p in body["build"]["parts"]) == [("3001", 1), ("3031", 1)]
    assert [w["code"] for w in body["warnings"]] == ["inventory_ignored"]


def test_render_full_model_and_single_step(client):
    build = client.post("/v1/builds", json={"scene": HOUSE}).json()["build"]
    full = client.post("/v1/render", json={"title": "Casetta", "placements": build["placements"]})
    assert full.status_code == 200
    assert full.headers["content-type"] == "image/svg+xml"
    assert full.text.startswith("<svg") and "<title>Casetta</title>" in full.text

    first = client.post("/v1/render", json={"placements": build["placements"], "step": 1}).text
    assert first.count("<polygon") < full.text.count("<polygon")


def test_placements_describe_slopes_for_rendering(client):
    build = client.post("/v1/builds", json={"scene": HOUSE}).json()["build"]
    slopes = [p for p in build["placements"] if p["shape"] == "slope"]
    assert slopes and all(p["facing"] in ("-z", "+z") for p in slopes)
    assert {p["shape"] for p in build["placements"]} == {"box", "slope", "ridge"}
    assert any(p["partNum"] == "3043" or p["partNum"].startswith("3044") for p in build["parts"])

    flat = [{**p, "shape": "box", "facing": None} for p in build["placements"]]
    sloped_svg = client.post("/v1/render", json={"placements": build["placements"]}).text
    flat_svg = client.post("/v1/render", json={"placements": flat}).text
    assert sloped_svg != flat_svg


def test_render_rejects_unknown_shapes(client):
    response = client.post("/v1/render", json={"placements": [
        {"x": 0, "y": 0, "z": 0, "sizeX": 2, "sizeZ": 1, "height": 3, "colorRgb": "FF0000", "shape": "torus"}]})
    assert response.status_code == 422


def test_render_rejects_invalid_colors(client):
    response = client.post("/v1/render", json={"placements": [
        {"x": 0, "y": 0, "z": 0, "sizeX": 1, "sizeZ": 1, "height": 3, "colorRgb": "red"}]})
    assert response.status_code == 422


def test_preview_renders_the_scene_as_built(client):
    response = client.post("/v1/preview", json={"title": "Casetta", "scene": HOUSE})

    assert response.status_code == 200
    assert response.headers["content-type"].startswith("image/svg+xml")
    assert response.text.startswith("<svg")
    assert "Casetta" in response.text


def test_preview_repairs_what_does_not_stand(client):
    scene = {"shapes": [box(0, 0, 0, 4, 2, 4, "Red"), box(10, 5, 10, 2, 1, 2, "Blue")]}

    assert client.post("/v1/preview", json={"scene": scene}).status_code == 200


def test_preview_without_anything_buildable_is_unprocessable(client):
    response = client.post("/v1/preview", json={"scene": {"shapes": []}})

    assert response.status_code == 422
