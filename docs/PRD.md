# paragon-stats — Product Requirements (PRD)

Thin PRD for a public, single-maintainer project. The **live plan** (milestones,
issues, status) is tracked in the GitHub Project; this doc is the authoritative
**product narrative**. If a repo doc disagrees with this, this wins.

## Success measure

**Verified against the game.** Each feature's numbers match the game on a fixed set
of captured logs, measured by tests and by running the published binary.

The fixed set is the maintainer's own captured sessions, with account, character and
player names replaced, committed as test fixtures with their expected numbers. It
covers each user type: a solo session, a multibox session, a farm, and a
before-and-after pair.

## What it is

A clean-room reimplementation of the concept behind HeroStats: a chat-log-driven
stats engine for *City of Heroes* (Homecoming). It reads the client chat logs on
disk and computes live and historical statistics. No code is copied from the
original — concept only.

## Who it's for

1.0 serves four players:

- **Single-character player**: one character, one client.
- **Multiboxer**: several clients at once; each client's numbers kept apart, plus a
  combined view (for example influence gain across all three boxes at once).
- **Farmer**: optimising income over many sessions.
- **Build tester**: comparing sessions before and after a change.

## Versions

| Version | Contents |
| --- | --- |
| **1.0** | The engine, the command line, the terminal UI and the metrics: the [feature inventory](#feature-inventory), complete in the terminal |
| **2.0** | The Avalonia graphical UI at parity with the feature inventory, plus anything deliberately added |
| **3.0** | The in-game overlay |

The local database ships in 1.0 (PS-32). Between 1.0 and 2.0 sits the Suite database
milestone, which holds only the suite-wide management of characters, inventory and
builds across both products (see [Suite](#suite)).

The terminal release comes first and complete, and the graphical UI is measured
against it. The maintainer's reason: "The alternative is mixing too much between TUI
and GUI and there's also the added question of keeping fidelity when working through
that. Without a full TUI release, the TUI and GUI features could get messy and cause
features to drop".

The feature inventory is the parity record: a 2.0 release passes every row's
acceptance criteria in the graphical UI.

## Platform & shape

- .NET 10, native AOT, **Windows-only** (`win-x64`; the game is Windows-in-practice).
  Linux and WINE are **not supported targets** and won't become one unless Homecoming
  makes Linux first-class. Contributors are free to carry it; the project won't chase it.
  CI builds and tests on Windows only — the Linux leg was retired once it was clear it
  verified a platform no player runs the game on, so a non-Windows dev host now builds
  unverified.
- Binaries on a shared `ParagonStats.Core`:
  - `paragon-stats` — AOT command line and terminal UI (1.0)
  - `paragon-stats-gui` — Avalonia AOT graphical UI (2.0); the overlay window
    follows in 3.0

## Suite

paragon-stats and `homecoming-build-companion` form a suite. In the maintainer's
words: "This is a suite of programs. Those can be features that are available if both
are installed. The intended use case would be hooking into it and comparing real world
data against the build goals and targets."

- **The link**: paragon-stats writes a session summary file in a documented format;
  the build engine reads it and compares observed results with the build's goals.
  Each product works alone; the comparison appears when both are present.
- **The export format**: one JSON file per session, carrying a schema version field,
  with the session's identity, totals, rates and per-power figures, written with the
  source-generated JSON the product already uses. Each finished session is written as
  its file into a sessions folder beside the configuration file. The file is the
  interchange file the build engine reads (#230).
- **The export is a dependency of the build engine's v1.0.0**: its v1 exit gates
  (the in-game captures) take their measurements from this session export (PS-25),
  so the export ships before paragon-stats' own 1.0 gates.
- **The local database is in 1.0** (PS-32, #334). In the maintainer's words: "Bring
  SQLite into paragon-stats 1.0". It holds each session and the facts learned about
  each character, updated when the logs show a change, "so that it doesn't need to be
  re-derived again". Session history and comparison (PS-24) read it. The export file
  (PS-25) is still written for every session.
- **Suite-wide management** of characters, inventory and builds across both products
  is the Suite database milestone, after both products' v1 releases and before the
  graphical 2.0. Only that management is there; the local database is in 1.0.

## Chat-log privacy

The rule, in the maintainer's words: "Only chat log messages needed for the intended
purpose of the application, game data parsing and reporting to the user, are needed.
If communication channel messages needs to be carved out more strongly in the 10k
budget for in-game cache messages, that's approved."

What it means for the message cache:

- Communication-channel lines (bracketed channel lines, the global chat handle,
  channel join and leave lines, lines without a timestamp) are refused by
  `CollectionPolicy` before their text is stored, and the per-session message cache
  refuses them again.
- After a line is parsed, neither the full line nor any communication text is held.
  What stays is what the statistics need: counts, and the parsed events with the
  game data extracted from a line (power, target and character names, amounts).
- The message cache keeps only a count of the collected lines. Lines that arrive on
  an account before a character is identified are held as parsed events and their
  times, up to 20,000 per account; an uncategorized line is held as its category
  alone.
- The reader scrubs its line buffer whenever a line leaves it; between reads it
  holds only the one line whose end has not arrived yet, and the batch of newly
  read lines it returns is released once they are parsed.
- Tests walk every object the session tracker and the reader reference, through
  their fields and through the targets of any delegate, and read strings, char
  arrays, string builders, char memory, and byte arrays as UTF-8 or UTF-16; they find
  no full line. A control proves the walk finds a line held in each of those forms,
  in a closure, and in a cleared string builder. Statics, stacks and memory nothing
  references any more are outside the walk. The statistics are the
  same whether the identity arrives before or after the lines it claims.

The local database (PS-32) and the session files (PS-25) hold only derived figures and
character facts, never chat text.

The [collection policy](../README.md#collection-policy) and the
[security baseline](style-guides/security.md) (rule 8) state what is enforced today.

## Feature inventory

Each row is a feature, independent of the front end. "v1 terminal" is the state of
the published binary today; "v2 graphical" is what the graphical UI must reach.

| id | feature | outcome | acceptance criteria | v1 terminal | v2 graphical | issues |
| --- | --- | --- | --- | --- | --- | --- |
| PS-01 | Replay a chat log file or a game directory | The player gets per-character session statistics from logs already on disk | Given a chatlog file, or a Homecoming install or accounts directory, every character session in it is reported; a location with no chatlogs fails with a message and exit code 1; nothing is written to the game directory | in the binary | required | — |
| PS-02 | Saved game location | The player names the game location once | First launch asks for the location and saves it; the next launch reuses it without asking; a saved location that no longer holds chatlogs asks again; an explicit path replaces the saved one | in the binary | required | — |
| PS-03 | Live session watch | The player sees statistics change while playing | Lines written to a live chatlog appear in the statistics while the game runs; stopping the watch gives the session summary; 30 minutes of silence or a closed client ends a session | in the binary | required | #213 |
| PS-04 | Interactive launch | A player who double-clicks the tool reaches live statistics without typing a command | Launching with no arguments on a real terminal opens a menu, a live per-character view and a help view; the view follows the window size; quitting leaves the terminal usable | in the binary | required | #213, #241 |
| PS-05 | Multibox view | The multiboxer sees each client's numbers apart and the combined total | Two or more accounts logged in at once give one line per character and one combined line whose totals equal the sum of the per-character lines; the displayed stream can be selected | in the binary (per-character and combined lines); selecting a stream: not started | required | #213, #241 |
| PS-06 | Session identity | Statistics are credited to the right account, character and session | A login banner or the self-only heartbeat opens a session; the next trigger, 30 minutes of silence or client exit closes it; earnings that arrive before any character is identified are reported as unattributed, with their value | in the binary | required | — |
| PS-07 | Character affiliation and server | The player knows each character's side, alignment and server | The side (hero, villain or Praetorian) is taken from the currency word in the log's reward lines; the server and the exact alignment are not in the log, and are stored (PS-32) once known from another source; a stored fact is updated when the logs show a change | not started: reward lines are read for influence and infamy, but the word is not kept, and Praetorian reward lines are not recognised | required | #227 |
| PS-08 | Quiet-client warning | The player learns that a running client is not being logged | When more game clients run than there are logs being read, for long enough to rule out a login screen, a warning names both counts and says to enable chat logging | in the binary | required | — |
| PS-09 | Help, version and exit codes | The player can learn the whole command surface from the tool itself | `--help` and `--version` answer without reading logs or configuration; an unknown option or a second path fails as bad usage; exit codes are as `--help` states | in the binary | required | #243 |
| PS-10 | Experience earned and rate | The player knows the experience earned, in total and per hour | Per session: total experience and experience per hour, matching the sum of the log's experience lines over the session's elapsed time | in the binary | required | #86 |
| PS-11 | Experience to next level | The player knows how much experience the next level needs | Shown as unknown until a level-up line has been seen for the character; after one, the next level's threshold from a shipped table of experience per level, less the experience lines read since that line | not started: no level-up line is recognised and no table of experience per level ships | required | #87 |
| PS-12 | Estimated time to level | The player knows how long the next level will take at the current rate | Shown as unknown until a level-up line has been seen for the character; after one, remaining experience (PS-11) divided by the session's experience rate | not started | required | #88 |
| PS-13 | Influence earned and rate | The player knows the influence or infamy earned from play, in total and per hour | Per session: influence or infamy from the log's reward lines, total and per hour; market money is never folded into it | in the binary | required | #90 |
| PS-14 | Defeats | The player knows how many enemies they and their team defeated, and how fast | Per session: the character's own defeats, total and per hour; team defeats counted apart | in the binary (own defeats); team defeats: parsed but not reported | required | #96 |
| PS-15 | Damage and raw DPS | The player knows the damage dealt and the damage rate | Per session: total damage, and two damage rates: total damage over the session's elapsed time (per hour and per second), and total damage over time in combat (per second), where a fight ends after a quiet gap whose length is a setting | in the binary (total, and per hour over elapsed time); per second and time in combat: not started | required | #331 |
| PS-16 | Total damage per power | The player knows which power dealt how much damage, damage over time included | Per session and per power, with pseudopet damage under its source: the sum of that power's damage lines | parsed but not reported | required | #100 |
| PS-17 | Damage per activation per power | The player knows the average damage each power deals | Per power: its total damage over its activation lines, and its average damage per hit | parsed but not reported: activations are counted for the session as a whole, not per power | required | #99, #332 |
| PS-18 | Procs | The player knows how often procs fire and which power fires them | A damage line that names a "Chance for" enhancement as its source counts as a proc, not as a power; each proc is attributed to the power that triggered it; per session, each proc is shown per minute and per use of that power, with its enhancement set name taken from the build engine's game data; how the triggering power is identified, by timing and target, is still to be confirmed against captured logs | not started | required | #333 |
| PS-19 | Session timer | The player knows how long each session has run | Per session: start time and elapsed time; every rate divides by this elapsed time unless its row names another span (PS-15) | in the binary | required | #127 |
| PS-20 | Architect tickets | The farmer knows the tickets earned, in total and per hour | Per session: tickets, total and per hour, kept apart from influence | in the binary | required | #92 |
| PS-21 | Market income and spend | The player knows what the market paid and cost | Per session: money from sales and money paid, as the logs record them, never folded into combat rates; which lines carry market money is still to be confirmed against captured logs | in the binary: sale and payment lines that name the Consignment House or the Black Market | required | — |
| PS-22 | Farm-map rollups | The farmer knows which map earns the most per active minute | TBD - needs a decision (map against AE arc identity, visit counting, ticket-cap losses; see #225) | parsed but not reported | required | #225 |
| PS-23 | Survivability | The player knows how well a character survives | Per session: damage taken, healing received, the character's own deaths, and absorb and the enemy miss rate (PS-36); deaths are counted from the log's first-person defeat line, which is still to be confirmed against captured logs | not started | required | #108, #109, #112, #120, #340 |
| PS-24 | Session history and comparison | The build tester can keep past sessions and compare them | History and comparison read the sessions stored in the local database (PS-32); a kept session can be shown beside another, with the difference in each metric | not started | required | #230, #334 |
| PS-25 | Session summary export | The build engine can compare a session with a build's goals | Each finished session is written as one JSON file, with a schema version field, the session's identity, totals, rates and per-power figures, through source-generated JSON, into a sessions folder beside the configuration file; the file holds no chat text; `homecoming-build-companion` reads it; the build engine's v1 exit gates take their measurements from it, so it is a dependency of that product's v1.0.0; the file also carries damage taken by damage type (PS-34) and the recurrence counts (PS-42), so the build engine can compare what hit the player with what the build resists; TBD - needs a decision (the exact field list, written when the feature is built) | not started | required | #230 |
| PS-26 | Choose a theme | The player picks the look | A built-in theme is chosen by name with an option or a setting | not started | required | — |
| PS-27 | Add a theme from a file | The player adds a look without a new release | A theme file in the configuration folder, in the format in [the UI guide](style-guides/ui-design.md), is offered by name; a file that cannot be read or fails the contrast check is refused with an error and the default theme is used | not started | required | — |
| PS-28 | No communication text held | The player can trust that nothing other players typed is kept | A log full of communication-channel lines leaves none of their text in memory, on screen or in any file; only the line categories a metric or report reads are held | in the binary: communication lines refused before storage; after parsing no full line is held, only counts and parsed events with the game data the statistics need | required | — |
| PS-29 | Mouse in the terminal UI | The player can click instead of pressing keys | A click selects a menu entry, sorts by a column or focuses a row; a terminal without mouse support keeps working by keyboard, and the terminal is left as it was found | not started | n/a (terminal only) | #247 |
| PS-30 | A release the player can trust | The player runs the binary that was tested, and its numbers are the verified ones | The downloaded asset matches the release digest and is signed; it runs on a machine with no SDK; the metrics are read out of the published binary against the captured logs; the export format round-trips across releases | partly: the published binary is checked in CI; the rest: not started | required | #11, #37, #168, #240, #243 |
| PS-31 | Market value of drops | The player knows what a session's drops are worth on the market | TBD - needs a decision (from the vault's auction data) | later, not 1.0 | TBD - needs a decision | — |
| PS-32 | Local database of sessions and character facts | Sessions and what is known about each character are kept, not derived again | Each finished session and the facts learned about each character are stored in a local SQLite database; a fact is updated when the logs show a change, and what depends on it follows; restarting the tool keeps them; the database holds no chat text; its data model is in at least third normal form, and fifth where a table can reach it; the session export file (PS-25) is still written | not started | required | #334 |
| PS-33 | Accuracy | The player knows how often attacks hit, overall and per power | Per session, overall and per power: hits over attempts, with a count of streakbreaker hits, read from the Hit Rolls channel; hits from damage auras, which the log records only as misses, are estimated and marked as an estimate | not started | required | #337 |
| PS-34 | Critical hits and damage by type | The player knows how often and how hard criticals land, and what types of damage are dealt and taken | Per session: critical hits as a count, a share of hits and their damage; damage dealt and damage taken, each split by damage type | not started: the damage type of damage dealt is parsed but not reported; critical hits and damage taken are not parsed | required | #338 |
| PS-35 | Missing-channel warning | The player learns that a statistic reads zero because its channel is not logged | When no line of a kind a statistic depends on has been seen, for example hit rolls for accuracy (PS-33), the statistic names the missing channel instead of reporting zero | not started | required | #339 |
| PS-36 | Absorb and enemy miss rate | The player knows how much absorb protected them and how often enemies missed | Per session: absorb given and received, and the share of enemy attacks on the character that missed | not started | required | #340 |
| PS-37 | Wasted inputs | The player sees how many power activations the game refused, and why | Per session and per power: the count of refused activations, by reason (still recharging, out of range, no valid target, not enough endurance); a power with no refusals shows none; which log lines carry each refusal is still to be confirmed against captured logs | not started | required | — |
| PS-38 | Hit rate against the stated chance | The player can tell bad luck from a real accuracy shortfall | Beside accuracy (PS-33): per session and per power, the observed hit rate set against the chance the game printed for each roll, and how the rolls were distributed across chances; whether the Hit Rolls channel prints that chance on every roll is still to be confirmed against captured logs | not started | required | — |
| PS-39 | Enemy hit rate against the stated chance | The player can tell whether enemies hit more or less often than the game said they would | Beside absorb and enemy miss rate (PS-36): per session, how often enemy attacks on the character hit, set against the chance the game printed for those attacks; whether the log prints that chance for enemy attacks is still to be confirmed against captured logs | not started | required | — |
| PS-40 | Mark a session by hand | The player can start or label a session with a marker they type in game, when the idle-gap rule splits or joins sessions wrongly | A marker line the player causes to be written to their own log opens or labels a session, and the report shows the label; only the player's own marker line is recognised and no other line is read as a marker; no communication text is held (PS-28); whether a line the player causes to be written appears in the log is still to be confirmed against captured logs | not started | required | — |
| PS-41 | Damage by enemy and by enemy rank | The player knows which enemies dealt and took the most damage, and how that splits by rank | Per session: damage dealt to and damage taken from each named enemy, and grouped by rank (minion, lieutenant, boss and above); the log carries enemy names but not ranks or levels, so the rank comes from the build engine's game data, as proc set names do (PS-18); an enemy whose rank is not known is shown under an unknown rank, and with the build engine's game data not installed every enemy is | not started | required | — |
| PS-42 | Findings that recur across sessions | The player can tell a pattern from one bad session | Over a character's stored sessions (PS-32, PS-24): findings are ranked by the number of sessions they appear in and by how large they are, each shown as "in N of M sessions"; a finding seen in one session of many is shown as such | not started | required | — |

Open issues outside the inventory: the 55 in the Backlog milestone, apart from #92
named in PS-20, and the 14 in Continuous Improvement (repository tooling, not
product features). #121 is named under [non-goals](#non-goals). The 2.0 and 3.0 front ends are tracked in the
[roadmap](ROADMAP.md).

## Key technical decisions

- **Save/export = JSON** (source-generated, AOT-safe): one file per session with a
  schema version field. XML dropped to a maybe-later converter.
- **Storage in 1.0 = SQLite plus export files**: an in-memory fold for the live path
  (bounded memory); a local SQLite database (#334, PS-32) holding sessions and the facts
  learned about each character, updated when the logs show a change; and one export
  file per finished session (#230, PS-25), the interchange file the build engine reads.
  The CoH chat logs are the source of truth for what they carry. A fact that comes from
  another source, such as the server or the exact alignment (PS-07), lives only in the
  database. The data model is in at least third normal form, and fifth normal form
  where a table can reach it: each fact is stored once, so an update cannot leave two
  copies disagreeing. The SQLite library must have an Apache-2.0-compatible licence, as
  [CONTRIBUTING.md](../CONTRIBUTING.md) requires, and must work under native AOT;
  both are still to be verified (see [open questions](#open-questions)).
- **Identity = account → character → session**, opened by identity triggers (login
  banner or the self-only Health/Stamina heartbeat), closed by the next trigger, 30
  minutes of silence (the game's AFK-logout safety), or client exit. Multibox: monitor
  all active log streams and display each, with cross-box aggregates; attach new
  streams dynamically. Live watch is live-only - it attaches only files written within
  the idle window; history belongs to batch replay.
- **Income = distinct sources, never conflated**: kill income (`You gain … influence`),
  architect tickets (the AE farm economy's primary reward), and market money
  (Consignment House / Black Market) each tracked as their own stat - market income
  realizes when goods sell, not when the play happened, so it never folds into combat
  rates.
- **Rates divide by elapsed time** unless a row names another span. Damage (PS-15)
  also has a rate over time in combat, where a fight ends after a quiet gap whose
  length is a setting.
- **Only what the log supplies**: a statistic that needs the game client's memory is
  not available and is listed under [non-goals](#non-goals).
- **Build data is not in the logs** (respec/level-up emit no power/IO placement) →
  OCR / pop-menu-to-log only, post-1.0.
- **Graphical UI = Avalonia** (AOT production-ready, MIT), for 2.0. WPF (no AOT) and
  WinUI 3 (AOT preview) rejected.
- **Design**: every screen follows the [UI design guide](style-guides/ui-design.md)
  and its grading matrix.

## Out of scope for 1.0 (Backlog)

Per-set / per-powerset aggregation, the graphical UI (2.0), the in-game overlay (3.0),
graphs, sound alerts, OCR build parsing, valuing unsold drops from the vault's auction
data (PS-31), and the long tail of HeroStats features. Market money earned and spent,
as the logs record it, is in 1.0 (PS-21).
Pulled in by operator decision; a pull with knock-on effects on already-identified
issues forces dependency evaluation.

## Non-goals

- Servers other than Homecoming.
- PvP builds and PvP statistics.
- Any hosted service: no web site, accounts, cloud storage or build-sharing service;
  everything runs on the player's machine.
- macOS.
- Statistics that need the game client's memory. The rule: paragon-stats reads the chat
  log and other sanctioned sources only, because Homecoming's terms of service forbid
  third-party programs that read the client's memory. A statistic that cannot be derived
  without it is not available, and is dropped with no approximation or workaround:
  - Time near defeat: it needs the character's current health.
  - Current and maximum health (#121): neither is in the log.
  - The server name as a log-derived fact: no log line names it; it is stored once known
    from another source (PS-07).
  - The exact alignment as a log-derived fact: the log shows only the side; it is stored
    once known from another source (PS-07).

## Open questions

- The exact field list of the session export (PS-25), written when the feature is
  built; needed before the build engine's v1 exit gates can be measured.
- Whether tickets (PS-20, #92), which are in the binary, move from Backlog to the 1.0
  milestone.
- The open points named in PS-22.
- Whether market value of drops (PS-31) joins 2.0 or a later version.

Still to be confirmed against captured logs, each settled when the feature is picked up:

- The first-person line that marks the player's own defeat (PS-23).
- Which lines carry market money, beyond the sale and payment lines read today (PS-21).
- How a proc is attributed to the power that triggered it, by timing and target (PS-18).
- Which lines keep a fight open for combat-time DPS, and the default length of the
  quiet gap (PS-15).
- Which lines carry a refused activation and its reason (PS-37).
- Whether the log prints the chance for each player roll and each enemy attack (PS-38, PS-39).
- Whether a line the player causes to be written appears in their log (PS-40).
- Whether current endurance, the other half of #121, is in the log; if it is not, it
  joins the non-goals under the same rule.

Still to be verified, settled when the feature is picked up:

- That the chosen SQLite library has an Apache-2.0-compatible licence and works under
  native AOT (PS-32).
- How proc set names (PS-18) are shown when the build engine's game data is not
  installed.

Each remaining "TBD - needs a decision" is settled with the maintainer when the
feature that needs it is picked up.

## Releases

python-semantic-release (Conventional Commits, tag-only in CI) cuts signed tags + GitHub
Releases; MinVer stamps the AOT binary from the git tag.
Mechanics: `.github/workflows/release.yml` (shared `release` action) and
[`ROADMAP.md#versioning`](ROADMAP.md#versioning).

## Attribution & legal

Apache-2.0. Inspired by HeroStats (`ineffablebob`, `lberger`, `msawczyn`, `lpfjones`,
`thesteinerd`). *City of Heroes* is a trademark of NCSOFT; paragon-stats is not
affiliated with or endorsed by NCSOFT or Homecoming Servers, LLC.
