# Sprint 0 — The First Commute

Approved December 7, 2026. Epic #1, child issues #2–#11, Project #4.
Work on epic/1-first-commute and deliver a single ready-for-review PR with
Closes #1 and references to the completed children. Do not merge.

## Approved plan

1. Pin Unity 6000.6.12f1, URP, Input System and text serialization. Separate pure
   simulation, gameplay, presentation, editor and test code. Verify reset and build.
2. Develop a free-driving Rigidbody commuter car on a dedicated proving ground.
   Tune wheel grip, braking, steering, suspension, weight transfer and cameras.
   Support keyboard/controller, reverse, handbrake, collision and engine/brake/horn audio.
   Provide a live developer panel with exportable handling and camera settings.
3. Build a versioned directed road/lane graph with curved and elevated geometry,
   intersections and lane connectors, spatial occupancy queries and A*. Generate
   driveable city geometry, markings and simple modular scenery from the same data.
4. Implement seeded fixed-tick microscopic traffic with IDM following, MOBIL-style
   gap and lane decisions, safe spawn and recovery, and headless replay. Add signals,
   stops, yields, conflict control and queue recovery. Observe the physical player
   footprint across multiple lanes and levels. Preserve position, rotation and
   velocity during NPC physics handoffs and blend safe recovery without snapping.
5. Add route alternatives, delayed/noisy observed traffic, ETA and rerouting.
   Add bounded seeded director events through normal traffic and signal controls.
6. Deliver one seamless home-to-work city at 1 unit/m, targeting 4 × 4 km,
   4–6 km freeway, 20–30 km surface streets and three meaningful routes.
   Aim for 3–5 minutes empty, 5–8 normal, 8–12 heavy. Preserve free exploration,
   start/deadline/arrival/results, restart and scenario seed. Prioritize driving,
   simulation correctness, layout and gameplay over decorative fidelity.
7. Verify clean checkout, editor/runtime reset, automated graph, replay, traffic and
   commute tests, diagnostic views and 100/500/1000-NPC headless benchmarks. Profile
   Windows standalone performance and package a playable ZIP with controls, world
   authoring documentation and validation results. Record human feel review separately.

## Progress

- Planning complete. Retrieved all tickets and confirmed no comments or native
  dependency records. Added and verified all 10 native child relationships.
  Epic and all children are already on Project #4.
- Unity 6000.6.12f1 and .NET 8/10 SDKs detected locally.
- Implementation branch created. No tests or human playtests have run yet.
