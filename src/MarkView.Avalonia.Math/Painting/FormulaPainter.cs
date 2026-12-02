// Copyright (c) Nicolas Musset
// Distributed under the MIT license. See the LICENSE.md file in the project root for more information.
//
// Adapted from CSharpMath.Avalonia's MathPainter (https://github.com/verybadcat/CSharpMath),
// Copyright (c) 2017 William Jockusch, Hadrian Tang, under the MIT license: see
// THIRD-PARTY-NOTICES.md in this package.

using Avalonia.Media;

using CSharpMath.Rendering.FrontEnd;

using CSharpMathColor = System.Drawing.Color;

namespace MarkView.Avalonia.Math.Painting;

/// <summary>Typesets a LaTeX formula with CSharpMath and draws it on a <see cref="FormulaCanvas"/>.</summary>
internal sealed class FormulaPainter : MathPainter<FormulaCanvas, Color>
{
    public override Color UnwrapColor(CSharpMathColor color) => new(color.A, color.R, color.G, color.B);

    public override CSharpMathColor WrapColor(Color color) => CSharpMathColor.FromArgb(color.A, color.R, color.G, color.B);

    public override ICanvas WrapCanvas(FormulaCanvas canvas) => canvas;
}
