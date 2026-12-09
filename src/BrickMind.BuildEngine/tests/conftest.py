import pytest

from brickengine.catalog import Catalog, default_catalog


@pytest.fixture(scope="session")
def catalog() -> Catalog:
    return default_catalog()


def box(x, y, z, width, depth, height, color="Red", **extra):
    return {"type": "box", "x": x, "y": y, "z": z, "width": width, "depth": depth, "height": height,
            "color": color, **extra}


HOUSE = {
    "shapes": [
        box(0, 0, 0, 12, 8, 4, "White"),
        box(1, 0, 1, 10, 6, 4, carve=True),
        box(5, 0, 7, 2, 1, 3, carve=True),
        {"type": "roof", "x": 0, "y": 4, "z": 0, "width": 12, "depth": 8, "height": 4, "axis": "x",
         "color": "Dark Red"},
    ],
    "baseColor": "Green",
}
