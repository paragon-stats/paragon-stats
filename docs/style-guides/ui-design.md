# UI design guide

Every new screen, component or element of the product's terminal UI and graphical UI is graded against this guide before it merges.
The guide has two parts: a short list of rules, and a grading matrix applied in row order.
The same text serves every product of the organization, so it names no product's commands and says "the product" throughout.

## Rules

- A screen serves a feature in the product's feature inventory, and its first action is the task's first step.
- The design system exists before the first screen, and every screen is made from its tokens and components.
- A generated screen, from any generator, is graded by the matrix and then looked at and used by the operator before it is accepted.
- Colour carries meaning: one dominant colour that comes from the theme, one accent, and the state colours; no other colour.
- Text contrast is at least 4.5:1, and meaning is never carried by colour alone.
- The terminal UI prints no colour when its output is not a terminal or when `NO_COLOR` is set to a non-empty value.
- Everything is reachable by keyboard, in visual order; in the graphical UI every interactive element has focus, hover, pressed, disabled and busy states, and a target of at least 24 by 24 pixels.
- No invented data, names, reviews or sample values ship in the UI or in its documents; captures use real fixtures with personal names removed.
- Nothing is copied: no screenshot, artwork, logo, font or layout traced from another product or game, and no game or film studio trademark is used as the product's own look.
  A reference informs a choice and is cited.
- A theme is a file of tokens in the format below; a treatment that changes the shape of components is code, not a theme.

## Grading matrix

A blocker fails the element; a fix is corrected before merge; a note is recorded.
"T" applies to the terminal UI, "G" to the graphical UI.

| # | Check | How it is verified | Fails as | T | G |
| --- | --- | --- | --- | --- | --- |
| 1 | The element serves a feature in the PRD inventory, and the screen's first action is the task's first step | Name the feature id; walk the task | Blocker | x | x |
| 2 | Only what the current step needs is visible | Walk the task; list what is unused at each step | Fix | x | x |
| 3 | The right control for the job (table for comparable rows, not cards) | Compare with the design system's component list | Fix | x | x |
| 4 | Empty, loading, partial-failure and error states are designed | One capture per state | Blocker | x | x |
| 5 | Holds with real data at full size: a 24-power build, the longest names, a multi-hour log, more than one account | Capture with production-shaped data | Blocker | x | x |
| 6 | Survives the smallest supported window or terminal size | Capture at that size | Blocker | x | x |
| 7 | Every interactive element has focus, hover, pressed, disabled and busy states | State sheet in the design system | Blocker | | x |
| 8 | Everything is reachable by keyboard, in visual order | Keyboard-only walk | Blocker | x | x |
| 9 | Text contrast at least 4.5:1; meaning never carried by colour alone | Contrast measurement; view in greyscale | Blocker | x | x |
| 10 | Colour is off when output is not a terminal or `NO_COLOR` is set | Run piped, and with the variable set | Blocker | x | |
| 11 | Visible labels on inputs; targets at least 24 px | Inspect | Blocker | | x |
| 12 | Every colour, size, radius and space is a design-system token | Search for literal values | Fix | | x |
| 13 | One accent colour; any other colour maps to a defined state | Count hues on the screen | Fix | x | x |
| 14 | No gradient, glow, blur or shadow that does not signal state or depth | Remove it; if nothing is lost, it goes | Fix | | x |
| 15 | No box around content that is not separately actionable; no nested cards | Inspect the layout tree | Fix | | x |
| 16 | No accent stripe on a container's edge, and no status dot, unless it maps to a state named on screen | Inspect | Fix | x | x |
| 17 | Icons come from the one icon set; no emoji as an icon, bullet or heading | Search the source for emoji | Blocker | x | x |
| 18 | Type is the chosen pair; emphasis follows importance, not uniform size | Compare with tokens | Fix | | x |
| 19 | Spacing and size vary with importance and content; no padding standing in for content | Compare the largest and smallest screens | Fix | | x |
| 20 | Motion only for a state change or to direct attention | List each animation and its reason | Fix | | x |
| 21 | Copy is specific to the product; errors follow the product's error-output rules; no filler headlines | Read every string | Fix | x | x |
| 22 | No invented data, names, reviews or sample values in shipped UI or documents | Read; captures use real fixtures with names removed | Blocker | x | x |
| 23 | Same element looks and behaves the same on every screen and in both products | Side-by-side captures | Fix | x | x |
| 24 | The operator has looked at it and used it for the task | Recorded on the issue | Blocker | x | x |

Rows 10 and 12 can become automated checks later; the rest are review, recorded per element on its issue.

## How the decisions measure against the sources

