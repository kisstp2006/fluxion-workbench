// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Gizmos;
using Fluxion.Plugins.Kernel;

namespace Fluxion.Editor.Api;

/// <summary>On a <see cref="CompassModel"/>: a shape for the axis gizmo in the corner of a view, offered on its page of the settings beside the others.
/// <code>
/// [CompassModel("needle", Title = "Needle")]
/// public sealed class Needle : CompassModel
/// {
///     public override IReadOnlyList&lt;CompassPart&gt; PartsFor(CompassLook look) => [new CompassLine(-Vector3.UnitY, Vector3.UnitY, 0.1f) { Axis = 1, Side = Vector3.UnitY }];
/// }</code></summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class CompassModelAttribute(string id) : RowAttribute(id);
