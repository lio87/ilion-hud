# The session log

The host writes one file a session: `%LOCALAPPDATA%\IlionHud\logs\session-YYYYMMDD-HHMMSS.jsonl`,
one JSON object per line, one row a second, plus a header row. **Save log bundle** on the Setup
tab zips the whole folder to the Desktop.

The rule that makes it usable: **a value that cannot be read is listed as unavailable, never
written as zero.** A row of zeros looks like a measurement and would be read as one.

## What a row carries today

| Field | Means |
|---|---|
| `t` | local time, ISO 8601 |
| `game` | the game the HUD had selected when the row was written |
| `profile` | the active profile name |
| `cpu_pct` | this process's CPU, percent of the whole chip, averaged since the last row |
| `ram_mb` | this process's working set, MB |
| `unavailable` | the fields this build cannot read yet |

## What is not in a row yet, and why

| Field | Why it is missing |
|---|---|
| `fps`, `frametime` | needs a frame-time source. OptiScaler's own counters are the candidate; nothing is wired to them yet. |
| `gpu_power_w` | needs ADLX's `GPUTotalBoardPower`, guarded by `IsSupportedGPUTotalBoardPower`. HWiNFO shared memory was ruled out: it is another app to install and keep running. |
| `latency` | the same ADLX source, and only meaningful when a low-latency output is active. |
| `gpu_util`, `gpu_clock`, `vram` | ADLX, same pass as power. |

The battery-rate fallback (Windows' own battery report) is a whole-device number, not the chip's,
so it is not mixed into `gpu_power_w` when the two would be compared.

## Reading it later

Every row is independent, so a session can be summed or filtered with any tool that reads JSON
lines. Two numbers matter for his question: FPS per watt at a fixed 17 W profile, and the 1% low,
because frame gen can raise the average while the lows decide whether it feels snappy.