| Finding | Sources | Decision it bears on | Verdict |
| --- | --- | --- | --- |
| The generic look is what a generator produces when the prompt carries no direction; detailed requirements and design artifacts give output close to a designer's | NN/g, Sikora, Fountain, Canatselis | PRD first, design system before any screen | Supported; the design system must exist before the first screen is generated, which this guide requires |
| Evaluate in this order: task model, edge cases, interactive states, accessibility, visual quality last | Sargent | Terminal UI first, graphical second | Supported: a terminal UI forces the task model and states to be right with almost no visual surface to hide behind |
| Tokens and a component set are the constraint layer; check every element against them | Fuselab, NN/g | One shared design system | Supported |
| A checklist treats symptoms; someone must look at each screen and use it | Canatselis, Sargent | Using Claude Design to iterate | Qualified: Claude Design is itself a generator, so every screen it produces is graded by the matrix and then looked at and used by the operator before it is accepted |
| Colour must mean something; one dominant, one accent, one neutral | Fountain, Canatselis, Sikora | Shared style | Supported by the Hero and Villain themes: each gives the dominant colour a reason that comes from the game, which is the "comes from somewhere" the sources ask for. Each theme still gets one accent and state colours only |
| A trend borrowed from other products dates quickly | Fountain | The modern skin | Caution: it is the direction most likely to drift to the generic look, so it is graded hardest on rows 13 to 19 |
| Show what the task needs when it needs it | Canatselis | Feature inventory independent of the front end | Supported; the inventory gives each screen its task |

### Weighting

Originality.ai is about detecting AI text and images and contributes only "no invented data or placeholder content".
The clrn.org article is about telling whether a system uses AI at all, by direct inquiry, by visual, sensorimotor, content and systematic analysis, and by inference; it is not about interface quality.
It contributes no matrix row, only its caution that a novel style is not evidence of anything and that no single method settles the question.
Debugged Pro's signs, among them accessibility failures (contrast, tap targets, labels that are only placeholders) and inconsistent branding across screens, bear on rows 9, 11 and 23.
Its comparison table says generated output is "Static only. No hover or focus states provided.", which row 7 checks.
The dev.to article is unsourced, and its advice on joke error messages, sound and custom icon drawing conflicts with the product's error-output guide and is not adopted.

The standards behind the numbers: WCAG 2.2 sets 4.5:1 for text contrast (1.4.3, level AA) and 24 by 24 CSS pixels for pointer targets (2.5.8, level AA).
Row 9's 4.5:1 also covers large text, for which WCAG 2.2 asks only 3:1.
The `NO_COLOR` convention turns colour off when the variable is present and not empty, whatever its value.
Rows 2, 4, 21 and 23 apply four of Nielsen's ten heuristics: aesthetic and minimalist design, visibility of system status, helping users recover from errors, and consistency and standards.
For row 3 in the graphical UI, Avalonia's controls library is the starting component list; its TreeDataGrid is an Avalonia Pro control, not part of the free set.

## Reference library

The Game UI Database is a searchable set of shipped game screens, not a set of rules.
On 2026-11-28 its home page reported 2,013 games and 80,235 screens.
Before theme options are drawn, its screens for the product's tasks are read in these categories:
Equipping and Loadout Overview, Skill Tree, Ability List, Overview & Stats, Inventory, Buying & Trading, Results Screen, Rewards and Experience, Profile & Game Totals, and Logs and History.
The style filters that match the theme options are the Superhero theme and the Flat, Flat-Textured, Halftone, Skew & Wonk, Tilted and Stripes styles.
Its greyscale, high-contrast and colour-blindness viewers are a quick way to run matrix row 9 on a reference or on a capture.

A pattern that recurs across those screens is written here with the game and screen it was seen in.
No patterns are recorded yet.

## Theme files

A theme is one JSON file, in the same format for every product and for both the terminal UI and the graphical UI.
Built-in themes ship inside the binary.
A user's theme is a file in the product's configuration folder, picked by its `name` with an option or a setting, with no rebuild.
The names of the built-in themes are reserved for them.

| Field | Type | Meaning |
| --- | --- | --- |
| `format` | number | The format version; `1` |
| `name` | string | The name a user picks the theme by: lower case letters, digits and hyphens |
| `description` | string | One sentence a person reads when choosing a theme |
| `colors.ground` | colour | The window or terminal background |
| `colors.surface` | colour | Panels, tables and other containers on the ground |
| `colors.shade` | colour | The darker shade of a surface; required for `two-tone` and `halftone`, absent for `flat` |
| `colors.text` | colour | Body text |
| `colors.accent` | colour | The one accent: the primary action and the current selection |
| `colors.success`, `colors.warning`, `colors.error` | colour | The state colours; no other colour role exists |
| `shading` | string | One of `flat`, `two-tone` or `halftone` |
| `lineWeight` | number | Border and key-line width in pixels, a whole number of 1 or more; the terminal UI draws light lines for 1 and heavy lines for 2 or more |
| `cornerRadius` | number | Container corner radius in pixels, a whole number of 0 or more; the terminal UI ignores it |

