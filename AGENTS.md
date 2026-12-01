# KeyGuard Lab — Agent Instructions

## Stack & Guardrails
- Target `net10.0-windows` (x64) with WPF, `WPF-UI` (>= 4.3.0; never 4.1.0/4.2.0), `WPF-UI.Tray`, `CommunityToolkit.Mvvm`, and `Microsoft.Data.Sqlite`.
- Use `Microsoft.Windows.CsWin32` (`NativeMethods.txt`) for all Win32 interop; do not hand-write `[DllImport]` structs.
- Follow `.agents/skills/win32-keyboard-hook/SKILL.md` for all hook/Win32 changes and `.agents/skills/wpf-ui-desktop/SKILL.md` for all XAML/ViewModel work.
- Use the `microsoft-learn` MCP for .NET/Win32 APIs and `context7` MCP for `WPF-UI` APIs before guessing.

## Workflow
- Work strictly one phase at a time and stop at phase gates for approval.
- Run `dotnet build` and `dotnet test` after every code change before reporting done.
- For UI changes in Phase 2+, launch the app and inspect layout/bindings with `$wpfvisualtreemcp`.
