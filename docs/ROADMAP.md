# Roadmap

The sequence from empty `src/` to v1.0.0 and on to 2.0 and 3.0, as checkpoints (CP).
The [PRD](PRD.md) is the source of truth for *what* the product is; this document
orders *when*, and links each checkpoint to its milestone. The GitHub Project
board tracks day-to-day state.

## Versioning

Minors are emergent: Conventional Commits drive them (`feat:` → minor;
`fix:`/`perf:`/`security:`/`revert:` → patch), cut automatically as signed
tags + GitHub Releases by python-semantic-release running tag-only in CI
(#197). Explicit version targets exist only at deliberate majors: **1.0**
(#168, the command line, the terminal UI and the metrics), **2.0** (the graphical
UI at parity with the [feature inventory](PRD.md#feature-inventory)) and **3.0**
(the in-game overlay). The [PRD](PRD.md#versions) gives the reason for the order.
Shipped versions live on the
[Releases page](https://github.com/paragon-stats/paragon-stats/releases); the
checkpoint table below is the live view of where the work is.

## Checkpoints

| CP | Milestone | Spine | Exit gate |
| --- | --- | --- | --- |
| **CP0 Groundwork** | [Release pipeline (v0.1.0)](https://github.com/paragon-stats/paragon-stats/milestone/16) | #211, #197, #73 | Signed win-x64 AOT binary on a real GitHub Release, MinVer-stamped, cut automatically |
| **CP1 Parsing engine** | [Parsing engine](https://github.com/paragon-stats/paragon-stats/milestone/9) | #142 capture/watch/parse + #123–#131 mechanics | Live Homecoming chat logs parsed into the account → character → session model, replaying those logs reproduces the same statistics exactly, and the published binary demonstrates it with a usable CLI surface (#238, #236) |
| **CP1.5 Text UI** | [CP1.5 - Text UI straw man](https://github.com/paragon-stats/paragon-stats/milestone/17) | #245 | Double-clicking the published binary opens a usable readout that reaches live stats, sized to the window, demonstrated by running it and not only by tests |
| **CP2 MVP metrics** | [1.0 - Engine + TUI + the metrics](https://github.com/paragon-stats/paragon-stats/milestone/12) | #86 #87 #88 #90 #96 #99 #100 #127, combat #331 #332 #333 #337 #338, the missing-channel warning #339, survivability #108 #109 #112 #120 #340, the local database #334 (sessions and character facts), and the session export #230 | The 1.0 metrics in the [feature inventory](PRD.md#feature-inventory) verified against a captured log source, sessions and character facts kept in the local database across restarts, and the session export written in its documented format, demonstrated by running the published binary, not only by tests (#240) |
| **CP3 TUI** | [TUI - MVP readout](https://github.com/paragon-stats/paragon-stats/milestone/10) | #213 | Live metric readout usable during play, multibox-aware, demonstrated by running the published binary, not only by tests (#241) |
| **CP5 v1 gates** | [1.0 - Engine + TUI + the metrics](https://github.com/paragon-stats/paragon-stats/milestone/12) | #11, #37, #168 | **v1.0.0**: every 1.0 row of the feature inventory complete in the terminal, frozen save format, signed binaries, analyzer + coverage gates re-armed, all demonstrated by running the published binary, not only by tests (#243) |
| **Suite database** | [Suite database](https://github.com/paragon-stats/paragon-stats/milestone/19) | None yet | After both products' v1.0.0: suite-wide management of characters, inventory and builds across both products. The local database itself ships in 1.0 (CP2, #334). TBD - needs a decision on the exact gate, demonstrated by running the published binary, not only by tests |
| **CP4 GUI (2.0)** | [2.0 - GUI (Avalonia)](https://github.com/paragon-stats/paragon-stats/milestone/11) | #214 scaffold + #153 tabs | **v2.0.0**: the Avalonia graphical UI at parity with the feature inventory, every row's acceptance criteria passing in it, demonstrated by running the published binary, not only by tests (#242) |
| **Overlay (3.0)** | [3.0 - Overlay](https://github.com/paragon-stats/paragon-stats/milestone/13) | #154 | **v3.0.0**: the in-game overlay; TBD - needs a decision on the exact gate, demonstrated by running the published binary, not only by tests |

The table is in delivery order. CP4 now follows CP5; the labels are kept because
issues #242 and #243 carry them. The local database and the session export land in
CP2, before the 1.0 gates: 1.0 keeps its sessions and character facts in the database,
and `homecoming-build-companion` takes the measurements for its own v1 exit gates from
the export.

CP1 and CP2 overlap naturally (each metric lands as its own `feat:` minor on
the engine). CP1.5 sits between them because the engine was correct while the
deliverable was unusable: the shipped binary opened a window with nothing to
type into. It is deliberately short - a straw man whose value is the modular
skeleton CP2's metrics, CP3's TUI and CP4's GUI plug into, so those checkpoints
extend a system rather than rewrite one. CP1.6 carries what needs a raw input
layer with guaranteed terminal-state cleanup (mouse, #247). CP3 starts once the
presentation model exists; CP4 shares it.

### Closing a checkpoint

CP1 was once declared closed on a green test suite and a locally built CLI.
The published artifact had never been run; when it finally was, it had no
`--help` and no `--version`, and the C# style guide was claiming a `linux-x64`
build that has never existed. Nothing was wrong with the engine. What was
wrong was accepting "the tests pass" as proof about a binary nobody had
executed.

So closing any checkpoint means recording, in the milestone's closing comment:

1. The release asset downloaded and its **sha256 verified against the release
   digest** - confirming the bits tested are the bits shipped.
2. That binary run against the real source, read-only, with the headline
   numbers recorded.
3. Its output diffed against the previous release's, **every delta explained**.
   An unexplained delta blocks the close.
4. The CLI surface the checkpoint claims to deliver, exercised from the
   artifact - including `--help`, `--version` and the start banner.
5. Anything the artifact **cannot** demonstrate about itself, named explicitly
   as unverified while it is unverified, and confirmed by hand before the close.

Closing a version checkpoint also updates the feature inventory's state columns.

Steps 2-4 also run on every pull request via the `binary` job in `build.yml`
(#236), so the pass at milestone close confirms rather than being the only
line of defence. Tracking: **#239**.

Step 5 exists because steps 1-4 are all reachable by a machine, and that is not
the same as being true. The quiet-box warning (#252) tells you a client is
running while nothing of its is being read - and no CI runner can launch
Homecoming, so nothing automated could ever judge it. It shipped structurally
incapable of firing for its own case: it counted attached log *files*, and
nothing stops counting one for going quiet, so the number never moved on a
character switch. The coverage gate, CodeQL, Sonar, all three `binary` tiers and
a code review were green throughout. It was found by reading the diff, fixed,
and only proven by the operator switching characters mid-farm with logging off.

Naming it matters as much as confirming it. That gap was carried as an explicit
"not verified, and only your machine can close it" in every report until the day
it was tested - which is why it was still remembered, rather than quietly
becoming assumed.

## Outside the checkpoints

- **Backlog** — operator-pull only; nothing in it blocks a checkpoint.

Off the critical path, any time: #203 (workflow plugin), #198 (closes when the
sibling repo finishes its repoint).

## Feature map

The bootstrap-era `plans/FEATURE-MAP.md` and `docs/release-strategy.md`
(the "version ladder") were consolidated away when the Project board and the
PRD became the source of truth; issue bodies that once linked them point
here instead. The catalog is the PRD's [feature inventory](PRD.md#feature-inventory)
plus the open issue list: every feature is a one-line issue (#86–#164), milestoned
per the table above, and elaborated only when its checkpoint is picked up. The
ladder's pinned pre-1.0 versions are retired — see [Versioning](#versioning).
