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
Use F2 for live vehicle tuning and F3 or F4 for traffic diagnostics and scenarios.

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