A colour is `#` and six hexadecimal digits, in sRGB.
The terminal UI has no halftone, so it draws a `halftone` theme as `two-tone`.

```json
{
  "format": 1,
  "name": "hero-two-tone",
  "description": "Bright primary blue on an off-white ground, each panel with one darker shade and heavy borders.",
  "colors": {
    "ground": "#F5F0E6",
    "surface": "#FFFFFF",
    "shade": "#DCD3C2",
    "text": "#1B1B1B",
    "accent": "#1F4FA3",
    "success": "#1E6B30",
    "warning": "#8A5A00",
    "error": "#B3121F"
  },
  "shading": "two-tone",
  "lineWeight": 2,
  "cornerRadius": 0
}
```

### Contrast rule

`text` has a contrast ratio of at least 4.5:1 against `ground`, `surface` and `shade`.
`accent` and each state colour have at least 4.5:1 against `surface`.
The ratio is the WCAG 2.2 contrast ratio computed from relative luminance.

### Refusal

The file is read into a closed, source-generated JSON type.
The product refuses a user's theme file and reports a coded error that names the file, the problem and the fix when:

- the file cannot be read, or is not valid JSON;
- it has a field the format does not define, or lacks a required one;
- `format` is not a version the product reads, or `shading` is not in the fixed list;
- a colour is not `#` and six hexadecimal digits, or `lineWeight` or `cornerRadius` is not a whole number in range;
- a pair in the contrast rule is below 4.5:1;
- its `name` matches a built-in theme: the error names the clash, and the fix is to rename the file's theme.

After a name clash the built-in theme of that name is used; after any other refusal the default theme is used.

A new shading style is one addition to the fixed list in the binary; a new colour treatment is a new file.

## Sources

Articles on the generic look of generated interfaces:

- Mateusz Sikora, "Top 10 Signs a Website Was Built by AI": <https://sikora.software/blog/ai-website-design>
- Sherice Jacob, Originality.ai, "AI Generated Websites — How to Tell if a Site Was Made by AI": <https://originality.ai/blog/how-to-identify-ai-generated-websites>
- Jeff Humble, The Fountain Institute, "7 Signs a UI Has Been Vibe Coded (And How to Avoid Them)": <https://www.thefountaininstitute.com/blog/signs-vibe-coded-ui>
- Manjot Kaur, Debugged Pro, "How to Spot AI-Generated Design: Expert Guide", read 2026-11-28: <https://debugged-pro.com/blog/how-to-spot-ai-generated-design>
- Ashok Naik, DEV Community, "How to Break the AI-Generated UI Curse: Your Guide to Authentic, Professional Design": <https://dev.to/a_shokn/how-to-break-the-ai-generated-ui-curse-your-guide-to-authentic-professional-design-2en>
- Marc Caposino, Fuselab Creative, "AI-generated UI design: what practitioners need to know in 2026": <https://fuselabcreative.com/ai-generated-ui-design/>
- Greg Sargent, "How to evaluate AI-generated UI without wasting time on it": <https://gregsargent.com/articles/evaluating-ai-generated-ui>
- CLRN team, California Learning Resource Network, "How to tell if AI was used?", 2 July 2025, read 2026-11-28: <https://www.clrn.org/how-to-tell-if-ai-was-used/>
- Huei-Hsin Wang and Megan Brown, Nielsen Norman Group, "Good from Afar, But Far from Good: AI Prototyping in Real Design Contexts": <https://www.nngroup.com/articles/ai-prototyping/>
- Kosta Canatselis, "Spot the Slop: A UI Designer's Guide to Fixing AI Defaults": <https://world.hey.com/kostac/spot-the-slop-a-ui-designer-s-guide-to-fixing-ai-defaults-4c448c9c>

Guidelines and standards:

- Aanand Prasad, Ben Firshman, Carl Tashian and Eva Parish, "Command Line Interface Guidelines": <https://clig.dev/>
- W3C, "Web Content Accessibility Guidelines (WCAG) 2.2", W3C Recommendation: <https://www.w3.org/TR/WCAG22/>
- Jakob Nielsen, Nielsen Norman Group, "10 Usability Heuristics for User Interface Design": <https://www.nngroup.com/articles/ten-usability-heuristics/>
- "NO_COLOR: disabling ANSI color output by default": <https://no-color.org/>
- W3C Design Tokens Community Group, "Design Tokens Format Module 2025.10": <https://www.designtokens.org/tr/2025.10/format/>
- Avalonia documentation, "Controls library": <https://docs.avaloniaui.net/docs/reference/controls/>

Reference library:

- Edd Coates, "Game UI Database 2.0", read 2026-11-28: <https://www.gameuidatabase.com>
