"""Sequenza di montaggio: ogni passo aggiunge solo pezzi che si incastrano a quelli già montati."""

from __future__ import annotations

from dataclasses import dataclass, field

from .legolize import Placement, connections

MAX_PARTS_PER_STEP = 20


@dataclass
class Step:
    number: int
    kind: str  # base | layer | attach
    layer: int
    placements: list[int] = field(default_factory=list)


def plan_steps(placements: list[Placement], max_parts: int = MAX_PARTS_PER_STEP) -> list[Step]:
    """Strato per strato, dal basso. I pezzi che pendono sotto altri (incastrati solo dall'alto)
    vengono montati in un passo "attach" appena il pezzo che li regge è al suo posto."""
    links = connections(placements)
    placed: set[int] = set()
    steps: list[Step] = []

    def add(kind: str, layer: int, indices: list[int]) -> None:
        indices = sorted(indices, key=lambda i: (placements[i].z, placements[i].x))
        for start in range(0, len(indices), max_parts):
            steps.append(Step(len(steps) + 1, kind, layer, indices[start:start + max_parts]))
        placed.update(indices)

    base = [i for i, p in enumerate(placements) if p.layer < 0]
    if base:
        add("base", -1, base)

    layers = sorted({p.layer for p in placements if p.layer >= 0})
    deferred: list[int] = []
    for layer in layers:
        candidates = [i for i, p in enumerate(placements) if p.layer == layer]
        # Il primo strato senza base poggia sul tavolo.
        first = not placed
        ready = [i for i in candidates if first or links[i] & placed]
        deferred.extend(i for i in candidates if i not in ready)
        if ready:
            add("layer", layer, ready)
        while deferred:
            attachable = [i for i in deferred if links[i] & placed]
            if not attachable:
                break
            deferred = [i for i in deferred if i not in attachable]
            add("attach", layer, attachable)
    if deferred:
        # Non dovrebbe accadere con un modello connesso; per sicurezza nessun pezzo va perso.
        add("attach", layers[-1] if layers else 0, deferred)
    return steps
