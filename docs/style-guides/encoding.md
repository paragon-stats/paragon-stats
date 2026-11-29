# Console / CLI output encoding

Terminal output must be **encoding-safe**: stick to ASCII, or explicitly force
UTF-8 stdout. A Windows console defaults to a legacy code page (cp1252), so a
stray em-dash or smart quote in output mojibakes. (This bit the former Python
bootstrap installer once, which threw `UnicodeEncodeError`; fixed in `d9ac4a1`.)

This rule is about **terminal output only**. Markdown, comments, and other prose
may use rendered Unicode (em-dashes, arrows, …) freely — they are never written to
a console.

## Do

- Keep everything written to a console — `Console.Write*`, the output and error writers
  the CLI hands to `ParagonStats.Core`, and script output — to **printable ASCII**
  (U+0020–U+007E). Write `-` not `—`, `->` not `→`, `"` not `"` `"`.
- The CLI sets `InvariantGlobalization=true` (AOT-friendly, culture-neutral). That
  keeps formatting predictable but does **not** change the console code page.
- If a tool ever must emit non-ASCII, force the stream first
  (`Console.OutputEncoding = System.Text.Encoding.UTF8;`). The check below can't
  detect a forced stream, so it enforces plain ASCII in the scanned paths — treat
  non-ASCII output there as a deliberate exception (and adjust the check for it).

## Enforced

`scripts/dev/check-encoding/Program.cs` (Husky pre-commit + CI) fails on any non-ASCII
**character** in `.cs`, `.sh` and `.ps1` files under `scripts/` and
`src/ParagonStats.Cli/`. A leading UTF-8 BOM is ignored. Docs and other prose are
not scanned.

It does not scan `src/ParagonStats.Core/`, where the help text, the summaries and the
text UI are written. Core enforces the rule at run time instead: `CliRunner.Run`
wraps the output and error writers in one filter (`ConsoleText.Filter`) that turns
every character outside printable ASCII into `?`, tabs included. A carriage return or
line feed survives only where the command means a line break: the terminator a
`WriteLine` adds, and the breaks in output the command composes itself and writes
with `Write`, which is the summary. Inside a `WriteLine` value they become `?`, so a
path, an option or a configured location cannot overwrite a line or forge one; the
summary filters every external field, line breaks included, where it is
interpolated. The text UI, which writes its own escape sequences to the raw writer,
filters every cell it draws through the same character rule (`Frame`). Non-ASCII in
Core's source strings therefore reaches the console as `?`, not as mojibake; review
still keeps it out of the source, and keeps external text out of `Write` calls.
