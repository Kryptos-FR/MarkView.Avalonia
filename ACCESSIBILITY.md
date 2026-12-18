# Accessibility

MarkView.Avalonia shows documents inside other people's applications, so any barrier in it becomes a barrier for their users. We want everyone to be able to read and use what it displays, including people who use a screen reader, the keyboard alone, larger text or high contrast, and everyone to be able to contribute to it.

This statement says what we aim for, where we fall short today, and how to tell us about a barrier. What each feature does, and how to set it up, is in the [accessibility guide](https://kryptos-fr.github.io/MarkView.Avalonia/guides/accessibility/).

## What we aim for

Our target is [WCAG 2.2 Level AA](https://www.w3.org/TR/WCAG22/) for everything `MarkdownViewer` renders. It guides our work, but it is not a claim of conformance: no one has audited the library against it.

- **Screen readers.** Every element reports what it is: headings with their level, lists, tables, links, buttons with their expanded state, and images named by their alt text. Math formulas and Mermaid diagrams are named by their source.
- **Keyboard.** Every link and every control in a document can be reached with `Tab`, in reading order, with a visible focus ring, and used with `Enter` (or `Space` for a button or a check box).
- **Colour.** The default colours, and those of the GitHub, Chat and Docs presets, meet 4.5:1 for text and 3:1 for borders and icons that carry meaning. When the operating system asks for high contrast, the viewer switches to its own palette at 7:1. Links are always underlined and alerts always have a title, so nothing relies on colour alone.
- **Text size.** The document follows the system text size where MarkView can read it, and applications can scale it further.
- **Right-to-left text.** Arabic, Hebrew and other right-to-left paragraphs are laid out and read in their own direction.

## Known limitations

MarkView relies on Avalonia to reach each platform's accessibility features, so it shares Avalonia's gaps:

- **Linux.** Headings are read as plain text, without their level, and high contrast is not detected.
- **Browser (WebAssembly).** Avalonia has no screen reader support yet.
- **Text size.** It is read on Windows and in the browser only. On Android, iOS and Linux, the application has to pass it on.
- **Animated images.** A user can only pause an animated GIF or WebP if the application gives them a way to (`IsImageAnimationEnabled`).

An image or a diagram is only as accessible as the alt text its author wrote.

Our tests check the role and name that each kind of element reports, and the contrast of every colour pair, so a change that breaks them fails the build. They don't replace testing with a screen reader: reports from people who use one are especially welcome.

## Reporting a barrier

Open a [bug report](https://github.com/Kryptos-FR/MarkView.Avalonia/issues/new?template=bug_report.yml&title=Accessibility%3A%20), like any other bug. It helps to include:

- what you were trying to do, and what happened instead;
- the smallest document that shows it, if it depends on the document;
- your platform, and the assistive technology you use, with its version.

You don't need to tell us anything about yourself. A screenshot or a recording helps, but only if you are comfortable sharing one.

MarkView.Avalonia is maintained on a best-effort basis, without a guaranteed response time. A barrier that keeps someone from reading or using a document comes first. When the cause is in Avalonia, we report it there and work around it in the meantime where we can.

## Contributing

A change that adds something to a rendered document keeps it accessible:

- it gives each new element a role and a name, and makes an interactive one reachable with the keyboard;
- it gives each new colour pair a contrast test (`ThemeContrastTests`, `ThemePresetContrastTests`);
- it updates the [accessibility guide](https://github.com/Kryptos-FR/MarkView.Avalonia/blob/main/docs/guides/accessibility.md).

Suggestions for this statement are welcome as an issue or a pull request.
