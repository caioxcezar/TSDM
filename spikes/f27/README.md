# Native Wayland key repeat after a modal dialog

This standalone sample uses .NET 10 and Avalonia 12.2.2, which includes the
upstream fix ([#22318](https://github.com/AvaloniaUI/Avalonia/pull/22318)). The
results below were recorded on Avalonia 12.1.6, which loops. Copy the project
file and Program.cs into an empty directory to run it independently. The
sample has no TSDM or database dependencies.

Pressing F2 in the main window opens a modal dialog. Run
`dotnet run -- --wayland` in a native Wayland session and press F2 once. On
Avalonia 12.1.6, the dialog opened again and again. Run `dotnet run` for the
X11 backend, which uses XWayland in a Wayland session. There, one F2 opens one
dialog.

The options are:

- `--auto-close` closes each dialog after 500 ms, prints the dialog count and
  exits after 6 seconds.
- `--workaround` stops the owner's key repeat when a dialog opens, by
  reflection, as TSDM does.

To send a single F2 on Hyprland 0.57.2, run:

```sh
dotnet run -- --wayland --auto-close
hyprctl dispatch "hl.dsp.send_shortcut({ mods = '', key = 'F2', window = 'address:<address>' })"
```

Take the address from `hyprctl clients`.

| Backend | Workaround | Dialogs in 6 s | Repeat |
| --- | --- | --- | --- |
| Native Wayland | No | 81 | One after 600 ms, then every 41 ms |
| Native Wayland | Yes | 4 | Same as X11 |
| XWayland | No | 4 | None |

The send_shortcut command also opened 4 dialogs on XWayland, where Avalonia
does no repeating, so the extra 3 come from the test harness. With a physical
key press, native Wayland loops the same way, and with `--workaround` one press
opens one dialog.

## Cause

Avalonia's Wayland backend repeats keys itself in
`src/Avalonia.Wayland/WindowImplBase.Keyboard.cs`:

1. `HandleKeyboardDispatch` starts a repeat timer on key-down.
2. The key-down handler opens a modal dialog, which disables the owner.
3. `WindowBaseImpl.Sink.DispatchInput` returns for a disabled window before it
   calls `HandleKeyboardDispatch`. The key-up and keyboard-leave events that
   would call `StopKeyRepeat()` are dropped.
4. `OnKeyRepeatTick` calls `Parent.Input` directly, so the repeated key-down
   reaches the window while the dialog is open and after it closes.

Avalonia 12.2.2 stops the repeat while the owner is disabled. On 2026-12-18,
with 12.2.2 and no `--workaround`, one physical F2 press on native Wayland
opened one dialog, in this sample and in TSDM.

[Upstream issue](https://github.com/AvaloniaUI/Avalonia/issues/22317) ·
[TSDM's report, closed as a duplicate](https://github.com/AvaloniaUI/Avalonia/issues/23134)
