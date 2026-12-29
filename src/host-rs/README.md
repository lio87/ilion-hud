# The Rust host, first slice

The widget's screen is XAML because a Game Bar widget has to be a UWP XAML app: `windows-rs`
removed XAML support (microsoft/windows-rs#1836), so the UI cannot be written in Rust. The engine
can, and this is the first piece of it.

## What this does today

- Speaks the folder-bridge protocol byte for byte: the widget writes `req-<id>.json`, this answers
  `res-<id>.json`, the same way the C# host does.
- Answers `ping` with the contract version the widget checks.
- Refuses every other command with its own words, naming the command. It does not pretend: a
  command this process cannot run says so, and the C# host still answers it.

## What it does not do yet

- The backend: status, settings, verify, install, XAX Mode, profiles, logs, updates.
- ~~The heartbeat~~ — done: `host.alive` is written every two seconds with the same local timestamp
  the widget parses, from a thread of its own so a slow command cannot stall it. The local offset
  comes from `GetTimeZoneInformation` through a small hand-written binding, so the crate keeps its
  empty dependency list.
- The app-service transport. The file bridge came first because it needs nothing from Windows, so
  it can be built and tested anywhere.

## Why no dependencies

The setup file is the thing he installs, and it has to build on a machine with nothing installed.
`cargo` with an empty `[dependencies]` is the whole toolchain requirement.

## How it is checked

`.github/workflows/rust-host.yml` runs on every push to the `rust-host` branch: `cargo test`, a
release build, and `--selftest`, which parses and re-escapes a request, then serves one real
request through a temporary folder.

Nothing here is on `main`, and nothing here ships until it reaches parity with the C# host and
passes on the Ally.
