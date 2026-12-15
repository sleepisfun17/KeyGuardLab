# KeyGuard Lab — Agent Instructions

## Stack & Guardrails
- Target `net10.0-windows` (x64) with WPF, `WPF-UI` (>= 4.3.0; never 4.1.0/4.2.0), `WPF-UI.Tray`, `CommunityToolkit.Mvvm`, and `Microsoft.Data.Sqlite`.
- Use `Microsoft.Windows.CsWin32` (`NativeMethods.txt`) for all Win32 interop; do not hand-write `[DllImport]` structs.
- Follow `.agents/skills/win32-keyboard-hook/SKILL.md` for all hook/Win32 changes and `.agents/skills/wpf-ui-desktop/SKILL.md` for all XAML/ViewModel work.
- Use the `microsoft-learn` MCP for .NET/Win32 APIs and `context7` MCP for `WPF-UI` APIs before guessing.

## Personal playbook
Reusable skills live in `D:\Project\Personal Project\miruku-playbook` (read `README.md` there; do not edit it unless asked):
- Animation/UI: `ui-motion-standards` (WPF variant), `wpf-theming-and-ui-conventions`, `wpf-headless-verification`.
- Release/publish: `dotnet-github-release`, `windows-elevated-publish`.
- Review/docs: `differential-review`, `agent-docs-hygiene`.
- Hook and threading code: also `dotnet-pinvoke`, `csharp-concurrency-patterns`.

## Workflow
- Work strictly one phase at a time and stop at phase gates for approval.
- Run `dotnet build` and `dotnet test` after every code change before reporting done.
- For UI changes in Phase 2+, launch the app and inspect layout/bindings with `$wpfvisualtreemcp`.
