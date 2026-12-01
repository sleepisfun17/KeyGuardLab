---
name: wpf-ui-desktop
description: Enforces WPF-UI 4.3+, MVVM, and live visual verification rules when building or editing XAML views and ViewModels.
---

# WPF-UI Desktop Rules

## Stack & Version Pins
- Use `WPF-UI` version `4.3.0` or newer (NEVER `4.1.0` or `4.2.0`, which are deprecated due to critical bugs).
- Use `WPF-UI.Tray` for system tray icon and context menu integration.
- Use `CommunityToolkit.Mvvm` (`[ObservableProperty]`, `[RelayCommand]`) for all ViewModels. Keep code-behind minimal.
- Query Context7 before using unfamiliar `WPF-UI` control properties or theme dictionaries.

## Verification Checklist
- Build passes cleanly with zero XAML binding errors.
- If `WPFVisualTreeMcp` is active, launch the app and inspect the Visual Tree + screenshot after any layout change to the keyboard heatmap or key inspector drawer.
