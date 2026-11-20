# Dock auto-hide edge refresh

This standalone sample uses .NET 10, Avalonia 12.1.6 and Dock 12.1.5. Copy the
project file and Program.cs into an empty directory to run it independently.
The sample has no TSDM or database dependencies.

From this directory, run `dotnet run -- --wayland` in a native Wayland session.
Click the pushpin on **Sample tool**. The pane collapses, but its left edge tab
stays hidden. Run `dotnet run` for the X11 backend, which uses XWayland in
a Wayland session.

Use `--fresh` to skip JSON or `--observable` to use an observable list after
deserialization. In either case the edge tab appears when the pane collapses.
Add `--check` to invoke the factory's auto-hide operation and print the
notification and visibility results. For example:

```sh
dotnet run -- --wayland --check
dotnet run -- --wayland --check --fresh
dotnet run -- --wayland --check --observable
```

Hyprland 0.57.2 produced the same results on both backends.

| Layout | Pinned tools | Collection notifies | Edge tab visible |
| --- | --- | --- | --- |
| JSON round trip | 1 | No | No |
| Fresh | 1 | Yes | Yes |
| JSON round trip with observable collection | 1 | Yes | Yes |

[Upstream report](https://github.com/wieslawsoltes/Dock/issues/1209)
