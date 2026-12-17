# Breakwater physical QA

Coverage for #102, #105, #112–115 and #117 on 17 December 2026. Each Windows observation belongs to the named development build. See [active matrix](active-matrix.md) for density testing. Empty roads isolate contact, clearance and signal errors.

## Driving the districts

* **Crown.** East–west blocks carry two-way traffic. North–south streets alternate directions with two lanes on Gate and East. Elm stops at the Arena. Ground-floor shops, hard walls, trees, meters, benches, bins, cabinets and cafe fronts give the sidewalks physical edges. Market has working angled and parallel bays. Single-file side streets use parallel bays. Leave space for a driver to reverse.
* **Work.** Take Finch south from Crown and turn **right** into the employee lot. The actual lot lies west of Finch, mirrored from the concept plan. The secondary signed approach comes north from Market, west of Finch. Both lead to the same ten-bay lot. GPS targets Finch. Parking requires a vacant bay, alignment, low speed and the configured dwell. Other decks do not complete the trip.
* **Coast.** Drive Strand toward Salt Hook, then cross Kite via the resort. The boardwalk connects shops and beach access. Its pedestrians use the crossing model within 205 m. Sand grip, torque and speed vary with shore height. Automatic water recovery checks dry local roads for vehicle and wheel clearance, with Home as fallback. The cliff roads near Vista expose steep drops.
* **Inland.** Test the skate bowl, sports nets, golf cart bridge, cemetery, works site and loading alleys. The surface, grades, bollards, trees and movable headstones regulate shortcuts. Schools have pickup and bus lanes. Clinic serves Mercy parking. The airport, Arena, Bowl and Cartwheel have physical access and parking. Radio masts, a lighthouse, water tower and city towers provide bearings.

## Reproduction

Pass `-breakwater -batchmode -nographics` and one option below to the Windows player. Keep a separate `-logFile` for each process. Check logs as well as exit codes. The street diagnostic logs its aggregate faults.

| Options | What the probe exercises |
| --- | --- |
| `-commute-street-audit -commute-audit 5 -commute-density 0` | Wheel surfaces and obstacle envelopes on lanes and connectors, physical express separators, both road bores, parking approaches, ramps, stalls, fixed lamps and NPC signal permissions across 960 ticks. |
| `-commute-rail-check` | Both tracks of all three lines, road approaches at nine gates, station calls, physical vehicle clearance and reversals. |
| `-commute-coast-check` | Boardwalk deck, nearby actor activation, six-second equal-throttle beach trials and dry-road recovery from four water sites. |
| `-commute-lot-check` | Employee driveway, rear approach, shared court, aisle and bays, early finish rejection and GPS arrival after dwell. |

Use `dotnet run -c Release --project Tools/TrafficBench -- --breakwater --breakwater-guides` for route/sign checks and replace the last flag with `--breakwater-rail` for grades, overlap separation and scheduled gates. The latter measured 2,718 overlapping samples, minimum deck separation 8.21 m and maximum ten-metre grades of 0.13% freight, 3.46% Green and 3.33% Blue. The three traffic seeds exercised 4,572 opposing freight protection ticks in total.

## Windows observations

| Build | Recorded result |
| --- | --- |
| Creamery → Exchange | 100 Crown median conflicts and four lamp-post hits in lot entrances prompted a split median and driveway reservations. Exchange cleared 212,928 street samples. Its rail check found 231 conflicts including the Arena foundations and platform edges. |
| Concourse | Raised Arena podium and segmented platforms. Rail audit passed 37,160 track samples, 20 gate approaches, 20 stops and two reversals, zero problems. |
| Harbor | All 30 boardwalk deck samples passed. Wet sand allowed 32.3 m against 40.1 m dry. Beach, cliff, river and golf pond all recovered locally. Street audit cleared 213,489 samples and 916,800 signal movement checks. |
| Juniper | With the extra school approaches, all 197 heads at 30 signalized junctions matched 929,280 controller decisions. Zero street faults in 213,302 samples. 5,276 bay probes, 768 ramp probes, 1,136 parking approach probes, 360 bore sections and 1,906 express barrier probes passed. |
| Finch | All 213,302 street samples passed. The coast fixture activated ten walkers then cleared all offsite. A driveway probe hit the sidewalk collider where both surfaces were coplanar at the Market drop curb. |
| FinchQA | Eased the Market apron 3 cm above the sidewalk. The work audit passed 27 Finch, 43 Market and 80 shared court samples. All 254 samples passed including the aisle and ten bays. Bay 4 correctly completed the commute at 3.40 s in this stationary placement test. The lot began with a vacancy, so this run did not test a full-lot release. The street and coast reruns matched Finch with zero failures. |

## Limits and owner QA

The probes sample geometry and live state. Drive each approach to judge sight distance, sign legibility, turning space, curb interaction, wrong-way recovery, queue spillback and perceived difficulty. The secondary work entrance is a local driveway. The two employee garage shutters remain separate from both visitor approaches. Confirm manual entry through Market and departure without cutting across the employee garage. Pedestrians use crossings and selected local paths. There is no door-to-door pedestrian trip planner, full station passenger simulation or special venue schedule. Asset detail, advanced damage and weather remain outside this sprint.
