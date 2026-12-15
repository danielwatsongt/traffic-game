# Codex usage baseline

As of December 15, 2026 at 08:23:37 Pacific, **129 sessions** matched the project directories. No session recorded a model switch. The December 15 session includes the audit itself through the cutoff.

## Model history and account limits

Dates are active days in 2026, Pacific time. A dash means the log omitted the reasoning effort for some or all turns. The final columns show the lowest and highest account-wide usage percentages observed during those sessions. Overlapping windows prevent attributing these percentages to individual projects or models.

| Project | Model | Dates | Effort | Sessions | 5-hour used | Weekly used |
|---|---|---|---|---:|---:|---:|
| Gold Rush | `gpt-5.6-terra` | Aug 27–28 | — | 1 | 0–23% | 0–4% |
| Gold Rush | `gpt-5.6-sol` | Oct 6 | — | 1 | 0–56% | 2–11% |
| Gold Rush | `gpt-6.1-sol` | Oct 7–19, 21–24, 26–28, 30–Nov 4 | Medium, high, — | 74 | 0–100% | 0–64% |
| Gold Rush | `gpt-6.2-sol` | Dec 2–3, 5 | High, — | 8 | 0–100% | 0–30% |
| Gold Rush Assets | `gpt-6.1-sol` | Oct 10–12, 15, 19, 21–22, 24, 26–28, Nov 1 | Medium, high, — | 19 | 0–98% | 0–54% |
| Be There in Five | `gpt-6.2-sol` | Dec 7–10 | Medium, — | 25 | 0–100% | 0–96% |
| Be There in Five | `gpt-6.3-astra` | Dec 15 | — | 1 | 0–1% | 0–0% |

## Token counts

Cached input is part of input. Reasoning is part of output. Add only input and output for total tokens.

| Project | Model | Input | Cached input | Output | Reasoning |
|---|---|---:|---:|---:|---:|
| Gold Rush | `gpt-5.6-terra` | 9,339,149 | 8,658,432 | 49,190 | 22,003 |
| Gold Rush | `gpt-5.6-sol` | 16,954,851 | 16,469,504 | 40,784 | 10,068 |
| Gold Rush | `gpt-6.1-sol` | 901,865,754 | 884,411,520 | 4,251,107 | 2,006,064 |
| Gold Rush | `gpt-6.2-sol` | 225,106,322 | 222,620,032 | 450,656 | 164,744 |
| Gold Rush | **Total** | 1,153,266,076 | 1,132,159,488 | 4,791,737 | 2,202,879 |
| Gold Rush Assets | `gpt-6.1-sol` | 93,410,205 | 91,153,280 | 659,765 | 214,710 |
| Be There in Five | `gpt-6.2-sol` | 457,370,679 | 451,916,416 | 1,234,105 | 390,386 |
| Be There in Five | `gpt-6.3-astra` | 174,326 | 163,794 | 2,225 | 0 |
| Be There in Five | **Total** | 457,545,005 | 452,080,210 | 1,236,330 | 390,386 |

## Scope and counting method

- Matched session working directories case-insensitively. Gold Rush had 84 sessions in `C:\Unity\Gold Rush` and 19 more in the separate assets repository `C:\Git\GoldRushAssets`. Be There in Five had 26 in `C:\Unity\traffic-game`.
- Scanned 18 plain and 112 Zstandard-compressed local Codex session logs. One unrelated directory was excluded. No separate `archived_sessions` directory was present.
- An in-memory script read session IDs, turn metadata, usage counters and rate-limit snapshots. Sessions were counted by unique ID. Model changes were checked across turns.
- Counted differences between consecutive cumulative counters, ignoring repeated snapshots. One Gold Rush session reset its counters, so both segments were counted once. Each increment matched the recorded last-request usage.
