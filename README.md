# Be There in Five

> You're late for work. Your GPS says five minutes. It said that twenty minutes ago.

A comedy driving simulator about traffic, false hope, questionable shortcuts, and the consequences of leaving at a perfectly reasonable time.

## The game

You're trying to get to work. The universe has other plans.

- Switch lanes and watch the lane you just left start moving.
- Follow a GPS shortcut directly into another traffic jam.
- Catch every red light known to mankind.
- Encounter slow drivers, construction, pedestrians, and other everyday inconveniences.
- Tell your boss you'll be there in five. Again.

Eventually, explore an interconnected open-world city where every alternative route offers a fresh opportunity for regret.

## Under the hood

The planned architecture is deliberately more sophisticated than the premise warrants:

- Unity 6.6, C#, and URP.
- An engine-independent traffic simulation with deterministic ticks and seeded randomness.
- A directed, weighted road graph with lane-level connectivity.
- Individual AI drivers, dynamic congestion, and route planning.
- GPS estimates based on imperfect traffic information.
- An adversarial inconvenience director.
- Counterfactual commute analysis, so you can discover exactly how much time your clever shortcuts cost you.

## Development

This is a personal hobby project. Interesting engineering problems are part of the fun.

Development is organized into epics and child issues. Each epic receives an approved implementation plan, autonomous execution, automated validation, and one integrated pull request.

- [Project board](https://github.com/users/danielwatsongt/projects/4/views/1)
- [Issues](https://github.com/danielwatsongt/traffic-game/issues)
- [Agent development protocol](AGENTS.md)

## Play the regional city

Open \`Assets/FirstCommute.unity\` in Unity 6000.6.12f1 and enter Play Mode.
Drive from home to work, choose among three GPS routes, or explore the city.
The regional commute ends when you park at work. Follow the employee parking
signs, pull or reverse fully into a free marked bay, then hold still until the
arrival message appears. The clock runs during the search.

F9 opens the Director. Pick a power, use Clear and Solo, then Trigger Now.
The feed reports eligibility, holds and encounters. F10 opens railway controls.
F3 includes fleet, farm, crosswalk and parking options. With F3 open, P starts
the developer-only pursuit if a clear approach is available behind the camera.
See the [Sprint 3.5 guide](docs/sprint-3.5/review.md) for scenarios and limitations.

Use F2 for vehicle tuning, F3 for traffic scenarios, and F4 for the screenshot overlay.
Use Previous junction and Next junction in F4 to visit junctions in ID order.
The list wraps at either end. The buttons work while simulation is held.
While the overlay is open, F5 holds or resumes simulation. The overlay shows the
nearest rendered NPC within 100 m. Hover a vehicle body and press F6 to pin it.
Press F6 over the same vehicle or empty space to return to nearest. Include the
overlay in bug screenshots.

Launch a Windows build from PowerShell to reproduce a snapshot:

```powershell
& .\BeThereInFive.exe -commute-world-seed 197 -commute-traffic-seed 197 -commute-density 3000 -commute-repro-at 90.25 -commute-teleport '123.456,42.000,-789.000,90.00' -commute-repro-hold
```

Use the screenshot's **Sim** time, target density, seeds and XYZ heading.
Coordinates and heading are optional, and heading is Unity yaw in degrees
(0 faces +Z and 90 faces +X). The game rounds time to the nearest 0.05-second
traffic tick after startup warm-up. It runs the normal fixed simulation and
physics steps without rendering during the fast-forward, then applies the pose.
Use `-commute-inspect-npc ID` to pin a reported NPC at launch. F5 resumes from
`-commute-repro-hold`. Earlier driving, collisions and changes to scenario
settings can alter traffic, so include those details when they matter.

Run automated validation on Windows from the repository root.

\`\`\`powershell
./Tools/Validate.ps1 -Build
\`\`\`

This runs Unity Edit Mode and Play Mode tests, the .NET 8 headless benchmark,
and a Windows player build and smoke test. The executable is
\`Builds/BeThereInFive/BeThereInFive.exe\`. Open the
[controls, world authoring, and human playtest guide](docs/world-and-playtest.md)
for the scenario and vehicle setup. See the
[Sprint 2 execution record](docs/sprint-2/plan.md) for the approved map, results,
and remaining playtest items.
