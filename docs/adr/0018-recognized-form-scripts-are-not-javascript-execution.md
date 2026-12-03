# Recognized form scripts are not JavaScript execution

Issue #691: most calculated fields in real forms (invoices, tax forms, expense reports) do not carry custom scripts. They call a few Acrobat built-ins: `AFSimple_Calculate("SUM", [...])` for a total, `AFNumber_Format`, `AFPercent_Format`, `AFDate_FormatEx` and `AFSpecial_Format` for the display. After a form is filled server-side its totals and display strings stay stale until a viewer runs those scripts. `CLAUDE.md` keeps JavaScript execution out of scope (parse and preserve), and ADR 0001 rules out a JavaScript engine in the core: a managed engine is a third-party dependency, and a native one is native.

We recognize a closed list of calls and compute them in C#. `PdfAcroForm.Recalculate` reads each calculate and format script as text and accepts it only when it is exactly one call, with literal arguments (numbers, strings, `true`/`false`, an array of strings as `[...]` or `new Array(...)`) and an optional semicolon, to one of:

- `AFSimple_Calculate` with `SUM`, `PRD`, `AVG`, `MIN` or `MAX`;
- `AFNumber_Format`, and `AFNumber_Keystroke` only for the separator style and currency its arguments give to read the field's value;
- `AFPercent_Format`;
- `AFDate_FormatEx`;
- `AFSpecial_Format` 0 to 3 (zip code, zip+4, phone, social security number).

The functions' behavior comes from the Acrobat JavaScript API, as the open-source reimplementation in pdf.js shows it, and is computed with culture-invariant rules. Anything else (comments, a second statement, an `event.value` assignment, another function, a computed argument) is not recognized: it is preserved, not run, and recorded as a `FormScriptNotRecognized` information diagnostic. Calculations follow `CO` once, so nothing loops.

This is not JavaScript execution: there is no interpreter, no evaluation of expressions, no `event` object and no access to the document from a script. The recognizer is a tokenizer for a single call, fuzzed (`form-script-recognizer`), and every value it can produce is a number or a string computed by our code.

Owner decision (2026-12-02): accept option 2 of issue #691 as written, limited to the list above.

## Consequences

- Filled forms get correct totals and display strings without a viewer, inside the no-JavaScript policy.
- The list is closed. Adding a function (for example `AFTime_FormatEx`, `AFRange_Validate`, `AFMergeChange`) is a change to this ADR's list, made in the PR that adds it with tests against the reference behavior. Widening the grammar to expressions, variables or several statements is an interpreter and is out of scope; it needs a new ADR that supersedes this one.
- Keystroke and validate scripts, the red text of `AFNumber_Format`'s negative styles 1 and 3, custom scripts and XFA scripts are not evaluated.
- The diagnostics are recorded in strict mode too and never throw: a script is not a deviation of the file (ADR 0005 is about file deviations).

## Considered Options

- Keep scripts parse-and-preserve only and let users recalculate in their own code: simplest, but filled forms stay stale, and every user re-implements the same five functions.
- Embed a JavaScript engine: breaks the scope rule and ADR 0001, brings execution risk, and needs sandboxing of the document object model the scripts expect.
