// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;

namespace WidgetSheet;

[EditorPlugin("sheet", Title = "Widget sheet")]
[Layout("layout", "layout.json")]
public sealed class SheetPlugin : EditorPlugin;
