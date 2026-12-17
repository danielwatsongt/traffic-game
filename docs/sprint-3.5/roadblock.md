# The Rolling Roadblock and patrol QA

Windows player `Builds/Sprint35-Roadblock/BeThereInFive.exe`. Keep #81 open pending a human encounter. See the [two drives that prompted this build](human-qa.md#clean-start-follow-up-on-december-16) and [per-seed replay results](roadblock-replays.csv).

## Short human checklist

1. Start on Freeway at 3,000 NPCs, seed 197, intensity 100 with default rules. Try a fast open stretch. If two vehicles match, note whether you could slip between them, how long they stayed paired after you caught them, and whether an outside pass looked natural. A successful escape is useful feedback.
2. For a separate motorcycle check, use **F9 → Powers → Freeway traffic break → Clear and Solo → Trigger Now** as you enter a long two-lane freeway. Look for a visible spawn, a pass that clips a car, abrupt speed changes or a sweep too far ahead to matter. Effects shows Staging, optionally Overtaking, Approaching, Ready, Active and Releasing. No clear entry or braking room can prevent activation. A failed attempt is worth exporting too.
3. Try **The Rolling Roadblock** separately using the same controls. Matching and Paired are preparation. Holding starts within 18 m of both aligned cars. A close driver should get seven seconds at 100, unless they pass, disrupt the pair, leave the road or traffic forces a release. The two cars steer slightly inward. There is no invisible wall.
4. Reset overrides before a comparison run. On Arterial, try the clearest lane at a red or a growing queue. Note whether you had to lift, brake or change lanes before any contact. After a bump, look for a forward merge into the original lane when feasible. Check rear plate text as well. Export via F9 before restarting.

## What changed at 100

Neither human log had a budget rejection. Point supply and the three live and two preparation slots are unchanged. The Director checks fast parallel lanes and freeway intercepts independently. A viable pair may replace an unexposed speed, gap or yield preference. Passed vehicles release their preference. A dispatch can prepare while another vehicle modifier is running. Starting a sweep still requires a free vehicle slot. Remote ambient sweeps retain the fleet timer without imposing a player cooldown unless nearby. The police power retains its own cooldown.

At intensities 85–100 or on manual request, a patrol may approach from a hidden adjacent lane behind the player. It needs a legal path, an unobserved position, a population slot, braking clearance and enough distance to gain a lead. It can reach 150 km/h for up to 20 seconds. It has to physically pass, gain at least 58 m of estimated lead and ease to 108 km/h or less before staging the sweep. Normal following, merge decisions and braking still apply. A stationary queue can derail the approach. The original forward staging and existing-officer paths remain available.

Signal requests rise to at most 6.5 seconds at full intensity and still respect controller limits. At high intensity the Director releases the slot after the affected service window closes. The controller completes its latched cycle without an abrupt clock reset. F9 encounter rows now distinguish time and minimum speed before first contact, including cases where an encounter began during recovery. The analysis tool accepts new and earlier encounter exports together.

## Fixed observation replays

The same two F9 paths were replayed against the archived Delivery81 simulation and the new player simulation. Traffic seeds 197, 311 and 509, world seed 197, 275 warmup ticks, normal rules at intensity 100. All 24 trials completed with zero unexplained jumps or illegal movements. No reservations remained after 90 seconds of simulated cleanup. Counts below aggregate the three seeds. Exposures exclude GPS and parking and include crossing and rail effects. Two effects can overlap.

| Route | Target | Exposed before → after | Police exposed | Pairs exposed | Signal exposure, seconds |
|---|---:|---:|---:|---:|---:|
| Freeway | 3,000 | 36 → 36 | 1 → 2 | 0 → 1 | 0 → 0 |
| Freeway | 5,000 | 37 → 35 | 0 → 1 | 0 → 1 | 0 → 0 |
| Arterial | 3,000 | 39 → 40 | 0 → 0 | 0 → 3 | 2.70 → 7.80 |
| Arterial | 5,000 | 34 → 41 | 0 → 0 | 0 → 3 | 2.40 → 5.10 |

The observer interpolates recorded positions, has no collision body and never brakes for a newly introduced car. It can pass straight through a matched pair. A short recorded exposure here cannot measure a hold against a responding player. The two 3,000 Freeway police exposures lasted 2.85 and 0.55 seconds. Of seven rear dispatches across both densities, two overtook and then lost the route near the exit. Five failed to pass. The three exposed police breaks came from the other patrol paths. Freeway effectiveness at saturation is still a concern.

## Drivers that yield

`--roadblock-check` selects the first eligible natural pair on a long two-lane freeway with a route to work. The only registered power is the pair. An observer starts 85 m behind at 29 m/s, always chooses the better of the two lanes and cannot shoulder-pass or push a car. It measures 350 m, then observes any remaining hold. Early braking allows for both vehicles braking. Late braking budgets for closing speed only. Each condition uses the same seeded traffic at 0 and 100. Times include the approach. A seven-second hold does not imply seven seconds of delay.

| Target | Seed | Road | Early off → on, seconds | Late off → on, seconds | Late difference |
|---|---:|---:|---:|---:|---:|
| 3,000 | 197 | 164 | 12.45 → 15.20 | 12.10 → 15.05 | +2.95 |
| 3,000 | 311 | 294 | 13.25 → 15.00 | 12.10 → 15.35 | +3.25 |
| 3,000 | 509 | 226 | 13.75 → 14.90 | 13.60 → 15.15 | +1.55 |
| 5,000 | 197 | 250 | 12.10 → 14.30 | 12.10 → 14.05 | +1.95 |
| 5,000 | 311 | 240 | 13.70 → 14.90 | 13.45 → 14.75 | +1.30 |
| 5,000 | 509 | 222 | 14.20 → 14.85 | 13.90 → 15.00 | +1.10 |

All six late-braking and three early-braking trials reached a seven-second hold. Three early drivers slowed while the cars were pairing and never triggered Holding. This is a selected opportunity test. It cannot estimate route frequency or human delay.

`--patrol-pass-check` starts with zero patrols, keeps ambient police breaks disabled and selects the least occupied eligible 800 m section with an entry gap. Only the police power is registered. The observer occupies a lane and yields to a sweep. At 3,000 all three seeds overtook and completed a break. Peak speeds were 144.6, 148.3 and 146.8 km/h. At 5,000 seed 197 completed one at 143.4 km/h. Seeds 311 and 509 had no qualifying opening. The isolated checks warm traffic for 275 ticks at 3,000 and 800 ticks at 5,000. Actual starting populations ranged from 2,982 to 3,000 and 4,976 to 4,981.

## Reproduction

Run in the Sprint 3.5 worktree. The replay inputs stay in the owner's Unity data directory. The two isolated checks do not require the exports.

```powershell
dotnet build Tools/TrafficBench -c Release -o Logs/ReviewBench
$bench = "Logs/ReviewBench/TrafficBench.dll"
$logs = "$HOME/AppData/LocalLow/Traffic Game/Be There in Five"
foreach ($n in 3000,5000) {
    foreach ($seed in 197,311,509) {
        dotnet $bench --sprint-2 --density $n --traffic-seed $seed --roadblock-check
        dotnet $bench --sprint-2 --density $n --traffic-seed $seed --patrol-pass-check
        foreach ($suffix in "7630-421","6816-405") {
            dotnet $bench --sprint-2 --director-review --diagnostics --one-lap --forward-view --trace --outcomes --traffic-seed $seed --density $n --f9-observer "$logs/Director-197-$suffix.txt"
        }
    }
}
```
