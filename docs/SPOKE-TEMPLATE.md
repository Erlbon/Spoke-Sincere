# What every new Spoke shares

The user's choice, 11 December 2026. Sincere is the example: copy its files and change the words. Everywhere else Sincere has Roda's look, from the submodule `Roda-Look` (31 December 2026).

## About: an entry in a dictionary

From top to bottom, on the page's own background. No table, no boxes.

1. **The word**, large, in bold Georgia, with a raised dot between its syllables: `sin·cere`. The program's icon stands on the right.
2. **Where it comes from**, in dim italics: `adjective, from Latin sincerus`. Roda's Spokes have Latin names.
3. **Two meanings**, numbered. 1 is what the word means. 2 is what the program is, what it changes on the PC, and when it goes online. Both must be true of that program.
4. **One button**, Send feedback. It opens a public page on GitHub with some facts filled in, and the user sends it there. The program sends nothing itself. Never fill in the PC's name, serial numbers or addresses.
5. **Quiet lines**, dim, with links:
   `Version 0.1.0.1, built 11 Dec 2026 · Apache License 2.0 · <name> on GitHub · Roda`
   `Built with <each part, linked to its own page>.` Anything the program needs but does not bring is named as an extra download.
6. **The bottom row**, under a thin line: "made by erlbon" on the left, the erlbon mark in the right corner. Both open https://erlbon.github.io. The mark is the one in `art/erlbon` (joined at the top, chosen 11 December 2026): black on a light theme, white on a dark one, never another colour.

Files: `MainWindow.About.cs` (the words), `AboutEntry.cs` (items 1 to 3, and the linked text), `MadeBy.cs` (item 6). The build date comes from `Directory.Build.props` and `Feedback.BuildDate`.

## A dark and a light icon

- Two icon files with the same drawing: a dark tile (`Sincere.ico`) and a white tile with a grey edge and a deeper drawing colour (`Sincere-light.ico`). `art/make-light-icon.py` makes the second from the first.
- While the program runs, the title bar follows Windows' setting for programs and the taskbar button follows its setting for Windows itself, within a second.
- The picture on About follows Roda's theme, as the page does.
- The file, the Start menu and a pinned button have one fixed icon: the dark one.

File: `WindowIcon.cs`.
